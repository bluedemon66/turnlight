using System;
using System.Collections.Generic;
using System.Linq;

namespace OneBeam.Levels.Domain;

/// <summary>The three forms of a 三色堇 mother, in the order they turn: 青 → 黄 → 绿 → 青.</summary>
public enum PansyForm { Cyan, Yellow, Green }

/// <summary>
/// 三色堇 (植物设计 4.2, 12-06): the "forms" trait of data/species.json. A mother in normal light or
/// stronger collects turning time and steps to the next form every turnSeconds; a wilted one neither
/// turns nor works. 青·借光: not in strong light itself, next to a cell in strong light, it gets normal
/// light. 黄·挡雾: fog does nothing to its cell and the four next to it. 绿·丰收: the highest vitality
/// and harvest. Everything the interface draws is read from here: <see cref="FormOf"/>,
/// <see cref="TurnProgress"/>, <see cref="BorrowSource"/>, <see cref="ShieldCells"/> and the
/// FormTurned event.
/// </summary>
public sealed partial class LevelSimulation
{
    private TraitDefinition? FormsOf(LevelPlant? plant) =>
        plant is { Stage: GrowthStage.Mother } ? Campaign.Get(plant.Species).Trait(TraitTypes.Forms) : null;

    private static string FormKey(string prefix, PansyForm form) => prefix + form;

    /// <summary>Whether the plant at this slot is a mother with forms (三色堇母体).</summary>
    public bool HasForms(int slot) => slot >= 0 && slot < SlotCount && FormsOf(_slots[slot]) != null;

    /// <summary>The form of the pansy mother at this slot; null for anything else.</summary>
    public PansyForm? FormOf(int slot) => HasForms(slot) ? _slots[slot]!.Form : null;

    /// <summary>How far the pansy mother at this slot is towards its next form, 0 to 1 (0 for anything else).</summary>
    public double TurnProgress(int slot)
    {
        if (!HasForms(slot)) return 0;
        double seconds = FormsOf(_slots[slot])!["turnSeconds", 15];
        return seconds <= 0 ? 0 : Math.Clamp(_slots[slot]!.Turn / seconds, 0, 1);
    }

    public static PansyForm NextForm(PansyForm form) => (PansyForm)(((int)form + 1) % 3);

    private IEnumerable<int> Orthogonal(int cell)
    {
        int x = cell % GridSize, y = cell / GridSize;
        if (y > 0) yield return cell - GridSize;
        if (x < GridSize - 1) yield return cell + 1;
        if (y < GridSize - 1) yield return cell + GridSize;
        if (x > 0) yield return cell - 1;
    }

    private bool Works(int slot, PansyForm form, string switchKey) =>
        _slots[slot] is { Wilted: false } plant && plant.Form == form && FormsOf(plant) is { } trait && trait[switchKey, 1] > 0;

    /// <summary>黄·挡雾 working at this slot: a yellow mother that is not wilted.</summary>
    public bool ShieldActive(int slot) => slot >= 0 && slot < SlotCount && Works(slot, PansyForm.Yellow, "shield");

    /// <summary>The cells the yellow mother at this slot keeps the fog out of (its own and the four next to it); empty when it does not work.</summary>
    public IReadOnlyList<int> ShieldCells(int slot) =>
        ShieldActive(slot) ? Orthogonal(slot).Prepend(slot).ToArray() : Array.Empty<int>();

    /// <summary>Whether fog has no effect on this cell (a working yellow pansy on it or next to it).</summary>
    public bool IsShielded(int cell) =>
        cell >= 0 && cell < SlotCount && (ShieldActive(cell) || Orthogonal(cell).Any(ShieldActive));

    /// <summary>The cell the cyan mother at this slot is borrowing light from right now, or -1.</summary>
    public int BorrowSource(int slot) => Light.Borrow.GetValueOrDefault(slot, -1);

    /// <summary>
    /// 青·借光, after every other light is known: a cyan mother below the borrowFromTier (strong) that
    /// has a cell of that tier next to it gets borrowTier (normal) light. Borrowed light makes it
    /// grow and turn like any normal light.
    /// </summary>
    private void EmitBorrowedLight(LightField field)
    {
        for (int i = 0; i < SlotCount; i++)
        {
            if (!Works(i, PansyForm.Cyan, "borrow")) continue;
            var trait = FormsOf(_slots[i])!;
            var from = (LightTier)(int)trait["borrowFromTier", 3];
            var tier = (LightTier)(int)trait["borrowTier", 2];
            if (field.Tier[i] >= from) continue;
            int source = Orthogonal(i).Where(c => field.Tier[c] >= from)
                .OrderByDescending(c => field.Tier[c]).FirstOrDefault(-1);
            if (source < 0) continue;
            field.Borrow[i] = source;
            field.Raise(i, tier, fogProof: true);
        }
    }

    /// <summary>A lit pansy mother collects turning time and steps on every turnSeconds.</summary>
    private LevelPlant Turn(LevelPlant plant, LightTier tier, double seconds, int slot)
    {
        if (ScriptProtect && !_scriptCall) return plant;   // 12-10 引导：形态只听脚本的
        if (plant.Wilted || FormsOf(plant) is not { } trait || (int)tier < (int)trait["minTier", 2]) return plant;
        double every = trait["turnSeconds", 15];
        if (every <= 0) return plant;
        double turn = plant.Turn + seconds;
        var form = plant.Form;
        while (turn + Epsilon >= every)
        {
            turn = Math.Max(0, turn - every);
            form = StepForm(plant.Species, slot, form);
        }
        return plant with { Form = form, Turn = turn };
    }

    private PansyForm StepForm(string species, int slot, PansyForm form)
    {
        var next = NextForm(form);
        _events.Add(new LevelEvent(LevelEventKind.FormTurned, slot, species, (int)next, Extra: (int)form));
        return next;
    }

    /// <summary>Plants other than the fern itself standing in the longest-reaching fern band right now.</summary>
    private int PlantsInFernBands(LightField field)
    {
        int most = 0;
        foreach (var (from, to, _) in field.FernBands)
        {
            if (_slots[from]?.FernDirection is not { } direction) continue;
            var seen = new HashSet<int>();
            foreach (int cell in Ray(from, direction, GridSize))
            {
                if (_owner[cell] is var anchor and >= 0 && _slots[anchor] is { Column: false } && field.Tier[cell] > LightTier.None) seen.Add(anchor);
                if (cell == to) break;
            }
            most = Math.Max(most, seen.Count);
        }
        return most;
    }

    // ---- Seeds a won day leaves (变异种子, 花苞变成灯笼草种子) ---------------------------------------

    /// <summary>The pansy that made the mutant seed when the day was won, or -1 (none, or the fallback gave it).</summary>
    public int MutantSeedSlot { get; private set; } = -1;
    /// <summary>Mutant seeds the won day gave.</summary>
    public int MutantSeedsMade { get; private set; }
    /// <summary>Buds left on the sun flowers at settlement, and the seeds they became.</summary>
    public (int Buds, int Seeds) BudSeedsMade { get; private set; }

    /// <summary>The mother the mutant seed comes from: the highest root age, then the highest vitality.</summary>
    public int MutantSeedParent(string species) => Enumerable.Range(0, SlotCount)
        .Where(i => _slots[i] is { Stage: GrowthStage.Mother } p && p.Species == species)
        .OrderByDescending(i => _slots[i]!.RootAge).ThenByDescending(i => VitalityOf(_slots[i]!)).ThenBy(i => i)
        .FirstOrDefault(-1);

    private void GiveSettlementSeeds()
    {
        MutantSeedSlot = -1;
        MutantSeedsMade = 0;
        BudSeedsMade = (0, 0);
        if (Level.MutantSeed is { Count: > 0 } mutant)
        {
            int parent = MutantSeedParent(mutant.From);
            if (parent >= 0 || mutant.Fallback)
            {
                MutantSeedSlot = parent;
                MutantSeedsMade = mutant.Count;
                _seeds[mutant.Species] = SeedCount(mutant.Species) + mutant.Count;
                _events.Add(new LevelEvent(LevelEventKind.MutantSeedMade, parent, mutant.Species, mutant.Count));
            }
        }
        if (Level.BudSeeds is { } rule)
        {
            var random = new Random(unchecked(CampaignSeed * 31 + Level.Number));
            int buds = 0, seeds = 0, slot = -1;
            for (int i = 0; i < SlotCount; i++)
                if (_slots[i] is { Buds: > 0 } p && p.Species == rule.From)
                {
                    if (slot < 0) slot = i;
                    buds += p.Buds;
                    for (int k = 0; k < p.Buds; k++) if (random.NextDouble() < rule.Chance) seeds++;
                }
            seeds = Math.Max(seeds, rule.Min - SeedCount(rule.Species));
            if (slot < 0) slot = NewestOf(rule.From);
            BudSeedsMade = (buds, seeds);
            if (seeds > 0)
            {
                _seeds[rule.Species] = SeedCount(rule.Species) + seeds;
                _events.Add(new LevelEvent(LevelEventKind.BudsBecameSeeds, slot, rule.Species, seeds, Extra: buds));
            }
        }
    }
}
