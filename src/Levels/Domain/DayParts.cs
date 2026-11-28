using System;
using System.Collections.Generic;

namespace OneBeam.Levels.Domain;

/// <summary>
/// One fog of a day (关卡具体数值 4.2): it is announced WarningSeconds before, then covers the
/// cells within Radius of its source for Seconds. Times are clock hours (0–24 over the day).
/// A fog with Every repeats every that many game seconds from AtHour (第 10 天, 不限时).
/// The source is a named vent, a fixed point, or the vent nearest to a plant of a species.
/// With several Vents they take turns.
/// </summary>
public sealed record FogDefinition
{
    public double AtHour { get; init; }
    public double? Every { get; init; }
    public double Seconds { get; init; } = 20;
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
/// speciesDies (species, plantedToday), noWiltedAtEnd, noDeaths.
/// </summary>
public sealed record ConditionDefinition(string Type)
{
    public double Min { get; init; }
    public string? Species { get; init; }
    public int Pane { get; init; }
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

/// <summary>A seed put straight into the field at the start of the day (二阶段没有种子库).</summary>
public sealed record PlantAtDefinition(string Species)
{
    /// <summary>Plant on this pane's marker.</summary>
    public int Pane { get; init; }
    public int[]? Cell { get; init; }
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

public enum LightTier { None, Weak, Standard, Direct }
