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
        // 三色堇 has one picture set per mother form (pansy_cyan / _yellow / _green); the young stages are the same in all three.
        return PlantCatalog.Has(id) ? id : PlantCatalog.Has(id + "_cyan") ? id + "_cyan" : PlantCatalog.Default;
    }

    /// <summary>Picture set for a plant on the field: a pansy mother by the form it has now.</summary>
    public static string ArtOf(LevelSimulation sim, LevelPlant plant)
    {
        string id = sim.Campaign.Get(plant.Species).Art ?? plant.Species;
        if (plant.Stage == GrowthStage.Mother && sim.Campaign.Get(plant.Species).Has(TraitTypes.Forms) &&
            $"{id}_{plant.Form.ToString().ToLowerInvariant()}" is var form && PlantCatalog.Has(form)) return form;
        return ArtOf(sim, plant.Species);
    }

    /// <summary>What a seed is called in the seed bar and the shop (光源母体的种子是「变异种子」).</summary>
    public static string SeedName(LevelSimulation sim, string species) =>
        species == SpeciesIds.Sun ? "变异种子" : Name(sim, species) + "种子";

    public static string FormName(PansyForm form) => form switch { PansyForm.Cyan => "青形", PansyForm.Yellow => "黄形", _ => "绿形" };

    /// <summary>One line on what the form does (信息卡).</summary>
    public static string FormEffect(PansyForm form) => form switch
    {
        PansyForm.Cyan => "借光：自身没被强光照到、上下左右格存在强光时得到普通光",
        PansyForm.Yellow => "挡雾：它和上下左右四格不受迷雾影响",
        _ => "丰收：生机值最高，收割时得到的种子最多",
    };

    public static string Name(LevelSimulation sim, string species) =>
        sim.Campaign.Get(species).NameIn(PhaseOverride ?? sim.Level.Phase);

    /// <summary>
    /// 追加版 (第 7 天演出): while the opening of day 7 still looks like days 1–6, the plants keep their experiment
    /// names (光源母体), though the day is already 7. Null the rest of the time.
    /// </summary>
    public static string? PhaseOverride { get; set; }

    /// <summary>Growth needed for the next stage, node, bud or seed.</summary>
    public static double Goal(LevelSimulation sim, LevelPlant p)
    {
        var def = sim.Campaign.Get(p.Species);
        if (p.Stage < def.TopStage) return def.Growth(sim.Rules, p.Stage);
        if (def.Trait(TraitTypes.Buds) is { } buds) return buds["growthPerBud", 30];
        if ((def.Trait(TraitTypes.Jointing) ?? def.Trait(TraitTypes.Climb)) is { } nodes) return nodes["growthPerNode", 20];
        return (def.FirstSeedGrowth ?? sim.Rules.FirstSeedGrowth) + p.SeedsProduced * (def.SeedGrowthIncrement ?? sim.Rules.SeedGrowthIncrement);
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
        LightTier.Strong => new Color(1, .93f, .7f, .26f),
        LightTier.Normal => new Color(1, .88f, .55f, .2f),
        LightTier.Weak => new Color(1, .84f, .45f, .13f),
        _ => Colors.Transparent,
    };
}
