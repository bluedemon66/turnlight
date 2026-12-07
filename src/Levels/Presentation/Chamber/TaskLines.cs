using System.Collections.Generic;
using Godot;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>
/// 迭代 13（参考《陷阵之志》每关的附加目标常驻在画面一角）: the day's optional tasks under the goal at the top right,
/// one small line each, in the journal's own words. A task that can no longer be met turns grey and is struck through;
/// the moment it is lost the line warms to the warning colour and the stroke draws across it, then both settle to grey.
/// Nothing is ticked before the result. Hidden (and taking no room) on a day without tasks.
/// </summary>
public partial class TaskLines : Control
{
    public const int RowHeight = 20;
    private const float StrikeSeconds = .45f, WarmSeconds = .55f, SettleSeconds = 1.4f;

    private readonly List<Label> _rows = new();
    private readonly List<bool> _lost = new();
    private readonly List<float> _since = new();   // seconds since the line was lost (large: settled)
    private string _key = "";
    /// <summary>最终版: a line was lost just now, during play (the sound cue; not on a restart or a new day).</summary>
    public event System.Action? LineLost;

    public TaskLines()
    {
        Name = "Tasks";
        MouseFilter = MouseFilterEnum.Ignore;
    }

    /// <summary>
    /// Show the day's tasks (<paramref name="key"/> names the day; a new key rebuilds the lines without any animation).
    /// <paramref name="live"/>: the day is being played, so a line lost now plays its cue. Returns the height used.
    /// </summary>
    public float Show(string key, IReadOnlyList<(string Text, bool Lost)> tasks, bool live)
    {
        if (key != _key || tasks.Count != _rows.Count)
        {
            _key = key;
            foreach (var row in _rows) { RemoveChild(row); row.QueueFree(); }
            _rows.Clear(); _lost.Clear(); _since.Clear();
            for (int i = 0; i < tasks.Count; i++)
            {
                var label = ChamberStyle.Text($"Task{i}", tasks[i].Text, ChamberStyle.SmallSize, ChamberStyle.Cream);
                label.HorizontalAlignment = HorizontalAlignment.Right;
                label.Position = new Vector2(0, i * RowHeight);
                label.Size = new Vector2(Size.X, RowHeight);
                AddChild(label);
                _rows.Add(label);
                _lost.Add(tasks[i].Lost);
                _since.Add(SettleSeconds);
            }
        }
        for (int i = 0; i < tasks.Count; i++)
        {
            _rows[i].Text = tasks[i].Text;
            if (tasks[i].Lost == _lost[i]) continue;
            _lost[i] = tasks[i].Lost;
            _since[i] = tasks[i].Lost && live ? 0 : SettleSeconds;   // 重开这一天: back to a plain line, no cue
            if (tasks[i].Lost && live) LineLost?.Invoke();
        }
        Visible = _rows.Count > 0;
        Paint();
        return _rows.Count * RowHeight;
    }

    public override void _Process(double delta)
    {
        bool moving = false;
        for (int i = 0; i < _since.Count; i++)
            if (_lost[i] && _since[i] < SettleSeconds) { _since[i] += (float)delta; moving = true; }
        if (moving) Paint();
    }

    /// <summary>The cue's warmth (0–1) of a lost line: up fast, held while the stroke draws, then eased away.</summary>
    private float Warmth(int i)
    {
        float t = _since[i];
        if (t >= SettleSeconds) return 0;
        if (t < .12f) return t / .12f;
        if (t < WarmSeconds) return 1;
        float k = (t - WarmSeconds) / (SettleSeconds - WarmSeconds);
        return 1 - k * k * (3 - 2 * k);
    }

    private Color ColorOf(int i)
    {
        if (!_lost[i]) return ChamberStyle.Cream with { A = .85f };   // the goal line under the bar is Cream .85 too
        var grey = ChamberStyle.Muted with { A = .85f };
        return grey.Lerp(ChamberStyle.Warn, Warmth(i));
    }

    private void Paint()
    {
        for (int i = 0; i < _rows.Count; i++)
            _rows[i].AddThemeColorOverride("font_color", ColorOf(i));
        QueueRedraw();
    }

    public override void _Draw()
    {
        for (int i = 0; i < _rows.Count; i++)
        {
            if (!_lost[i]) continue;
            float share = Mathf.Clamp(_since[i] / StrikeSeconds, 0, 1);
            share = 1 - (1 - share) * (1 - share);
            // From the first letter as the label set it to the last one (a measured string came out a few pixels wider).
            var label = _rows[i];
            if (label.Text.Length == 0) continue;
            float left = label.Position.X + label.GetCharacterBounds(0).Position.X - 2;
            float right = label.Position.X + label.GetCharacterBounds(label.Text.Length - 1).End.X + 2;
            float width = right - left, y = i * RowHeight + RowHeight * .5f + 1;
            var from = new Vector2(left, y);
            DrawLine(from, from + new Vector2(width * share, 0), ColorOf(i) with { A = .9f }, 1.5f, true);
        }
    }
}
