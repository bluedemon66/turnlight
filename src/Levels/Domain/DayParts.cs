using System;
using System.Collections.Generic;

namespace OneBeam.Levels.Domain;

/// <summary>
/// One fog of a day (关卡具体数值 4.2): it is announced WarningSeconds before, then covers the
/// cells within Radius of its source for Seconds. Times are clock hours (0–24 over the day).
/// A fog with Every repeats every that many game seconds from AtHour (第 12 天, 不限时).
/// The source is a named vent, a fixed point, or the vent nearest to a plant of a species.
/// With several Vents they take turns.
/// </summary>
public sealed record FogDefinition
{
    public double AtHour { get; init; }
    public double? Every { get; init; }
    public double Seconds { get; init; } = 20;
    public double? MinSeconds { get; init; }
    public double DarkMultiplier { get; init; } = 1;
    public double WarningSeconds { get; init; } = 15;
    public double Radius { get; init; } = 2;
    public string[] Vents { get; init; } = Array.Empty<string>();
    public double[]? At { get; init; }
    /// <summary>Species whose plant the fog comes close to (the vent nearest to it).</summary>
    public string? Near { get; init; }
}

/// <summary>
/// A condition for winning, losing or a reward task. New conditions only add a type in
/// <see cref="Conditions"/>.
/// Types: vitality (min), bambooNodes (min), firstBud, breakPane (pane), vineReachesLamp,
/// speciesDies (species, plantedToday), noWiltedAtEnd, noDeaths, darkAtEnd (max).
/// </summary>
public sealed record ConditionDefinition(string Type)
{
    public double Min { get; init; }
    /// <summary>最终版: darkAtEnd — at most this many plants left in the dark.</summary>
    public double Max { get; init; }
    public string? Species { get; init; }
    public int Pane { get; init; }
    public double BeforeHour { get; init; }
    public bool PlantedToday { get; init; }
    /// <summary>Reward tasks: points and the text on the result card.</summary>
    public int Points { get; init; }
    public string? Text { get; init; }
}

/// <summary>
/// How a day is won. "end": judged at 24:00. "immediate": won the moment every condition holds,
/// lost at 24:00 if they never did (and never for an unlimited day).
/// </summary>
public sealed record GoalDefinition
{
    public string When { get; init; } = "end";
    public IReadOnlyList<ConditionDefinition> All { get; init; } = Array.Empty<ConditionDefinition>();
    public bool Immediate => When == "immediate";
}

/// <summary>Reward points of a day (关卡具体数值 4.3): for passing, and each task done.</summary>
public sealed record RewardDefinition
{
    public int Pass { get; init; }
    public IReadOnlyList<ConditionDefinition> Tasks { get; init; } = Array.Empty<ConditionDefinition>();
}

/// <summary>A plant in the debug opening of a day (「预期开局场面」).</summary>
public sealed record StartPlant(string Species, int X, int Y)
{
    public GrowthStage Stage { get; init; } = GrowthStage.Mother;
    public int RootAge { get; init; }
    public double Growth { get; init; }
    public int Nodes { get; init; }
    public double Charge { get; init; }
    public int Buds { get; init; }
    public bool Column { get; init; }
    /// <summary>三色堇母体: its form and the seconds it has collected towards the next one.</summary>
    public PansyForm Form { get; init; }
    public double Turn { get; init; }
    public BeamDirection? FernDirection { get; init; }
}

/// <summary>
/// 第 5 天过关: the mother of From with the highest root age makes Count seeds of Species (变异种子).
/// Fallback: still given when there is no such mother (otherwise day 6 cannot be played).
/// </summary>
public sealed record MutantSeedDefinition
{
    public string Species { get; init; } = SpeciesIds.Sun;
    public string From { get; init; } = SpeciesIds.Pansy;
    public int Count { get; init; } = 1;
    public bool Fallback { get; init; } = true;
}

/// <summary>
/// 结算时花苞变种子: each bud still on a plant of From becomes a seed of Species with Chance; after
/// that the bag holds at least Min of them (第 8、10 天保底).
/// </summary>
public sealed record BudSeedDefinition
{
    public string Species { get; init; } = SpeciesIds.Lantern;
    public string From { get; init; } = SpeciesIds.Sun;
    public double Chance { get; init; }
    public int Min { get; init; }
}

/// <summary>The debug opening of a day: plants, panes already broken, seeds and points on hand.</summary>
public sealed record DayOpening
{
    public IReadOnlyList<StartPlant> Plants { get; init; } = Array.Empty<StartPlant>();
    public int[] BrokenPanes { get; init; } = Array.Empty<int>();
    public Dictionary<string, int> Seeds { get; init; } = new();
    public int Points { get; init; }
    /// <summary>Vines already on columns: species bodhi, cell of the column.</summary>
    public IReadOnlyList<StartPlant> Vines { get; init; } = Array.Empty<StartPlant>();
}

/// <summary>
/// Strong: the lamp, and the sky under a broken pane. Normal: strong light a plant has stored or
/// passed on once (it still makes plants grow, slower). Weak: passed on twice, or the lamp inside fog.
/// </summary>
public enum LightTier { None, Weak, Normal, Strong }
