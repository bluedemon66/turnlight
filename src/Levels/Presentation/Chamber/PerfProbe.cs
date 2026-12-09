using System.Collections.Generic;
using System.Diagnostics;
using Godot;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>
/// 迭代 4：量每帧时间花在哪（tests/perf_iterate04.gd）。环境变量 ONEBEAM_PERF=1 时才计时，平时只是一次布尔判断。
/// 用法：<c>long t = PerfProbe.Start(); …; PerfProbe.Stop("名字", t);</c>，<see cref="Report"/> 打印并清零。
/// </summary>
public static class PerfProbe
{
    public static readonly bool On = OS.GetEnvironment("ONEBEAM_PERF") == "1";
    private static readonly Dictionary<string, (double Ms, int Calls)> _sections = new();
    private static int _frames;

    public static long Start() => On ? Stopwatch.GetTimestamp() : 0;

    public static void Stop(string name, long start)
    {
        if (!On) return;
        double ms = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
        _sections.TryGetValue(name, out var s);
        _sections[name] = (s.Ms + ms, s.Calls + 1);
    }

    /// <summary>Counts things (shown in the ×column, per frame).</summary>
    public static void Count(string name, int n)
    {
        if (!On) return;
        _sections.TryGetValue(name, out var s);
        _sections[name] = (s.Ms, s.Calls + n);
    }

    public static void Frame() { if (On) _frames++; }

    /// <summary>Per-frame averages since the last report, largest first; then clears.</summary>
    public static string Report()
    {
        if (!On || _frames == 0) return "";
        var list = new List<(string, double, int)>();
        foreach (var (k, v) in _sections) list.Add((k, v.Ms / _frames, v.Calls / _frames));
        list.Sort((a, b) => b.Item2.CompareTo(a.Item2));
        var sb = new System.Text.StringBuilder();
        foreach (var (k, ms, calls) in list) sb.Append($"    {k,-24} {ms,7:0.00} ms/帧  ×{calls}\n");
        _sections.Clear();
        _frames = 0;
        return sb.ToString();
    }

    public static void Reset() { _sections.Clear(); _frames = 0; }
}
