using System.Linq;

namespace OneBeam.Levels.Domain;

/// <summary>
/// Win, fail and reward-task conditions of a day (data/days.json). A new condition is one more case here.
/// </summary>
public static class Conditions
{
    public const string Vitality = "vitality", BambooNodes = "bambooNodes", FirstBud = "firstBud",
        BreakPane = "breakPane", VineReachesLamp = "vineReachesLamp", SpeciesDies = "speciesDies",
        NoWiltedAtEnd = "noWiltedAtEnd", NoDeaths = "noDeaths", FernBand = "fernBand";

    public static bool Holds(ConditionDefinition c, LevelSimulation sim) => c.Type switch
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
        SpeciesDies => $"{sim.Campaign.Get(c.Species).NameIn(sim.Level.Phase)}{(c.PlantedToday ? "（当天种的）" : "")}死亡",
        NoWiltedAtEnd => "结算时没有蔫着的植株",
        NoDeaths => "当天没有植株死亡",
        _ => c.Type,
    };
}
