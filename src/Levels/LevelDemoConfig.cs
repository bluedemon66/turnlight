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
    double CardHoverGraceSeconds = 0.6,
    float LightFeedbackSeconds = .25f,
    float MediumFeedbackSeconds = .75f,
    float HeavyFeedbackSeconds = 1.5f,
    int HeavyFeedbackPerDay = 3,
    // 12-07 the player's camera: nearest distance as a share of the default (the default is the far end and
    // shows the whole field), how far it turns sideways / up / down, one wheel notch, and degrees per dragged pixel.
    float CameraNearZoom = .5f,
    float CameraYawDegrees = 32,
    float CameraPitchUpDegrees = 9,
    float CameraPitchDownDegrees = 7,
    float CameraWheelStep = .09f,
    float CameraDragDegreesPerPixel = .18f,
    // 12-07 阶段切换和开局: the breakthrough's view (lower by this pitch, nearer by this zoom), how much of the monitor
    // finish goes (0–1), how long the shift after 「现在，轮到你了」 takes; a new day's camera starts at arriveZoom and eases out.
    float BreakthroughPitchDegrees = -3,
    float BreakthroughZoom = .95f,
    float BreakthroughLive = .6f,
    float PhaseShiftSeconds = 3,
    float CameraArriveSeconds = 1.4f,
    float CameraArriveZoom = .9f,
    // 迭代 2: the picture answering sowing, moving, growing, harvesting and giving a bud (ActionFeedback).
    bool ActionFeedback = true,
    // 迭代 3: 窜天竹 / 菩提藤 painted (BambooPaint: grain, veins, brush-weight ink, the broken-glass hole, the vine
    // creeping over the pane to a lamp just above it, the long bamboo shadow); false: the 12-07 flat drawing.
    bool BambooPainted = true,
    // 迭代 3: a soft dark spot on the soil where each plant meets it (FieldOverlay.DrawContacts).
    bool SoilContact = true,
    // 迭代 4: picture quality, high / medium / low (GraphicsQuality); high is 迭代 3's picture. With QualityAutoLower the
    // game drops one step when the frame rate stays low while a day runs.
    string Quality = "high",
    bool QualityAutoLower = false,
    // 迭代 10: 画面方案 (ChamberLook): default / paper / dawn / feed. Default is the picture as it was.
    string Look = "default",
    // 迭代 13: the day's optional tasks shown under the goal at the top right while the day is played (TaskLines).
    bool TaskLine = true,
    // 12-07 UI 质感 (UiFinish): the finish over buttons and panels — sheen, corner ticks, eased hover and press,
    // soft shadows. false gives the flat boxes back.
    bool UiFinish = true,
    // 最终版 (12-07) 温室清晨, each on its own switch (dawn only): drops running slowly down the misted glass, a warm
    // glint of the chamber's light on the panes, a leaf drifting down the side now and then (DawnLeaves).
    bool DawnDrops = true,
    bool DawnGlint = true,
    bool DawnLeaves = true,
    // 追加版 (12-07) 结尾拉灯与环视 (ChamberGame.Ending.cs); false = the earlier, shorter ending.
    bool EndingPull = true,
    // 追加版 (12-07) 拟人化 (PlantFaces): from PlantFacesFromDay on the plants have faces; false = none at all.
    bool PlantFaces = true,
    int PlantFacesFromDay = 7,
    // 12-08 难度（设置里「难度」）：没照到光时黑暗值累积的系数。普通（默认）0.7，难 1 = 原来的数值。
    double DarkScaleNormal = .7,
    double DarkScaleHard = 1,
    // 12-08 三段 CG (ChamberGame.Cutscenes.cs): 第 6 天开头、首次破顶后、结局后. false = no CG, as before.
    bool Cutscenes = true,
    // 12-08 过关解锁卡 (ChamberGame.Unlocks.cs; 文字在 data/texts.json 的 unlocks). false = 没有解锁卡，图鉴「新记录」照旧.
    bool UnlockCards = true,
    // 12-09 钢笔素描（ChamberLook.SketchOn）：地面、土、穹顶画成钢笔素描（default、dawn 两套）。false = 原来的地面和穹顶。
    bool SketchFloor = false,
    // 12-10 贴图地面（ChamberLook.PhotoOn）：土换成参考图那样的画出来的土，地板换成同一画风的混凝土。false = 原来算出来的土和石头。
    bool PhotoFloor = false,
    // 12-10 第二版：贴图地面里田的格子用金属（默认木头）。
    bool PhotoFloorMetalRim = false)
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
