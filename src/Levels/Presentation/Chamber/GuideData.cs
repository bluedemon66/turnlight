using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;
using OneBeam.Levels.Domain;

namespace OneBeam.Levels.Presentation.Chamber;

// The words the player reads that are not rules: the day-1 tutorial and the first-time hints
// (data/tutorial.json), each day's lines and the codex (data/texts.json). Source: 落雪/文案定稿_一束光线.md.

/// <summary>When a hint shows or a codex entry unlocks (tutorial.json 「hints」的 when).</summary>
public sealed record GuideTrigger
{
    public string Type { get; init; } = "always";
    public int Day { get; init; }
    public int FromDay { get; init; }
    public int ToDay { get; init; }
    public string? Kind { get; init; }
    public string? Species { get; init; }
    public int? Value { get; init; }
    public bool? Won { get; init; }
    public bool SeedsLeft { get; init; }
}

/// <summary>Something that happened in the game, offered to every trigger.</summary>
public readonly record struct GuideSignal(string Type, int Day, string? Kind = null, string? Species = null, int Value = 0,
    bool Won = false, bool SeedsLeft = false, int Slot = -1)
{
    public bool Fits(GuideTrigger t) =>
        t.Type == Type &&
        (t.Day == 0 || t.Day == Day) && (t.FromDay == 0 || Day >= t.FromDay) && (t.ToDay == 0 || Day <= t.ToDay) &&
        (t.Kind == null || t.Kind == Kind) && (t.Species == null || t.Species == Species) &&
        (t.Value == null || t.Value == Value) && (t.Won == null || t.Won == Won) && (!t.SeedsLeft || SeedsLeft);
}

public sealed record GuideChoice
{
    public string Text { get; init; } = "";
    public string Go { get; init; } = "next";
}

/// <summary>12-10 受控引导：一步里让某一株的某个量在 <see cref="Seconds"/>（游戏秒）内平滑推进，用的是规则层的脚本钩子。</summary>
public sealed record GuideRamp
{
    /// <summary>Cell name, e.g. "B1".</summary>
    public string Cell { get; init; } = "";
    /// <summary>stage（长到 Stage 阶段）、dark（黑暗值到 To）、turn（转形条走满）。</summary>
    public string Kind { get; init; } = "";
    public int Stage { get; init; }
    public double To { get; init; }
    public double Seconds { get; init; } = 1;
}

public sealed record GuideStep
{
    public string Id { get; init; } = "";
    public string Text { get; init; } = "";
    public string When { get; init; } = "after";
    public double Delay { get; init; }
    public int Stage { get; init; }
    public string[] Highlight { get; init; } = Array.Empty<string>();
    public bool Pause { get; init; }
    public string Advance { get; init; } = "click";
    public int Count { get; init; } = 1;
    public double Darkness { get; init; }
    public double Speed { get; init; }
    public double AutoSeconds { get; init; }
    public string? TimeoutGo { get; init; }
    public string[] Keys { get; init; } = Array.Empty<string>();
    public GuideChoice[] Choices { get; init; } = Array.Empty<GuideChoice>();
    public bool ResetSpeed { get; init; }
    public bool OpenCard { get; init; }
    // ---- 12-10 受控引导（《关卡引导》3.2）-----------------------------------------------------------------
    /// <summary>Cells this step lets the player click (and highlights with "cells"), e.g. ["B1"]; "A1" is column A, row 1.</summary>
    public string[] Cells { get; init; } = Array.Empty<string>();
    /// <summary>The cell the step follows (its plant is highlighted, its card opens), e.g. "B1".</summary>
    public string Track { get; init; } = "";
    public GuideRamp[] Ramps { get; init; } = Array.Empty<GuideRamp>();
    /// <summary>Start the day's one scripted fog (left vent, 5 s warning, 6 s long) as this step shows.</summary>
    public bool Fog { get; init; }
    /// <summary>For advance "stage": every plant is at least this stage (GrowthStage as a number).</summary>
    public int AllStage { get; init; }
    /// <summary>For advance "form": the tracked plant turned to this form (Cyan, Yellow, Green).</summary>
    public string Form { get; init; } = "";
    public bool CloseCard { get; init; }
    /// <summary>Keep the shop row open while this step shows.</summary>
    public bool KeepShop { get; init; }
    /// <summary>The step takes no number in 「引导 n / m」.</summary>
    public bool NoCount { get; init; }
    /// <summary>Hands the day back to the player: seconds the day still has left (the lamp, seeds and the rest are free again).</summary>
    public double EndIn { get; init; }
    /// <summary>The wrap-up steps wait for a moment instead of following at once: "result" (day 1's result card) or "day2" (day 2's set-up).</summary>
    public string Wrap { get; init; } = "";
    /// <summary>The foot line of a reading step when it is not the usual 「按任意键继续」 (the last step ends the tutorial).</summary>
    public string ContinueText { get; init; } = "";
}

public sealed record GuideHint
{
    public string Id { get; init; } = "";
    public string Text { get; init; } = "";
    public GuideTrigger When { get; init; } = new();
    public bool Repeat { get; init; }
    public double Seconds { get; init; }
}

public sealed record TutorialData
{
    public bool Enabled { get; init; } = true;
    public int Day { get; init; } = 1;
    public double IdleSeconds { get; init; } = 15;
    public string IdleText { get; init; } = "";
    public string IdleContinue { get; init; } = "";
    public string IdleQuit { get; init; } = "";
    public string SkipText { get; init; } = "";
    public string ClickText { get; init; } = "";
    /// <summary>12-10: the foot line of a step the player only watches (「观察中」).</summary>
    public string ObserveText { get; init; } = "观察中";
    public string RestartKey { get; init; } = "F1";
    public bool ForceAsk { get; init; }
    public string GoalLine { get; init; } = "";
    public GuideStep[] Steps { get; init; } = Array.Empty<GuideStep>();
    /// <summary>12-10: the guided day 1 lasts this long before the hand-back (it never runs out under the script); ClockHours 24 so 5 s an hour.</summary>
    public double GuidedSeconds { get; init; } = 600;
    /// <summary>12-10: seconds the day has left when the tutorial hands it back (days.json day 1 is 60 s; this is the free half).</summary>
    public double FreeSeconds { get; init; } = 30;
    public double HintSeconds { get; init; } = 5;
    public GuideHint[] Hints { get; init; } = Array.Empty<GuideHint>();
}

public sealed record DayText
{
    public int Day { get; init; }
    public string Opening { get; init; } = "";
    public string Pass { get; init; } = "";
    public string Fail { get; init; } = "";
    /// <summary>12-08: the goal line once the day's pane is broken and the day goes on (第 8、10、11 天).</summary>
    public string AfterBreak { get; init; } = "";
    public string[] Journal { get; init; } = Array.Empty<string>();
    /// <summary>迭代 15: the day's own lines for the log head (试验田扩展、破口直射光…), after the generated ones; Journal (批注 / 日记正文) comes last.</summary>
    public string[] Head { get; init; } = Array.Empty<string>();
    /// <summary>追加版: the day-7 show (ChamberGame.Day7Show.cs); only day 7 has one.</summary>
    public DayShow? Show { get; init; }
}

/// <summary>
/// 追加版 (12-07): 第 7 天开局的演出 — 看起来和前六天一样 → 操作失效 → 枯 → 醒 → 阳光花说话 → 开始。Enabled false = the
/// lamp-turning scene of the final version (灯慢慢停住了 / 信号中断 / 现在，轮到你了) instead.
/// </summary>
public sealed record DayShow
{
    public bool Enabled { get; init; } = true;
    /// <summary>The false log's day name (「复测」) and its 批注 lines, shown while the day still looks like the experiment.</summary>
    public string Title { get; init; } = "";
    public string[] Note { get; init; } = Array.Empty<string>();
    /// <summary>The opening line before the controls fail, and the cold one when they have.</summary>
    public string Opening { get; init; } = "";
    public string Unresponsive { get; init; } = "";
    /// <summary>What the sun flower says, one line at a time (a click or LineSeconds for the next).</summary>
    public string[] Lines { get; init; } = Array.Empty<string>();
    public double LineSeconds { get; init; } = 2.6;
}

public sealed record CodexCategory
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
}

/// <summary>One point of an entry: plain text, or { text, fromDay } to hold it back until that day has been reached.</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(CodexPointConverter))]
public sealed record CodexPoint(string Text, int FromDay = 0);

public sealed class CodexPointConverter : System.Text.Json.Serialization.JsonConverter<CodexPoint>
{
    public override CodexPoint Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String) return new CodexPoint(reader.GetString() ?? "");
        using var doc = JsonDocument.ParseValue(ref reader);
        var o = doc.RootElement;
        return new CodexPoint(o.TryGetProperty("text", out var text) ? text.GetString() ?? "" : "",
            o.TryGetProperty("fromDay", out var day) ? day.GetInt32() : 0);
    }

    public override void Write(Utf8JsonWriter writer, CodexPoint value, JsonSerializerOptions options) => writer.WriteStringValue(value.Text);
}

public sealed record CodexEntry
{
    public string Id { get; init; } = "";
    public string Category { get; init; } = "";
    public string? Species { get; init; }
    public string Name { get; init; } = "";
    public string Line { get; init; } = "";
    public CodexPoint[] Points { get; init; } = Array.Empty<CodexPoint>();
    public string Note { get; init; } = "";
    /// <summary>文案 0.6（星彤）：植物的「能力」，新植物第一次出现时的卡片上只显示它和短评（图鉴页显示档案和机制）。</summary>
    public CodexPoint[] Intro { get; init; } = Array.Empty<CodexPoint>();
    /// <summary>文案 0.6（星彤）：植物的「短评」。</summary>
    public string Remark { get; init; } = "";
    public bool Popup { get; init; } = true;
    public GuideTrigger When { get; init; } = new();
}

/// <summary>
/// 12-08 过关解锁卡的一张（data/texts.json 的 unlocks）：第 <see cref="AfterDay"/> 天过关、点「进入下一天」时出。
/// Image 是 res:// 的植物图；写 "mist" 画一团雾。Codex 是图鉴里对应的条目：卡出过以后，那一条的「新记录」卡不再弹。
/// </summary>
public sealed record UnlockText
{
    public string Id { get; init; } = "";
    public int AfterDay { get; init; }
    public string Eyebrow { get; init; } = "";
    public string Name { get; init; } = "";
    public string Image { get; init; } = "";
    public string Codex { get; init; } = "";
    /// <summary>落雪 12-08 第二次：一段话，情境里带出它做什么（不再分机制行和情境行）。</summary>
    public string Text { get; init; } = "";
}

public sealed record TextData
{
    public string JournalName { get; init; } = "实验日志";
    public string LaterJournalName { get; init; } = "植物日记";
    public int LaterFromDay { get; init; } = 7;
    public string CodexName { get; init; } = "图鉴";
    public string UnknownText { get; init; } = "未记录";
    public bool CodexPopup { get; init; } = true;
    public double PopupSeconds { get; init; } = 14;
    public string PopupTitle { get; init; } = "";
    public DayText[] Days { get; init; } = Array.Empty<DayText>();
    public CodexCategory[] Categories { get; init; } = Array.Empty<CodexCategory>();
    public CodexEntry[] Codex { get; init; } = Array.Empty<CodexEntry>();
    /// <summary>12-08 过关解锁卡（UnlockCard）：按「哪一天过关后出」配置，按钮上的字。</summary>
    public UnlockText[] Unlocks { get; init; } = Array.Empty<UnlockText>();
    public string UnlockButton { get; init; } = "继续";

    public DayText Day(int number) => Days.FirstOrDefault(d => d.Day == number) ?? new DayText { Day = number };
    public string JournalNameOn(int day) => day >= LaterFromDay ? LaterJournalName : JournalName;
}

public static class GuideFiles
{
    public const string TutorialPath = "res://data/tutorial.json", TextsPath = "res://data/texts.json";

    public static TutorialData Tutorial() => Read<TutorialData>(TutorialPath);
    public static TextData Texts() => Read<TextData>(TextsPath);

    private static T Read<T>(string path) where T : new() =>
        FileAccess.FileExists(path)
            ? JsonSerializer.Deserialize<T>(FileAccess.GetFileAsString(path), CampaignData.Options) ?? new T()
            : new T();
}

/// <summary>
/// What the player has already been shown (the tutorial question, each hint, each codex entry), kept in
/// user://guide.json. Scripted runs (godot -s …) keep it in memory only, so tests neither read nor write it.
/// </summary>
public sealed class GuideProgress
{
    private const string Path = "user://guide.json";
    private readonly HashSet<string> _seen = new();
    private readonly bool _persist;

    public GuideProgress(bool persist)
    {
        _persist = persist;
        if (!persist || !FileAccess.FileExists(Path)) return;
        try { _seen.UnionWith(JsonSerializer.Deserialize<string[]>(FileAccess.GetFileAsString(Path)) ?? Array.Empty<string>()); }
        catch (JsonException) { }
    }

    public bool Has(string id) => _seen.Contains(id);

    /// <summary>True the first time an id is marked.</summary>
    public bool Mark(string id)
    {
        if (!_seen.Add(id)) return false;
        Save();
        return true;
    }

    public void Forget(string id) { if (_seen.Remove(id)) Save(); }

    private void Save()
    {
        if (!_persist) return;
        using var file = FileAccess.Open(Path, FileAccess.ModeFlags.Write);
        file?.StoreString(JsonSerializer.Serialize(_seen.OrderBy(s => s).ToArray()));
    }
}
