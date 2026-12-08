using System.Linq;

namespace OneBeam.Levels.Domain;

/// <summary>
/// Win, fail and reward-task conditions of a day (data/days.json). A new condition is one more case here.
/// </summary>
public static class Conditions
{
    public const string Vitality = "vitality", BambooNodes = "bambooNodes", FirstBud = "firstBud",
        BreakPane = "breakPane", VineReachesLamp = "vineReachesLamp", SpeciesDies = "speciesDies",
        NoWiltedAtEnd = "noWiltedAtEnd", NoDeaths = "noDeaths", FernBand = "fernBand", DarkAtEnd = "darkAtEnd";

    /// <summary>
    /// 最终版 (第 8、10 天的约定): plants still in an unlit cell (no light at all) — every living plant but the sun flower and
    /// the bamboo columns. On a pane day the reward tasks are judged the moment the pane breaks (Finish), so this is the
    /// field at the break.
    /// </summary>
    public static int InTheDark(LevelSimulation sim) =>
        Enumerable.Range(0, sim.SlotCount).Count(i => sim.Slots[i] is { Column: false } p && p.Species != SpeciesIds.Sun && sim.LightAt(i) == LightTier.None);

    public static bool Holds(ConditionDefinition c, LevelSimulation sim) => sim.AtBreak(c) ?? c.Type switch
    {
        Vitality => sim.Vitality + 1e-9 >= c.Min,
        BambooNodes => sim.MostNodes(c.Species ?? SpeciesIds.Bamboo) >= c.Min,
        FirstBud => sim.BudsMadeToday >= System.Math.Max(1, c.Min),
        BreakPane => sim.IsPaneBroken(c.Pane),
        VineReachesLamp => sim.VineReachedLamp,
        SpeciesDies => sim.DeathsToday.Any(d => (c.Species == null || d.Species == c.Species) &&
            (!c.PlantedToday || d.PlantedDay == sim.Level.Number)),
        NoWiltedAtEnd => sim.Slots.All(p => p == null || !p.Wilted),
        "mothers" => sim.Slots.Count(p => p?.Stage == GrowthStage.Mother) >= c.Min,
        "sowProduced" => sim.SowedProducedSeed,
        "fogSurvival" => !sim.FogDeath,
        "fogLantern" => sim.LanternInFog,
        "earlyNodes" => sim.NodesBefore((int)c.Min, c.BeforeHour),
        FernBand => sim.FernBandMost >= System.Math.Max(1, c.Min),
        NoDeaths => sim.DeathsToday.Count == 0,
        DarkAtEnd => InTheDark(sim) <= c.Max,
        _ => false,
    };

    /// <summary>
    /// 迭代 13: a reward task that can no longer be met today, whatever happens next (a plant has died, a fog death,
    /// the hour of an early-nodes task has passed without the nodes). Tasks judged only at the end (no wilted plants,
    /// mothers at the end) and ones that may still come true are never lost here; nothing is ever ticked before the result.
    /// </summary>
    public static bool Lost(ConditionDefinition c, LevelSimulation sim) => sim.AtBreak(c) is { } atBreak ? !atBreak : c.Type switch
    {
        NoDeaths => sim.DeathsToday.Count > 0,
        "fogSurvival" => sim.FogDeath,
        "earlyNodes" => !sim.NodesBefore((int)c.Min, c.BeforeHour) &&
            sim.ElapsedSeconds >= c.BeforeHour / (sim.Level.ClockHours ?? 24) * sim.Level.DurationSeconds,
        _ => false,
    };

    /// <summary>What the condition asks, for the journal and the result card.</summary>
    public static string Describe(ConditionDefinition c, LevelSimulation sim) => c.Text ?? c.Type switch
    {
        Vitality => $"生机 ≥ {c.Min:0.#}",
        BambooNodes => $"{sim.Campaign.Get(c.Species ?? SpeciesIds.Bamboo).NameIn(sim.Level.Phase)} {c.Min:0} 节",
        FirstBud => $"{sim.Campaign.Get(SpeciesIds.Sun).NameIn(sim.Level.Phase)}结出第一个花苞",
        BreakPane => $"顶破第 {c.Pane} 块玻璃",
        VineReachesLamp => $"{sim.Campaign.Get(SpeciesIds.Bodhi).NameIn(sim.Level.Phase)}缠住灯",
        SpeciesDies => $"{(c.PlantedToday ? "当天种的" : "")}{sim.Campaign.Get(c.Species).NameIn(sim.Level.Phase)}死亡",
        NoWiltedAtEnd => "一天结束时没有蔫着的植株",
        NoDeaths => "当天没有植株死亡",
        DarkAtEnd => $"暗处的植株不超过 {c.Max:0} 株",
        _ => c.Type,
    };
}
