using Godot;
using OneBeam.Levels.Domain;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>What the interface says about a plant: its art, names and how far it is to its next step.</summary>
public static class PlantInfo
{
    /// <summary>Picture set in art/plants for a species (sun → sunbloom).</summary>
    public static string ArtOf(LevelSimulation sim, string species)
    {
        string id = sim.Campaign.Get(species).Art ?? species;
        return PlantCatalog.Has(id) ? id : PlantCatalog.Default;
    }

    public static string Name(LevelSimulation sim, string species) =>
        sim.Campaign.Get(species).NameIn(sim.Level.Phase);

    /// <summary>Growth needed for the next stage, node, bud or seed.</summary>
    public static double Goal(LevelSimulation sim, LevelPlant p)
    {
        var def = sim.Campaign.Get(p.Species);
        if (p.Stage < def.TopStage) return def.Growth(sim.Rules, p.Stage);
        if (def.Trait(TraitTypes.Buds) is { } buds) return buds["growthPerBud", 30];
        if ((def.Trait(TraitTypes.Jointing) ?? def.Trait(TraitTypes.Climb)) is { } nodes) return nodes["growthPerNode", 20];
        return sim.Rules.FirstSeedGrowth + p.SeedsProduced * sim.Rules.SeedGrowthIncrement;
    }

    /// <summary>What the growth row counts towards: 生长, 结籽, 结苞, 拔节, 攀爬.</summary>
    public static string GoalWord(LevelSimulation sim, LevelPlant p)
    {
        var def = sim.Campaign.Get(p.Species);
        if (p.Stage < def.TopStage) return "生长";
        if (def.Has(TraitTypes.Buds)) return "结苞";
        if (def.Has(TraitTypes.Jointing)) return "拔节";
        if (def.Has(TraitTypes.Climb)) return "攀爬";
        return "结籽";
    }

    /// <summary>Height the picture is stretched to for its nodes (竹节, 藤段).</summary>
    public static float Stretch(LevelPlant p) => 1 + .16f * p.Nodes;

    public static Color TierColor(LightTier tier) => tier switch
    {
        LightTier.Direct => new Color(1, .93f, .7f, .26f),
        LightTier.Weak => new Color(1, .84f, .45f, .13f),
        _ => Colors.Transparent,
    };
}
