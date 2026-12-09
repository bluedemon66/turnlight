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
    /// <summary>Multiplier on the darkness per second by stage (灯笼草 0.5; 窜天竹 0.5 from normal).</summary>
    public double[]? DarkMultiplier { get; init; }
    /// <summary>Vitality per stage (seed, seedling, normal, mother).</summary>
    public double[]? Vitality { get; init; }
    /// <summary>Highest stage: Mother for most; Normal for plants that grow in nodes (窜天竹, 菩提藤).</summary>
    public GrowthStage TopStage { get; init; } = GrowthStage.Mother;
    /// <summary>Seeds a mother makes each time (0: none); GrowthRules.SeedsPerHarvest when null.</summary>
    public int? SeedsPerSet { get; init; }
    public bool CanHarvest { get; init; } = true;
    /// <summary>Seeds a harvest gives; GrowthRules.HarvestSeeds when null.</summary>
    public int? HarvestSeeds { get; init; }
    /// <summary>Growth a mother needs for its first seed, and how much more for each later one (折光蕨 30n); GrowthRules' when null.</summary>
    public double? FirstSeedGrowth { get; init; }
    public double? SeedGrowthIncrement { get; init; }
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

    public double DarkFactor(GrowthStage stage) =>
        DarkMultiplier is { } m && (int)stage < m.Length ? m[(int)stage] : 1;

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
    public const string StoreLight = "storeLight", Jointing = "jointing", Buds = "buds", Climb = "climb",
        Forms = "forms", Refract = "refract";
}

public static class LevelPhases
{
    public const string Experiment = "experiment", Breakthrough = "breakthrough", Pull = "pull";
}

/// <summary>A glass pane in the dome: a bamboo inside its cells that reaches Nodes breaks it; the cells then get direct light.</summary>
public sealed record PaneDefinition(int Id, int X, int Y, int Nodes)
{
    public int Size { get; init; } = 1;
    /// <summary>Where the day's bamboo seed is put (top-left of its footprint), inside the pane's cells.</summary>
    public int[] Marker { get; init; } = Array.Empty<int>();

    public bool Covers(int x, int y) => x >= X && x < X + Size && y >= Y && y < Y + Size;
}

/// <summary>Everything that is the same for every day: species, panes, fog vents, the seed shop.</summary>
public sealed record LampOffer(int Day, int Price);

/// <summary>
/// Moving a plant or remains to an empty cell: the first move of a day costs BaseCost reward points,
/// each later one CostStep more. KeepState: growth, darkness, root age and buds go along unchanged.
/// </summary>
public sealed record RelocationRules
{
    public int FromDay { get; init; } = 7;
    public int BaseCost { get; init; } = 1;
    public int CostStep { get; init; } = 1;
    public bool KeepState { get; init; } = true;
    /// <summary>Whether two plants or remains may change places (12-07).</summary>
    public bool Swap { get; init; }
    /// <summary>How many moves one swap counts as, for the price of the next move.</summary>
    public int SwapMoves { get; init; } = 1;
    /// <summary>The price of a swap, apart from the price of a move to an empty cell; null takes BaseCost / CostStep.</summary>
    public int? SwapBaseCost { get; init; }
    public int? SwapCostStep { get; init; }
    /// <summary>Whether a swap may put another plant onto the day's marker (sowing there stays the bamboo's alone).</summary>
    public bool SwapOntoMarker { get; init; }
    /// <summary>卡死兜底 (12-07): a blocked marker on a full field with nothing to harvest frees one cell at random.</summary>
    public UnblockRules? Unblock { get; init; }
    public string[] FixedSpecies { get; init; } = Array.Empty<string>();
}

/// <summary>
/// 标记格卡死的兜底: when the shown marker is occupied, no cell is empty and no mother can be harvested,
/// one plant is taken away at random (no remains, no seeds) so the player can move the blocker there.
/// KeepSpecies are never taken; the bamboo and columns never are either. With only remains left to
/// take, one of those is cleared instead.
/// </summary>
public sealed record UnblockRules
{
    public bool Enabled { get; init; }
    /// <summary>12-07: also checked while the day is being set up (before 「开始」), as soon as the marker shows.</summary>
    public bool AtSetup { get; init; } = true;
    public string[] KeepSpecies { get; init; } = Array.Empty<string>();
}

public sealed record CampaignRules
{
    public IReadOnlyList<SpeciesDefinition> Species { get; init; } = Array.Empty<SpeciesDefinition>();
    public IReadOnlyList<PaneDefinition> Panes { get; init; } = Array.Empty<PaneDefinition>();
    /// <summary>Fog vents on the edge of the field: name → [x, y] in cells (may lie just outside).</summary>
    public Dictionary<string, double[]> Vents { get; init; } = new();
    /// <summary>Reward points per seed (商店：苜蓿 2、灯笼草 3).</summary>
    public Dictionary<string, int> Shop { get; init; } = new();

    /// <summary>The first day a species is sold (折光蕨第 4 天起); from day 1 when not listed.</summary>
    public Dictionary<string, int> ShopFromDay { get; init; } = new();
    /// <summary>Seeds that stay in the bag overnight (变异种子、灯笼草种子); the others are counted into points and dropped.</summary>
    public string[] CarrySeeds { get; init; } = Array.Empty<string>();

    public Dictionary<string,int> SeedsPerPoint { get; init; } = new();
    public int LampMargin { get; init; }
    public LampOffer[] AuxiliaryOffers { get; init; } = Array.Empty<LampOffer>();
    public int SeedPointLimit { get; init; }
    /// <summary>搬家 (第 7 天起铲子换成搬家); null: the shovel every day.</summary>
    public RelocationRules? Relocation { get; init; }
    /// <summary>On a day whose goal is a pane, the bamboo seed only goes on that pane's marker.</summary>
    public bool BambooOnlyOnMarker { get; init; }
    /// <summary>
    /// 最终版 (12-07): the optional 约定 from day 7 (days.json "laterPacts", default true). false: no reward of any kind
    /// from day 7, as 落雪 set it (「第 6 天起不再发奖励点」).
    /// </summary>
    public bool LaterPacts { get; init; } = true;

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
    public const string Base = "alfalfa", Lantern = "lantern", Bamboo = "bamboo", Sun = "sun", Bodhi = "bodhi",
        Pansy = "pansy", Fern = "fern";
}
