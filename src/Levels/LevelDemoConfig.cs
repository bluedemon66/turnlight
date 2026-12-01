using System;
using System.Text.Json;
using Godot;
using OneBeam.Levels.Domain;

namespace OneBeam.Levels;

/// <summary>
/// Interface switches for the camera-feed scene (data/camera-levels.json "interface").
/// There is no settings menu yet, so the two card switches live here.
/// </summary>
public sealed record InterfaceSettings(
    double HoursPerDay = 24,
    bool AutoCardsForLitPlants = false,
    bool CloseCardsOnSpeedChange = true,
    double StuckMessageSeconds = 1.5,
    double MessageSeconds = 2.3,
    double NearWiltDarkness = 54,
    double ClockLateHours = 3,
    int[]? ClockMilestoneHours = null,
    string? PlantSpecies = null,
    double RoomLoopDb = -22,
    double CardHoverGraceSeconds = 0.6)
{
    /// <summary>Hours at which the clock gives a stronger beat (dawn, noon, dusk).</summary>
    // RoomLoopDb: volume of A3, the plant-scale room loop from day 7 (dB; very quiet, the user asked for no hum).
    public int[] Milestones => ClockMilestoneHours ?? new[] { 6, 12, 18 };
}

/// <summary>
/// A level config. The old demo (levels-demo.json) lists its levels; the camera build
/// (camera-levels.json) names the campaign files instead: Species (data/species.json) and Days
/// (data/days.json), read into <see cref="Campaign"/> and <see cref="Levels"/>.
/// </summary>
public sealed record LevelDemoConfig(int GridSize, GrowthRules Rules, LevelDefinition[]? Levels = null,
    InterfaceSettings? Interface = null, string? Species = null, string? Days = null)
{
    public InterfaceSettings Ui => Interface ?? new InterfaceSettings();
    public CampaignRules Campaign { get; private init; } = CampaignRules.Single;

    private const string ConfigPath = "res://data/levels-demo.json";

    public static LevelDemoConfig Load(string path = ConfigPath)
    {
        var options = new JsonSerializerOptions(CampaignData.Options);
        var config = JsonSerializer.Deserialize<LevelDemoConfig>(FileAccess.GetFileAsString(path), options)
            ?? throw new InvalidOperationException("Empty level config.");
        if (config.Species != null && config.Days != null)
        {
            var (campaign, days) = CampaignData.Parse(FileAccess.GetFileAsString(config.Species),
                FileAccess.GetFileAsString(config.Days));
            config = config with { Levels = days, Campaign = campaign };
        }

        // One or more levels numbered 1, 2, ...
        bool numbered = config is { GridSize: > 0, Rules: not null, Levels.Length: > 0 };
        for (int i = 0; numbered && i < config.Levels!.Length; i++)
            numbered = config.Levels[i]?.Number == i + 1;
        if (!numbered)
            throw new InvalidOperationException("Expected demo levels numbered from 1.");

        return config;
    }
}
