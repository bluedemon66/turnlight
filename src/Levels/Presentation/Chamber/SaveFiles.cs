using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;
using OneBeam.Levels.Domain;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>
/// 迭代 8: the progress kept between sessions (user://save.json). The field is the one the furthest day opened
/// with (<see cref="DayStartSave"/>, written as each day starts), so 「继续」 opens that day as it was. What the player
/// has been shown (tutorial, first-time hints, codex entries) stays in user://guide.json (<see cref="GuideProgress"/>).
/// </summary>
public sealed class GameSave
{
    public int Version { get; set; } = 1;
    /// <summary>The day the save opens (the last day started).</summary>
    public int Day { get; set; }
    /// <summary>The furthest day ever started.</summary>
    public int Reached { get; set; }
    /// <summary>Best vitality of each won day, by day number.</summary>
    public Dictionary<string, int> Best { get; set; } = new();
    /// <summary>The ending has been seen.</summary>
    public bool Finished { get; set; }
    public DayStartSave? DayStart { get; set; }
    public string SavedAt { get; set; } = "";
}

/// <summary>迭代 8: the settings screen (user://settings.json). Volumes are 0–1.</summary>
public sealed class GameSettings
{
    public float Master { get; set; } = 1;
    public float Music { get; set; } = .8f;
    public float Effects { get; set; } = .9f;
    /// <summary>auto (camera-levels.json's quality and its auto-lower), high, medium, low.</summary>
    public string Quality { get; set; } = "auto";
    public bool Fullscreen { get; set; }
    /// <summary>迭代 10: 画面方案 (default / paper / dawn / feed); empty follows camera-levels.json's interface.look.</summary>
    public string Look { get; set; } = "";
    public bool Tutorial { get; set; } = true;
    public bool Hints { get; set; } = true;
    public bool CodexPopup { get; set; } = true;
    /// <summary>12-08 难度：normal（默认；旧文件没有这一项时也是它）或 hard。</summary>
    public string Difficulty { get; set; } = "normal";

    public GameSettings Checked()
    {
        Master = Math.Clamp(float.IsFinite(Master) ? Master : 1, 0, 1);
        Music = Math.Clamp(float.IsFinite(Music) ? Music : .8f, 0, 1);
        Effects = Math.Clamp(float.IsFinite(Effects) ? Effects : .9f, 0, 1);
        if (Quality is not ("auto" or "high" or "medium" or "low")) Quality = "auto";
        if (Look is "paper" or "feed") Look = "default";   // 最终版: put away from the settings on 12-07; back to 默认
        if (Look is not ("" or "default" or "dawn")) Look = "";
        if (Difficulty is not ("normal" or "hard")) Difficulty = "normal";
        return this;
    }
}

/// <summary>
/// 迭代 8: reading and writing the two files. A file that is missing, cut short or not what is expected reads as
/// nothing (never an error the player sees); writes go to a side file first and replace the old one only when complete.
/// Scripted runs (tests) pass persist = false and keep everything in memory.
/// </summary>
public static class SaveFiles
{
    public const string SavePath = "user://save.json", SettingsPath = "user://settings.json";

    /// <summary>The file, or (cut off between removing the old file and renaming the new one) its side file.</summary>
    public static T? Read<T>(string path) where T : class => ReadOne<T>(path) ?? ReadOne<T>(path + ".new");

    private static T? ReadOne<T>(string path) where T : class
    {
        try
        {
            if (!FileAccess.FileExists(path)) return null;
            string text = FileAccess.GetFileAsString(path);
            if (string.IsNullOrWhiteSpace(text)) return null;
            return JsonSerializer.Deserialize<T>(text, CampaignData.Options);
        }
        catch (Exception e)
        {
            GD.Print($"读不了 {path}，当作没有：{e.GetType().Name}");
            return null;
        }
    }

    public static bool Write<T>(string path, T value)
    {
        try
        {
            string text = JsonSerializer.Serialize(value, CampaignData.Options);
            string side = path + ".new";
            using (var file = FileAccess.Open(side, FileAccess.ModeFlags.Write))
            {
                if (file == null) return false;
                file.StoreString(text);
                file.Flush();
            }
            if (FileAccess.GetFileAsString(side) != text) return false;
            string from = ProjectSettings.GlobalizePath(side), to = ProjectSettings.GlobalizePath(path);
            if (FileAccess.FileExists(path)) DirAccess.RemoveAbsolute(to);
            return DirAccess.RenameAbsolute(from, to) == Error.Ok;
        }
        catch (Exception e)
        {
            GD.Print($"写不了 {path}：{e.GetType().Name}");
            return false;
        }
    }
}
