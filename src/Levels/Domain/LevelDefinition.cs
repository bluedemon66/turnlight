using System;
using System.Collections.Generic;

namespace OneBeam.Levels.Domain;

public enum GrowthStage { Seed, Seedling, Normal, Mother }
public enum LevelRunStatus { Playing, Won, Lost }
// The first four values are the original quarter-turn directions; the diagonals are only
// reachable when GrowthRules.EllipseBeam is on (Q/E then turn 45 degrees).
public enum BeamDirection { East, South, West, North, SouthEast, SouthWest, NorthWest, NorthEast }

/// <summary>
/// One level, shown as a day. The five positional values are the old demo's; the rest are the
/// 10-day campaign's (data/days.json) and default to "an old level".
/// </summary>
public sealed record LevelDefinition(int Number, double DurationSeconds, int AddedSeeds,
    int LightRange, double TargetVitality)
{
    /// <summary>Title of the day (预实验, 标准关, …).</summary>
    public string? Name { get; init; }
    public string Phase { get; init; } = LevelPhases.Experiment;
    /// <summary>Seeds added at the start of the day by species; when null, AddedSeeds of the first species.</summary>
    public Dictionary<string, int>? Seeds { get; init; }
    public bool ReserveMarkers { get; init; }
    /// <summary>No 24:00: the day runs until it is won or lost (第 10 天). DurationSeconds is still the length of a clock day.</summary>
    public bool Unlimited { get; init; }
    /// <summary>The scientist empties the field (plants, remains and seeds) before this day begins.</summary>
    public bool ClearField { get; init; }
    public bool LampControl { get; init; } = true;
    public bool CanPause { get; init; } = true;
    /// <summary>Species the fixed lamp stops over (二阶段: the sun flower).</summary>
    public string? LampOver { get; init; }
    /// <summary>Seeds put straight into the field at the start of the day (二阶段：标记格).</summary>
    public IReadOnlyList<PlantAtDefinition> PlantAt { get; init; } = Array.Empty<PlantAtDefinition>();
    public IReadOnlyList<FogDefinition> Fog { get; init; } = Array.Empty<FogDefinition>();
    /// <summary>When null: vitality ≥ TargetVitality at the end.</summary>
    public GoalDefinition? Win { get; init; }
    public IReadOnlyList<ConditionDefinition> Fail { get; init; } = Array.Empty<ConditionDefinition>();
    public RewardDefinition? Rewards { get; init; }
    /// <summary>Debug opening (跳到第 N 天): the field a player who passed the day before usually has.</summary>
    public DayOpening? Opening { get; init; }
    /// <summary>Extra journal lines (实验日志).</summary>
    public string[] Journal { get; init; } = Array.Empty<string>();

    public GoalDefinition Goal => Win ?? new GoalDefinition
    {
        All = new[] { new ConditionDefinition(Conditions.Vitality) { Min = TargetVitality } }
    };

    internal bool IsValidFor(int gridSize) => Number > 0 && double.IsFinite(DurationSeconds) &&
        DurationSeconds > 0 && AddedSeeds >= 0 && LightRange > 0 && LightRange <= gridSize &&
        double.IsFinite(TargetVitality) && TargetVitality >= 0;
}

public sealed record StageRule(double? GrowthToNext, double DarkPerSecond, double WiltAt,
    double DieAt, double Vitality);

/// <summary>
/// Rules shared by every plant and day. The light tiers after LightDarkPerSecond and the root age
/// factors are the 10-day campaign's (植物具体数值 3.2, 4.1); their defaults keep the old configs as they were.
/// </summary>
public sealed record GrowthRules(IReadOnlyList<StageRule> Stages, double LightGrowthPerSecond,
    double LightDarkPerSecond, double MoveSecondsPerSlot, double FirstSeedGrowth,
    double SeedGrowthIncrement, int SeedsPerHarvest, double RecoverDark, double WiltMultiplier,
    double StageDarkRelief = 20, bool EllipseBeam = false, bool DiagonalMove = false,
    bool LeaveRemains = false, int RemainsDays = 3, int HarvestSeeds = 3, int ShovelCost = 0)
{
    /// <summary>Weak light (灯笼草, or the lamp inside fog): growth and darkness per second.</summary>
    public double WeakGrowthPerSecond { get; init; }
    public double WeakDarkPerSecond { get; init; } = -1;
    /// <summary>Direct light under a broken pane.</summary>
    public double DirectGrowthPerSecond { get; init; } = 5;
    public double DirectDarkPerSecond { get; init; } = -3;
    /// <summary>Root age: vitality × (1 + RootAgeVitality × age), darkness without light × (1 − RootAgeDarkRelief × age).</summary>
    public double RootAgeVitality { get; init; }
    public double RootAgeDarkRelief { get; init; }
    /// <summary>0 in the old configs: no root age at all.</summary>
    public int MaxRootAge { get; init; }
    /// <summary>A sun flower bud given to a plant: growth added, darkness taken away.</summary>
    public double BudGrowth { get; init; } = 45;
    public double BudDarkRelief { get; init; } = 36;

    internal void Validate()
    {
        static bool Positive(double value) => double.IsFinite(value) && value > 0;
        if (Stages == null || Stages.Count != 4 || !Positive(LightGrowthPerSecond) ||
            !Positive(-LightDarkPerSecond) || !Positive(MoveSecondsPerSlot) ||
            !Positive(FirstSeedGrowth) || !double.IsFinite(SeedGrowthIncrement) ||
            SeedGrowthIncrement < 0 || SeedsPerHarvest <= 0 || !double.IsFinite(RecoverDark) ||
            RecoverDark < 0 || !double.IsFinite(WiltMultiplier) || WiltMultiplier is < 0 or > 1 ||
            !double.IsFinite(StageDarkRelief) || StageDarkRelief < 0 || RemainsDays <= 0 ||
            HarvestSeeds <= 0 || ShovelCost < 0 || WeakGrowthPerSecond < 0 || DirectGrowthPerSecond < 0 ||
            RootAgeVitality < 0 || RootAgeDarkRelief is < 0 or >= 1 || MaxRootAge < 0)
            throw new ArgumentException("Invalid growth rules.");
        for (int i = 0; i < Stages.Count; i++)
        {
            var s = Stages[i];
            if (s == null || !Positive(s.DarkPerSecond) || !Positive(s.WiltAt) ||
                RecoverDark > s.WiltAt || !Positive(s.DieAt) || s.DieAt <= s.WiltAt ||
                !double.IsFinite(s.Vitality) || s.Vitality < 0 ||
                (i == (int)GrowthStage.Mother ? s.GrowthToNext.HasValue :
                    !s.GrowthToNext.HasValue || !Positive(s.GrowthToNext.Value)))
                throw new ArgumentException("Invalid plant stage.", nameof(Stages));
        }
    }
}

/// <summary>
/// A plant in a pit. The values after SeedsProduced are the campaign's: species, root age (days
/// survived, at most GrowthRules.MaxRootAge), the lantern's stored light, nodes of a bamboo or vine,
/// buds a sun flower holds and has made today, and whether a bamboo has become a column.
/// </summary>
public sealed record LevelPlant(GrowthStage Stage = GrowthStage.Seed, double Growth = 0,
    double Darkness = 0, bool Wilted = false, int SeedsProduced = 0, string Species = SpeciesIds.Base,
    int RootAge = 0, double Charge = 0, int Nodes = 0, int Buds = 0, int BudsToday = 0,
    bool Column = false, int Day = 0, int Pane = 0);

/// <summary>
/// What is left in a pit after a plant withers to death (darkness reaches DieAt), when
/// GrowthRules.LeaveRemains is on. Day is the day (level number) it died on; the remains go
/// by themselves RemainsDays days later, or earlier with the shovel.
/// </summary>
public sealed record LevelRemains(GrowthStage Stage, int Day, string Species = SpeciesIds.Base);

public enum LevelEventKind
{
    Planted, StageUp, Wilted, Recovered, Died, RemainsCleared, SeedMade, Harvested, Shovelled,
    BudMade, BudGiven, NodeGrown, PaneBroken, VineClimbed, VineReachedLamp,
    FogWarning, FogStarted, FogCleared, LampStuck, DayWon, DayLost, RewardEarned, SeedBought, Displaced
}

/// <summary>Something that happened in the rules; sound, interface and scenes subscribe to these.</summary>
public sealed record LevelEvent(LevelEventKind Kind, int Slot = -1, string? Species = null, int Value = 0, string? Text = null);
