using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using OneBeam.Levels.Domain;

/// <summary>
/// How a bot plays (the play styles of 数值推演/重推_12-02/model9.py): how many plants it keeps on
/// days 1 to 6, whether it counts on 青·借光 when it aims, whether it lines pansies up on green for
/// the bell, and whether it parks the lamp once everything has grown (灯停着不动).
/// </summary>
internal sealed record BotStyle(string Name, int[] Caps, bool SeeBorrow = false, bool Green = false, bool Park = false, double Think = .5)
{
    private static readonly int[] Steady = { 3, 4, 5, 7, 9, 11 }, Medium = { 3, 5, 6, 8, 11, 13 };

    public static readonly BotStyle Safe = new("稳", Steady);
    public static readonly BotStyle Mid = new("中", Medium);
    public static readonly BotStyle Borrow = new("借光", Medium, SeeBorrow: true);
    public static readonly BotStyle Greens = new("凑绿", Medium, SeeBorrow: true, Green: true);
    public static readonly BotStyle Parked = new("停灯", Medium, Park: true);
    public static readonly BotStyle[] All = { Safe, Mid, Borrow, Greens, Parked };

    public int Cap(int day) => day >= 1 && day <= Caps.Length ? Caps[day - 1] : 49;
}

/// <summary>
/// A planning bot: sows up to its cap near the others, aims the lamps every Think seconds where they
/// serve dark or growing plants best (the day's goal plant first), points ferns at plants, and from
/// day 7 hands out buds: the day's bamboo or vine, a lantern in the dark (种在暗处植株多的地方，用花苞养大，
/// 没光了就喂一个；破顶日先留够窜天竹的花苞), else whoever is closest to death.
/// </summary>
internal sealed class PlayBot
{
    private static readonly BeamDirection[] Ring =
    {
        BeamDirection.East, BeamDirection.SouthEast, BeamDirection.South, BeamDirection.SouthWest,
        BeamDirection.West, BeamDirection.NorthWest, BeamDirection.North, BeamDirection.NorthEast
    };
    private const string Basic = SpeciesIds.Pansy;

    public BotStyle Style { get; }
    public int? CapOverride { get; init; }
    private double _next, _nextBud;
    private bool _parked;
    private int _day = -1;

    public PlayBot(BotStyle style) => Style = style;

    public void Think(LevelSimulation sim, double t)
    {
        if (sim.Level.Number != _day || t <= 0) { _day = sim.Level.Number; _next = _nextBud = _nextMove = 0; _parked = false; }
        string? focus = sim.Level.Number == 6 ? SpeciesIds.Sun : sim.Level.Seeds?.Keys.FirstOrDefault(k => k is SpeciesIds.Bamboo or SpeciesIds.Bodhi);
        while (sim.TryBuyLamp()) { }
        FreeMarker(sim);
        Sow(sim, CapOverride ?? Style.Cap(sim.Level.Number));
        if (t >= _next) GuideLight(sim);
        if (sim.Level.LampControl)
        {
            if (Style.Park && !_parked && Count(sim) > 0 &&
                (sim.Slots.All(p => p == null || p.Stage == GrowthStage.Mother || p.Species == SpeciesIds.Bamboo) || t > 50))
                Park(sim);
            if (!_parked && t >= _next && !sim.IsLampMoving) { Aim(sim, focus, t); AimAuxiliary(sim, focus, t); _next = t + Style.Think; }
        }
        else if (t >= _next) _next = t + Style.Think;
        GiveBuds(sim, t);
        if (Keep) Triage(sim);
        if (Relocations) Relocate(sim, t);
    }

    /// <summary>迭代 11: from day 7 the bot also moves (搬家), the day's main verb; off by default for the old tests.</summary>
    public bool Relocations { get; init; }

    /// <summary>迭代 11 (stats only): every bud to the day's bamboo or vine, to see how fast a pane can go at all.</summary>
    public bool Rush { get; init; }

    /// <summary>
    /// 迭代 12 (stats only): on a pane / vine day keep everything alive first — a bud to whichever unlit plant is
    /// about to die (darkness 70 up), the rest to the day's bamboo or vine; the bamboo still comes first once it would
    /// otherwise not make it in time.
    /// </summary>
    public bool Keep { get; init; }

    /// <summary>
    /// 最终版 (stats only, STATS_GROW=1): on a pane / vine day the spare buds raise the field's vitality — a bud to an
    /// unlit plant about to die, else to the growing plant closest to its next stage — until the day's vitality 约定
    /// (if any) is met; the bamboo still comes first once it would otherwise not make it in time. Nothing is harvested.
    /// </summary>
    public bool Grow { get; init; }
    private double _nextMove;

    /// <summary>Keep (迭代 12): a mother about to die in the dark that no bud reached in time is harvested instead (收走不算死亡).</summary>
    private static void Triage(LevelSimulation sim)
    {
        if (sim.Level.Goal.All.All(c => c.Type is not (Conditions.BreakPane or Conditions.VineReachesLamp))) return;
        for (int i = 0; i < sim.SlotCount; i++)
            if (sim.Slots[i] is { Column: false, Darkness: >= 84 } p && p.Species != SpeciesIds.Sun && sim.CanHarvest(i) &&
                (sim.LightAt(i) == LightTier.None || sim.IsFogged(i)))
                sim.TryHarvest(i);
    }

    /// <summary>
    /// 搬家 (迭代 11): every 3 s at most, the plant going darkest in an unlit cell (darkness 45 up, not the sun flower,
    /// not the day's bamboo, not a lantern) moves to the best lit free cell, if that costs no more than the points
    /// minus 2 kept; lit means normal light or better and no fog there.
    /// </summary>
    private void Relocate(LevelSimulation sim, double t)
    {
        if (!sim.Relocating || t < _nextMove) return;
        int from = Enumerable.Range(0, sim.SlotCount).Where(i => sim.Slots[i] is { Column: false } p && p.Species is not (SpeciesIds.Sun or SpeciesIds.Lantern or SpeciesIds.Bamboo) &&
                p.Darkness >= 45 && sim.LightAt(i) == LightTier.None && sim.CanRelocate(i))
            .OrderByDescending(i => sim.Slots[i]!.Darkness).FirstOrDefault(-1);
        if (from < 0) return;
        int to = sim.RelocateCost > sim.RewardPoints - 2 ? -1 : Enumerable.Range(0, sim.SlotCount)
            .Where(c => sim.CanRelocateTo(from, c) && !sim.IsReserved(c) && sim.LightAt(c) >= LightTier.Normal && !sim.IsFogged(c))
            .OrderByDescending(c => (int)sim.LightAt(c)).FirstOrDefault(-1);
        if (to >= 0 && sim.TryRelocate(from, to)) { _nextMove = t + 3; return; }
        // No free lit cell: swap with the lit plant that has had the least dark (it takes its turn in the dark).
        if (sim.SwapCost > sim.RewardPoints - 2) return;
        int with = Enumerable.Range(0, sim.SlotCount).Where(c => c != from && sim.Slots[c] is { Column: false, Darkness: < 15 } p &&
                p.Species is not (SpeciesIds.Sun or SpeciesIds.Lantern or SpeciesIds.Bamboo) && sim.LightAt(c) >= LightTier.Normal && !sim.IsFogged(c) && sim.CanSwap(from, c))
            .OrderBy(c => sim.Slots[c]!.Darkness).FirstOrDefault(-1);
        if (with >= 0 && sim.TrySwap(from, with)) _nextMove = t + 3;
    }

    private static int Count(LevelSimulation sim) => sim.Slots.Count(p => p != null);

    private static IEnumerable<int> Cross(LevelSimulation sim, int cell)
    {
        int n = sim.GridSize, x = cell % n, y = cell / n;
        if (y > 0) yield return cell - n;
        if (x < n - 1) yield return cell + 1;
        if (y < n - 1) yield return cell + n;
        if (x > 0) yield return cell - 1;
    }

    // ---- Ferns -----------------------------------------------------------------------------------

    /// <summary>Plants a fern at <paramref name="from"/> would light towards <paramref name="direction"/>, with the tier each gets (3 strong … 1 weak).</summary>
    private static IEnumerable<(int Cell, int Tier)> Band(LevelSimulation sim, int from, BeamDirection direction, int tier = 3)
    {
        foreach (int cell in sim.Ray(from, direction, sim.GridSize))
        {
            if (tier <= 0) yield break;
            int anchor = sim.AnchorOf(cell);
            if (anchor < 0 || sim.Slots[anchor] == null) continue;
            yield return (anchor, tier);
            tier--;
        }
    }

    private static readonly double[] BandWeight = { 0, .1, .5, 1 };

    internal static void GuideLight(LevelSimulation sim)
    {
        var nextPane = sim.Campaign.Panes.FirstOrDefault(p => p.Id == sim.GoalPane && !sim.IsPaneBroken(p.Id));
        for (int i = 0; i < sim.SlotCount; i++)
        {
            if (!sim.CanDirectFern(i)) continue;
            var old = sim.Slots[i]!.FernDirection;
            double Worth(BeamDirection d)
            {
                double total = d == old ? .3 : 0;
                foreach (var (cell, tier) in Band(sim, i, d))
                {
                    var plant = sim.Slots[cell]!;
                    if (plant.Column) continue;
                    bool lit = !sim.Level.LampControl && (sim.LampCovers(cell) || sim.Light.Sky[cell]);
                    // The sun flower has the main lamp (or the bot's whole attention on day 6): little to gain there.
                    total += (1 + sim.VitalityOf(plant) / 30) * BandWeight[tier] * (lit ? .1 : 1) * (plant.Species == SpeciesIds.Sun ? .2 : 1);
                    if (nextPane != null && plant.Species == SpeciesIds.Bamboo && plant.Pane == nextPane.Id) total += 20;
                }
                return total;
            }
            var best = LevelSimulation.CardinalDirections.OrderByDescending(Worth).First();
            if (old != best && Worth(best) > 0) sim.DirectFern(i, best);
        }
    }

    // ---- Sowing ---------------------------------------------------------------------------------

    /// <summary>The day of a pane: move what stands on the marker to the best free cell, so the bamboo can be sown there.</summary>
    private static void FreeMarker(LevelSimulation sim)
    {
        int marker = sim.MarkerCell;
        if (marker < 0 || sim.IsPitEmpty(marker) || sim.Slots[marker] is { Species: SpeciesIds.Bamboo }) return;
        // A mother on the marker is simply harvested (free). Else it is moved; on a full field a cell is harvested empty first.
        if (sim.CanHarvest(marker) && sim.TryHarvest(marker)) return;
        if (!Enumerable.Range(0, sim.SlotCount).Any(c => sim.CanRelocateTo(marker, c)))
        {
            // Full field: swap the least valuable mother onto the marker and harvest it there (12-07); without
            // the points for a swap, harvest it where it stands. With no mother at all the rules free a cell.
            int spare = Enumerable.Range(0, sim.SlotCount).Where(sim.CanHarvest).OrderBy(i => sim.VitalityOf(sim.Slots[i]!)).FirstOrDefault(-1);
            if (spare >= 0 && sim.CanSwap(marker, spare) && sim.TrySwap(marker, spare)) { sim.TryHarvest(marker); return; }
            if (spare >= 0) sim.TryHarvest(spare);
        }
        int target = Enumerable.Range(0, sim.SlotCount).Where(c => sim.CanRelocateTo(marker, c))
            .OrderByDescending(c => (int)sim.LightAt(c))
            .ThenBy(c => Math.Abs(c % sim.GridSize - marker % sim.GridSize) + Math.Abs(c / sim.GridSize - marker / sim.GridSize)).FirstOrDefault(-1);
        if (target >= 0) sim.TryRelocate(marker, target);
    }

    private static void Sow(LevelSimulation sim, int cap)
    {
        bool fixedLamp = !sim.Level.LampControl;
        // 迭代 11: when the shop sells lantern seeds, buy one (keeping 2 points) for a dark cell with three plants around it.
        if (sim.IsSold(SpeciesIds.Lantern) && sim.SeedCount(SpeciesIds.Lantern) == 0 && sim.Campaign.Shop.TryGetValue(SpeciesIds.Lantern, out int lanternPrice) &&
            sim.RewardPoints >= lanternPrice + 2 &&
            Enumerable.Range(0, sim.SlotCount).Any(s => sim.IsPitEmpty(s) && !sim.IsReserved(s) && sim.LightAt(s) < LightTier.Normal && Neighbours(sim, s) >= 3))
            sim.TryBuySeed(SpeciesIds.Lantern);
        if (fixedLamp && sim.SeedCount(Basic) == 0 && Enumerable.Range(0, sim.SlotCount).Any(i => sim.IsPitEmpty(i) && !sim.IsReserved(i) && sim.LightAt(i) >= LightTier.Normal) && !sim.TryBuySeed(Basic))
        {
            int donor = Enumerable.Range(0, sim.SlotCount).Where(i => sim.CanHarvest(i) && sim.LightAt(i) == LightTier.None && sim.Slots[i]!.Species != SpeciesIds.Fern)
                .OrderByDescending(i => sim.Slots[i]!.Darkness).FirstOrDefault(-1);
            if (donor >= 0 && sim.Slots[donor]!.Darkness > 40) sim.TryHarvest(donor);
        }
        // Days 1 to 6: with no seed left and room under the cap, buy one (not in the second half of the day).
        if (!fixedLamp && sim.SeedCount(Basic) == 0 && Count(sim) < cap && sim.ElapsedSeconds < sim.Level.DurationSeconds / 2) sim.TryBuySeed(Basic);
        foreach (var (species, count) in sim.Seeds.OrderBy(s => s.Key == Basic ? 1 : 0).ToList())
            for (int k = 0; k < count && (species != Basic || Count(sim) < cap) && (species != SpeciesIds.Fern || fixedLamp || Count(sim) < cap + 2); k++)
            {
                var def = sim.Campaign.Get(species);
                IEnumerable<int> spots;
                if (species == SpeciesIds.Lantern)
                {
                    // In the dark, where the most plants stand around it; never without two neighbours.
                    spots = Enumerable.Range(0, sim.SlotCount).Where(s => sim.LightAt(s) < LightTier.Normal && Neighbours(sim, s) >= 2)
                        .OrderByDescending(s => Neighbours(sim, s)).ThenBy(s => (int)sim.LightAt(s));
                }
                else
                {
                    double cx = fixedLamp ? sim.LampPosition.X : 1.5, cy = fixedLamp ? sim.LampPosition.Y : 1.5;
                    spots = Enumerable.Range(0, sim.SlotCount)
                        .Where(s => !fixedLamp || species is not (Basic or SpeciesIds.Fern) || sim.LightAt(s) >= LightTier.Normal)
                        .OrderByDescending(s => fixedLamp && sim.LightAt(s) >= LightTier.Normal)
                        .ThenBy(s => def.OnColumn ? ColumnFirst(sim, s) + (sim.LightAt(s) >= LightTier.Normal ? 0 : 1) : Math.Abs(s % sim.GridSize - cx) + Math.Abs(s / sim.GridSize - cy));
                }
                if (!spots.Any(s => sim.TryPlant(s, species))) break;
            }
    }

    /// <summary>
    /// 迭代 14: a vine goes on a column (竹柱, never darkens) before a living bamboo. On the day-12 opening the first
    /// bamboo by cell order is the 4-node one at D1, not a column and in the dark; a bud on a cell with a vine always
    /// goes to the vine, so nothing can keep that bamboo alive, and when it dies the vine dies with it (lost the day,
    /// about 5 runs in 100). The column's card itself says 「可以在根部种菩提藤」.
    /// </summary>
    private static int ColumnFirst(LevelSimulation sim, int cell) =>
        sim.AnchorOf(cell) is var a and >= 0 && sim.Slots[a] is { Column: true } ? 0 : 2;

    private static int Neighbours(LevelSimulation sim, int cell) =>
        Cross(sim, cell).Count(c => sim.AnchorOf(c) is var a and >= 0 && sim.Slots[a] is { Column: false } p && p.Species != SpeciesIds.Sun);

    // ---- Lamps ----------------------------------------------------------------------------------

    private double Need(LevelSimulation sim, LevelPlant p, string? focus, double t)
    {
        if (p.Column) return 0;
        double need = (p.Darkness > 35 ? 4 + p.Darkness / 20 : p.Darkness / 60) + (p.Wilted ? 3 : 0) + (p.Stage == GrowthStage.Mother ? .9 : 1);
        // The day's goal plant: until the goal is met it comes first (a skilled player knows the goal).
        if (p.Species == focus)
            need += p.Species == SpeciesIds.Sun ? (sim.BudsMadeToday == 0 ? 12 : p.Darkness > 15 ? 8 : 1)
                : p.Species == SpeciesIds.Bamboo ? (p.Nodes < 4 ? 8 : 0) : 2;
        if (p.Species == SpeciesIds.Fern && p.Stage < GrowthStage.Normal) need += .5;
        if (Style.Green && p is { Species: SpeciesIds.Pansy, Stage: GrowthStage.Mother, Wilted: false } && !sim.Level.Unlimited)
        {
            double every = sim.Campaign.Get(p.Species).Trait(TraitTypes.Forms)?["turnSeconds", 15] ?? 15;
            double left = sim.RemainingSeconds, toNext = every - p.Turn;
            if (left < 2 * every)
            {
                if (p.Form == PansyForm.Green) { if (toNext < left && p.Darkness < 45) need = -2; }   // would turn back to cyan before the bell
                else if (p.Form == PansyForm.Yellow) { if (toNext <= left) need += 3; }
                else if (toNext + every <= left) need += 1.5;
            }
        }
        return need;
    }

    /// <summary>What lighting these cells is worth: the plants in them, what a lit fern passes on, and (SeeBorrow) cyan pansies next to them.</summary>
    private double Score(LevelSimulation sim, HashSet<int> cells, HashSet<int> others, string? focus, double t)
    {
        double total = 0;
        foreach (int i in cells)
        {
            int a = sim.AnchorOf(i);
            if (a < 0 || sim.Slots[a] is not { } p || others.Contains(a)) continue;
            total += Need(sim, p, focus, t) * (sim.IsFogged(a) ? .6 : 1);
            if (p is { Species: SpeciesIds.Fern, Wilted: false, FernDirection: { } direction } && !sim.IsFogged(a))
                foreach (var (cell, tier) in Band(sim, a, direction))
                    if (!cells.Contains(cell) && !others.Contains(cell)) total += Math.Max(0, Need(sim, sim.Slots[cell]!, focus, t)) * BandWeight[tier];
        }
        if (Style.SeeBorrow)
            for (int i = 0; i < sim.SlotCount; i++)
                if (sim.Slots[i] is { Species: SpeciesIds.Pansy, Stage: GrowthStage.Mother, Form: PansyForm.Cyan, Wilted: false } p &&
                    !cells.Contains(i) && !others.Contains(i) && Cross(sim, i).Any(c => cells.Contains(c) && !sim.IsFogged(c)))
                    total += Math.Max(0, Need(sim, p, focus, t)) * .6;
        return total;
    }

    private static HashSet<int> MainCells(LevelSimulation sim, int x, int y, BeamDirection dir) =>
        Enumerable.Range(0, sim.SlotCount).Where(c => sim.InBeam(c, x, y, dir)).ToHashSet();

    private static HashSet<int> AuxiliaryCells(LevelSimulation sim, int skip = -1)
    {
        var cells = new HashSet<int>();
        for (int j = 0; j < sim.Auxiliary.Count; j++)
        {
            if (j == skip) continue;
            var target = sim.Auxiliary[j].Target;
            int x = (int)target.X, y = (int)target.Y;
            if (x >= 0 && y >= 0 && x < sim.GridSize && y < sim.GridSize) cells.Add(y * sim.GridSize + x);
        }
        return cells;
    }

    private void Aim(LevelSimulation sim, string? focus, double t)
    {
        int here = Array.IndexOf(Ring, sim.Direction);
        var (lx, ly) = ((int)MathF.Round(sim.LampPosition.X), (int)MathF.Round(sim.LampPosition.Y));
        var others = AuxiliaryCells(sim);
        double best = Score(sim, MainCells(sim, lx, ly, sim.Direction), others, focus, t) * 1.2 + .01;
        (int Turns, int Target)? pick = null;
        for (int k = 0; k < 8; k++)
            for (int target = 0; target < sim.SlotCount; target++)
            {
                var dir = Ring[k];
                int x = target % sim.GridSize, y = target / sim.GridSize;
                if (!sim.BeamFits(x, y, dir)) continue;
                double s = Score(sim, MainCells(sim, x, y, dir), others, focus, t) - (Math.Abs(x - lx) + Math.Abs(y - ly)) * .06;
                if (s > best) { best = s; int turns = (k - here + 8) % 8; pick = (turns > 4 ? turns - 8 : turns, target); }
            }
        if (pick is not { } chosen) return;
        bool turned = true;
        for (int i = 0; i < Math.Abs(chosen.Turns) && turned; i++) turned = sim.TryRotateLamp(Math.Sign(chosen.Turns));
        int aim = sim.ClampLampTarget(chosen.Target);
        if (aim >= 0) sim.TryMoveLamp(aim);
    }

    private void AimAuxiliary(LevelSimulation sim, string? focus, double t)
    {
        bool parking = sim.Level.Number == 6 && sim.RemainingSeconds <= 10;
        var main = MainCells(sim, sim.LampTarget % sim.GridSize, sim.LampTarget / sim.GridSize, sim.Direction);
        int sun = parking ? sim.NewestOf(SpeciesIds.Sun) : -1;
        var used = new HashSet<int>(main);
        if (sun >= 0)
        {
            used.Add(sun);
            used.Add(LevelSimulation.CardinalDirections.SelectMany(d => sim.Ray(sun, d, 1)).First());
        }
        for (int j = 0; j < sim.Auxiliary.Count; j++)
        {
            var lamp = sim.Auxiliary[j];
            double Worth(int i)
            {
                var plant = sim.Slots[i]!;
                if (!parking)
                    return Score(sim, new HashSet<int> { i }, used, focus, t) - .08 * Vector2.Distance(lamp.Position, new Vector2(i % sim.GridSize, i / sim.GridSize));
                // The last seconds of day 6: where the lamp will stand for good. Vitality kept alive, and what a fern passes on.
                double worth = sim.VitalityOf(plant);
                if (plant is { Species: SpeciesIds.Fern, FernDirection: { } direction })
                    worth += Band(sim, i, direction).Where(b => !used.Contains(b.Cell)).Sum(b => sim.VitalityOf(sim.Slots[b.Cell]!) * BandWeight[b.Tier]);
                return worth - .01 * Vector2.Distance(lamp.Target, new Vector2(i % sim.GridSize, i / sim.GridSize));
            }
            int target = Enumerable.Range(0, sim.SlotCount).Where(i => sim.Slots[i] is { Column: false } && !used.Contains(i))
                .OrderByDescending(Worth).FirstOrDefault(-1);
            if (target < 0) break;
            used.Add(target);
            sim.MoveLampBy(j + 1, target % sim.GridSize - (int)lamp.Target.X, target / sim.GridSize - (int)lamp.Target.Y);
        }
    }

    /// <summary>灯停着不动: every lamp goes where it lights, or lends light to, the most plants, and stays.</summary>
    private void Park(LevelSimulation sim)
    {
        _parked = true;
        var taken = new HashSet<int>();
        double Worth(HashSet<int> cells)
        {
            double s = 2 * cells.Count(c => sim.Slots[c] != null && !taken.Contains(c));
            s += Enumerable.Range(0, sim.SlotCount).Count(c => sim.Slots[c] != null && !cells.Contains(c) && !taken.Contains(c) && Cross(sim, c).Any(cells.Contains));
            foreach (int c in cells)
                if (sim.Slots[c] is { Species: SpeciesIds.Fern, FernDirection: { } direction }) s += 2 * Band(sim, c, direction).Count();
            return s;
        }
        int here = Array.IndexOf(Ring, sim.Direction);
        double best = -1;
        (int Turns, int Target, HashSet<int> Cells)? pick = null;
        for (int k = 0; k < 8; k++)
            for (int target = 0; target < sim.SlotCount; target++)
            {
                int x = target % sim.GridSize, y = target / sim.GridSize;
                if (!sim.BeamFits(x, y, Ring[k])) continue;
                var cells = MainCells(sim, x, y, Ring[k]);
                double s = Worth(cells);
                if (s > best) { best = s; int turns = (k - here + 8) % 8; pick = (turns > 4 ? turns - 8 : turns, target, cells); }
            }
        if (pick is { } chosen)
        {
            bool turned = true;
            for (int i = 0; i < Math.Abs(chosen.Turns) && turned; i++) turned = sim.TryRotateLamp(Math.Sign(chosen.Turns));
            int aim = sim.ClampLampTarget(chosen.Target);
            if (aim >= 0) sim.TryMoveLamp(aim);
            taken.UnionWith(chosen.Cells);
        }
        for (int j = 0; j < sim.Auxiliary.Count; j++)
        {
            var lamp = sim.Auxiliary[j];
            int target = Enumerable.Range(0, sim.SlotCount).OrderByDescending(c => Worth(new HashSet<int> { c })).First();
            taken.Add(target);
            sim.MoveLampBy(j + 1, target % sim.GridSize - (int)lamp.Target.X, target / sim.GridSize - (int)lamp.Target.Y);
        }
    }

    // ---- Buds -----------------------------------------------------------------------------------

    private void GiveBuds(LevelSimulation sim, double t)
    {
        int sun = Enumerable.Range(0, sim.SlotCount).FirstOrDefault(i => sim.Slots[i] is { Buds: > 0 }, -1);
        if (sun < 0 || t < _nextBud) return;
        var giver = sim.Slots[sun]!;
        var rules = sim.Rules;
        var budTrait = sim.Campaign.Get(giver.Species).Trait(TraitTypes.Buds);
        int maxBuds = (int)(budTrait?["maxBuds", 3] ?? 3);
        double perBud = budTrait?["growthPerBud", 15] ?? 15;
        double budsPerSecond = rules.LightGrowthPerSecond / perBud;

        int vine = Enumerable.Range(0, sim.SlotCount).FirstOrDefault(i => sim.Vines[i] != null, -1);
        int today = vine >= 0 ? vine
            : Enumerable.Range(0, sim.SlotCount).FirstOrDefault(i => sim.Slots[i] is { Species: SpeciesIds.Bamboo, Column: false, Pane: > 0 } p && p.Day == sim.Level.Number, -1);
        var todayPlant = today < 0 ? null : vine >= 0 ? sim.Vines[today] : sim.Slots[today];
        double hold = today < 0 ? 55 : 78;

        // Lanterns out of strong light: one still growing, and the empty one with the most plants around it.
        int lampGrow = -1, lampTarget = -1, most = 0;
        var covered = new HashSet<int>();
        for (int i = 0; i < sim.SlotCount; i++)
        {
            if (sim.Slots[i] is not { Species: SpeciesIds.Lantern } lantern || sim.LightAt(i) == LightTier.Strong) continue;
            if (lantern.Stage < GrowthStage.Normal)
            {
                if (sim.LightAt(i) < LightTier.Normal && lampGrow < 0) lampGrow = i;
                continue;
            }
            var near = Cross(sim, i).Prepend(i).Where(c => sim.Slots[c] is { Column: false } p && p.Species != SpeciesIds.Sun).ToArray();
            if (lantern.Charge > 1) covered.UnionWith(near);
            else if (!lantern.Wilted && near.Length >= 2 && near.Length > most) { most = near.Length; lampTarget = i; }
        }

        var urgent = Enumerable.Range(0, sim.SlotCount).Where(i => i != sun && i != today && sim.Slots[i] is { Column: false } p &&
            sim.LightAt(i) == LightTier.None && p.Darkness >= hold && (!covered.Contains(i) || p.Darkness >= 80) &&
            (p.Stage == GrowthStage.Mother || p.Species is SpeciesIds.Lantern or SpeciesIds.Fern))
            .OrderByDescending(i => sim.Slots[i]!.Darkness).FirstOrDefault(-1);

        bool late = false, spare = true;
        if (todayPlant != null)
        {
            // 迭代 11: the vine too (it used to be left out, so on day 12 the lanterns could take every bud for
            // ever and the vine stood one node short of the lamp until the 400 s cut-off).
            var def = sim.Campaign.Get(todayPlant.Species);
            int goal = vine >= 0 ? sim.VineCap(today) : sim.Campaign.Panes.First(p => p.Id == todayPlant.Pane).Nodes;
            double todo = (goal - todayPlant.Nodes) * ((def.Trait(TraitTypes.Jointing) ?? def.Trait(TraitTypes.Climb))?["growthPerNode", 20] ?? 20) - todayPlant.Growth;
            for (var stage = todayPlant.Stage; stage < def.TopStage; stage++) todo += def.Growth(rules, stage);
            // Day 12 has no clock: plan to reach the lamp by about 90 s, after that every bud goes to the vine.
            double left = sim.Level.Unlimited ? Math.Max(5, 90 - sim.ElapsedSeconds) : sim.RemainingSeconds;
            todo -= sim.LightAt(today) switch { LightTier.Strong => rules.LightGrowthPerSecond, LightTier.Normal => rules.NormalGrowthPerSecond, _ => 0 } * left;
            double budsNeeded = todo / rules.BudGrowth, budsComing = giver.Buds + left * budsPerSecond;
            late = Rush || budsNeeded >= budsComing - 2;
            spare = budsNeeded < budsComing - 2 - 4;   // the bamboo's buds first, four to spare, then the lantern
        }

        int target = -1;
        if (Grow && todayPlant != null)
        {
            var floor = sim.Level.Rewards?.Tasks.FirstOrDefault(c => c.Type == Conditions.Vitality);
            bool enough = floor != null && sim.Vitality >= floor.Min + 5;
            int dying = Enumerable.Range(0, sim.SlotCount).Where(i => i != sun && i != today && sim.Slots[i] is { Column: false } p &&
                    (sim.LightAt(i) == LightTier.None || sim.IsFogged(i)) && p.Darkness >= 70)
                .OrderByDescending(i => sim.Slots[i]!.Darkness).FirstOrDefault(-1);
            int growing = Enumerable.Range(0, sim.SlotCount).Where(i => i != sun && i != today && sim.Slots[i] is { Column: false } p &&
                    p.Species is not (SpeciesIds.Bamboo or SpeciesIds.Sun) && p.Stage < sim.Campaign.Get(p.Species).TopStage)
                .OrderByDescending(i => sim.Slots[i]!.Growth / Math.Max(1, sim.Campaign.Get(sim.Slots[i]!.Species).Growth(rules, sim.Slots[i]!.Stage)))
                .FirstOrDefault(-1);
            target = todayPlant.Darkness >= 60 || late || enough ? today : dying >= 0 ? dying : growing >= 0 ? growing : today;
            if (target >= 0 && sim.TryGiveBud(sun, target)) _nextBud = t + 1;
            return;
        }
        if (Keep && todayPlant != null)
        {
            int dying = Enumerable.Range(0, sim.SlotCount).Where(i => i != sun && i != today && sim.Slots[i] is { Column: false } p &&
                    (sim.LightAt(i) == LightTier.None || sim.IsFogged(i)) && p.Darkness >= 70)
                .OrderByDescending(i => sim.Slots[i]!.Darkness).FirstOrDefault(-1);
            target = todayPlant.Darkness >= 60 || late || dying < 0 ? today : dying;
            if (target >= 0 && sim.TryGiveBud(sun, target)) _nextBud = t + 1;
            return;
        }
        if (todayPlant != null && (todayPlant.Darkness >= 60 || late)) target = today;
        else if (lampGrow >= 0 && lampTarget < 0 && spare) target = lampGrow;
        else if (lampTarget >= 0 && spare) target = lampTarget;
        else if (urgent >= 0) target = urgent;
        else if (todayPlant != null)
        {
            if (sim.LightAt(today) >= LightTier.Normal && giver.Buds < maxBuds) return;
            target = today;
        }
        else if (giver.Buds < maxBuds) return;
        else
            target = Enumerable.Range(0, sim.SlotCount).Where(i => i != sun && sim.Slots[i] is { Column: false, Darkness: > 0 } p && sim.LightAt(i) == LightTier.None)
                .OrderByDescending(i => sim.Slots[i]!.Darkness).FirstOrDefault(-1);
        if (target >= 0 && sim.TryGiveBud(sun, target)) _nextBud = t + 1;
    }
}
