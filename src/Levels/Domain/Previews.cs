using System;

namespace OneBeam.Levels.Domain;

/// <summary>
/// What one bud would do to a plant (迭代 6, for the interface's preview). Valid is false where
/// TryGiveBud would refuse. StagesUp counts stages gained (Stage is the stage after); NodesUp the
/// nodes a bamboo or vine would add (AtCap: it has all the nodes it can have now); FormTo the form
/// a pansy mother turns to; Charge the lantern's stored light added (Full: at capacity after).
/// </summary>
public sealed record BudPreview(bool Valid, string Species = "", bool Vine = false, bool Revives = false,
    bool StillWilted = false, int StagesUp = 0, GrowthStage Stage = GrowthStage.Seed, int NodesUp = 0,
    bool AtCap = false, PansyForm? FormTo = null, double Charge = 0, bool Full = false, bool Lantern = false);

/// <summary>
/// 迭代 6: read-only previews for the interface — what a bud would do, before the player gives it.
/// Nothing here changes the day: no events, no seeds, no node times. The arithmetic follows TryGiveBud
/// and Grow; a test (rule_checks is not needed: the interface compares nothing it acts on) can check
/// that a preview matches the bud once given.
/// </summary>
public sealed partial class LevelSimulation
{
    public BudPreview PreviewBud(int from, int to)
    {
        int sun = AnchorOf(from), target = AnchorOf(to);
        if (sun < 0 || target < 0 || sun == target || _slots[sun] is not { Buds: > 0 }) return new BudPreview(false);
        bool vine = _vines[target] != null;
        var plant = vine ? _vines[target]! : _slots[target];
        if (plant == null || (plant.Column && !vine)) return new BudPreview(false);
        var def = Campaign.Get(plant.Species);
        var storage = def.Trait(TraitTypes.StoreLight);

        if (storage != null)
        {
            double left = Math.Max(0, plant.Darkness - Rules.BudLanternDarkRelief);
            bool wilted = plant.Wilted && left > Rules.RecoverDark + Epsilon;
            if ((int)plant.Stage < (int)storage["fromStage", 2])
            {
                var (ups, stage) = StagesFrom(def, plant.Stage, plant.Growth + Rules.BudLanternGrowth);
                return new BudPreview(true, plant.Species, vine, plant.Wilted && !wilted, wilted, ups, stage, Lantern: true);
            }
            double capacity = storage["capacity", 60];
            double charged = Math.Min(capacity, plant.Charge + Rules.BudLanternCharge);
            return new BudPreview(true, plant.Species, vine, plant.Wilted && !wilted, wilted, 0, plant.Stage,
                Charge: charged - plant.Charge, Full: charged >= capacity - Epsilon, Lantern: true);
        }

        double darkness = Math.Max(0, plant.Darkness - Rules.BudDarkRelief);
        bool stillWilted = plant.Wilted && darkness > Rules.RecoverDark + Epsilon;
        double growth = plant.Growth + Rules.BudGrowth;
        var (stagesUp, top) = StagesFrom(def, plant.Stage, growth);
        if (stagesUp > 0)
        {
            // What is left over after the stages (Grow takes each stage's need off in turn).
            var s = plant.Stage;
            while (s < top) { growth = Math.Max(0, growth - def.Growth(Rules, s)); s++; }
        }
        int nodesUp = 0;
        bool atCap = false;
        if (top == def.TopStage && def.Trait(TraitTypes.Buds) == null &&
            (def.Trait(TraitTypes.Jointing) ?? def.Trait(TraitTypes.Climb)) is { } nodesTrait)
        {
            double per = nodesTrait["growthPerNode", 20];
            int cap = vine ? VineCap(target) : NodeCap(target, nodesTrait);
            int nodes = plant.Nodes;
            atCap = nodes >= cap;
            while (growth + Epsilon >= per && nodes < cap) { growth = Math.Max(0, growth - per); nodes++; }
            nodesUp = nodes - plant.Nodes;
        }
        PansyForm? formTo = null;
        if (!stillWilted && FormsOf(plant) is { } forms)
        {
            var form = plant.Form;
            for (int k = 0; k < (int)forms["budTurns", 1]; k++) form = NextForm(form);
            formTo = form;
        }
        return new BudPreview(true, plant.Species, vine, plant.Wilted && !stillWilted, stillWilted, stagesUp, top, nodesUp, atCap, formTo);
    }

    private (int Ups, GrowthStage Stage) StagesFrom(SpeciesDefinition def, GrowthStage stage, double growth)
    {
        int ups = 0;
        while (stage < def.TopStage && growth + Epsilon >= def.Growth(Rules, stage))
        {
            growth = Math.Max(0, growth - def.Growth(Rules, stage));
            stage++;
            ups++;
        }
        return (ups, stage);
    }
}
