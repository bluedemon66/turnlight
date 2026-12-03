using System;
using System.Collections.Generic;
using System.Linq;

namespace OneBeam.Levels.Domain;

/// <summary>
/// One kind of plant, written as "what differs from the base plant" (苜蓿, the plant of the standard
/// level). Anything left null uses GrowthRules. Feishu 《一束光线》植物具体数值 1.2, data/species.json.
/// </summary>
public sealed record SpeciesDefinition(string Id, string Name)
{
    /// <summary>Name the player sees from the breakthrough phase on (光源母体 becomes 阳光花).</summary>
    public string? LaterName { get; init; }
    /// <summary>Picture set in art/plants (sun → sunbloom); the id when null.</summary>
    public string? Art { get; init; }
    /// <summary>Core plants are scheduled into days; extension plants only carry their data for now.</summary>
    public bool Core { get; init; }
    /// <summary>Cells covered: width, height. The plant's slot is the top-left cell. 0×0: grows on a column (菩提藤).</summary>
    public int[] Footprint { get; init; } = { 1, 1 };
    public double GrowthRate { get; init; } = 1;
    /// <summary>Growth from seed to seedling, seedling to normal, normal to mother.</summary>
    public double[]? GrowthToNext { get; init; }
    /// <summary>Darkness per second without light, per stage (seed, seedling, normal, mother).</summary>
    public double[]? DarkPerSecond { get; init; }
    /// <summary>Vitality per stage (seed, seedling, normal, mother).</summary>
    public double[]? Vitality { get; init; }
    /// <summary>Highest stage: Mother for most; Normal for plants that grow in nodes (窜天竹, 菩提藤).</summary>
    public GrowthStage TopStage { get; init; } = GrowthStage.Mother;
    /// <summary>Seeds a mother makes each time (0: none); GrowthRules.SeedsPerHarvest when null.</summary>
    public int? SeedsPerSet { get; init; }
    public bool CanHarvest { get; init; } = true;
    /// <summary>Seeds a harvest gives; GrowthRules.HarvestSeeds when null.</summary>
    public int? HarvestSeeds { get; init; }
    /// <summary>Trait components (储光放光, 拔节, 花苞, 攀爬, …). Types the rules do not know yet are kept as data.</summary>
    public IReadOnlyList<TraitDefinition> Traits { get; init; } = Array.Empty<TraitDefinition>();

    public int Width => Footprint.Length > 0 ? Footprint[0] : 1;
    public int Height => Footprint.Length > 1 ? Footprint[1] : 1;
    public bool OnColumn => Width == 0 || Height == 0;

    public TraitDefinition? Trait(string type) => Traits.FirstOrDefault(t => t.Type == type);
    public bool Has(string type) => Trait(type) != null;

    public string NameIn(string phase) => phase != LevelPhases.Experiment && LaterName != null ? LaterName : Name;

    public double Growth(GrowthRules rules, GrowthStage stage) =>
        GrowthToNext is { } g && (int)stage < g.Length ? g[(int)stage] : rules.Stages[(int)stage].GrowthToNext ?? double.PositiveInfinity;

    public double Dark(GrowthRules rules, GrowthStage stage) =>
        DarkPerSecond is { } d && (int)stage < d.Length ? d[(int)stage] : rules.Stages[(int)stage].DarkPerSecond;

    public double StageVitality(GrowthRules rules, GrowthStage stage) =>
        Vitality is { } v && (int)stage < v.Length ? v[(int)stage] : rules.Stages[(int)stage].Vitality;
}

/// <summary>
/// A trait component on a species: a type the plant simulation knows how to run, and its numbers.
/// Known now: storeLight (灯笼草), jointing (窜天竹), buds (光源母体), climb (菩提藤).
/// The extension plants' traits (emitLight, shadeGrowth, parasite, dispelFog, moisten, refract,
/// rootLink, windSeeding) are written in the data but not run yet.
/// </summary>
public sealed record TraitDefinition(string Type)
{
    public Dictionary<string, double> Values { get; init; } = new();
    public string? Note { get; init; }

    public double this[string key, double fallback] => Values.TryGetValue(key, out var v) ? v : fallback;
}

public static class TraitTypes
{
    public const string StoreLight = "storeLight", Jointing = "jointing", Buds = "buds", Climb = "climb";
}

public static class LevelPhases
{
    public const string Experiment = "experiment", Breakthrough = "breakthrough", Pull = "pull";
}

/// <summary>A glass pane in the dome: a bamboo inside its cells that reaches Nodes breaks it; the cells then get direct light.</summary>
public sealed record PaneDefinition(int Id, int X, int Y, int Nodes)
{
    public int Size { get; init; } = 2;
    /// <summary>Where the day's bamboo seed is put (top-left of its footprint), inside the pane's cells.</summary>
    public int[] Marker { get; init; } = Array.Empty<int>();

    public bool Covers(int x, int y) => x >= X && x < X + Size && y >= Y && y < Y + Size;
}

/// <summary>Everything that is the same for every day: species, panes, fog vents, the seed shop.</summary>
public sealed record CampaignRules
{
    public IReadOnlyList<SpeciesDefinition> Species { get; init; } = Array.Empty<SpeciesDefinition>();
    public IReadOnlyList<PaneDefinition> Panes { get; init; } = Array.Empty<PaneDefinition>();
    /// <summary>Fog vents on the edge of the field: name → [x, y] in cells (may lie just outside).</summary>
    public Dictionary<string, double[]> Vents { get; init; } = new();
    /// <summary>Reward points per seed (商店：苜蓿 2、灯笼草 3).</summary>
    public Dictionary<string, int> Shop { get; init; } = new();

    public string DefaultSpecies => Species.Count > 0 ? Species[0].Id : SpeciesIds.Base;

    public SpeciesDefinition Get(string? id) =>
        Species.FirstOrDefault(s => s.Id == id) ?? Species.FirstOrDefault() ?? BaseSpecies;

    public bool Knows(string id) => Species.Any(s => s.Id == id);

    private static readonly SpeciesDefinition BaseSpecies = new(SpeciesIds.Base, "苜蓿") { Core = true };

    /// <summary>The old single-plant configs: one base species that takes every number from GrowthRules.</summary>
    public static CampaignRules Single { get; } = new() { Species = new[] { BaseSpecies } };
}

public static class SpeciesIds
{
    public const string Base = "alfalfa", Lantern = "lantern", Bamboo = "bamboo", Sun = "sun", Bodhi = "bodhi";
}
