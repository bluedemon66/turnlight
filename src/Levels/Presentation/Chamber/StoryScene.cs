using System;
using System.Collections.Generic;
using Godot;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>
/// A simple scripted scene over the camera feed (关卡设计: 转折「现在，轮到你了」, the last pane, 拉灯).
/// Steps run one after another, each for a few seconds: a caption, a dim, static noise, a black or
/// white screen. A click skips to the next step. When the steps are done, <see cref="Done"/> runs.
/// </summary>
public partial class StoryScene : Control
{
    public sealed record Step(double Seconds, string Caption, Color Cover, bool Noise = false, Action? Enter = null, bool Big = false, Action<float>? Animate = null, Color? FromCover = null,
        bool Centered = false, string Note = "", double NoteAfter = 0, bool Spaced = false, string Speaker = "", bool NoSkip = false);
    // 追加版 (第 7 天演出): Speaker is a small gold name over the bottom caption (阳光花); a NoSkip step ignores clicks and
    // keys (the withering: nothing the player does answers), only Cancel ends it.
    // 迭代 8: Centered puts an ordinary caption in the middle of the screen (the quiet lines after the ending);
    // Note is a small grey line near the bottom, shown NoteAfter seconds into the step.

    private readonly ColorRect _cover;
    private readonly StaticNoise _noise;
    private readonly Label _caption, _title, _middle, _note, _speaker;
    private readonly List<Step> _steps = new();
    private int _index = -1;
    private double _time;
    private Action? _done;

    private static readonly FontVariation Spaced = new() { BaseFont = ChamberStyle.Serif, SpacingGlyph = 14 };

    public bool Running => _index >= 0;
    public string Caption => _index >= 0 ? (_steps[_index].Big ? _title.Text : _steps[_index].Centered ? _middle.Text : _caption.Text) : "";
    public int StepIndex => _index;
    /// <summary>最终版: the bottom caption has text on screen (the field hides its letters and numbers meanwhile).</summary>
    public bool CaptionShowing => _index >= 0 && _caption.Text != "";
    /// <summary>追加版: the scene waits (the Esc menu is open over the day-7 show).</summary>
    public bool Held { get; set; }
    public string Speaker => _index >= 0 ? _speaker.Text : "";

    public StoryScene()
    {
        Name = "Story";
        Visible = false;
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _cover = new ColorRect { MouseFilter = MouseFilterEnum.Ignore };
        _cover.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_cover);
        _noise = new StaticNoise { MouseFilter = MouseFilterEnum.Ignore, Visible = false };
        _noise.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_noise);
        _title = ChamberStyle.Text("StoryTitle", "", 44, ChamberStyle.Cream);
        _title.HorizontalAlignment = HorizontalAlignment.Center;
        _title.VerticalAlignment = VerticalAlignment.Center;
        _title.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_title);
        // 最终版: one size larger and with a dark line round it, so the ending's three sentences read all the way from
        // the dark field to the white-out (cream alone sank into both). On the black of the other stories the line is unseen.
        _caption = ChamberStyle.Text("StoryCaption", "", 28, ChamberStyle.Cream);
        _caption.AddThemeColorOverride("font_outline_color", new Color(.03f, .04f, .07f, .85f));
        _caption.AddThemeConstantOverride("outline_size", 5);
        _caption.HorizontalAlignment = HorizontalAlignment.Center;
        _caption.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomWide);
        _caption.OffsetTop = -150;
        _caption.OffsetBottom = -100;
        AddChild(_caption);
        _speaker = ChamberStyle.Text("StorySpeaker", "", ChamberStyle.BodySize, ChamberStyle.Gold);
        _speaker.AddThemeColorOverride("font_outline_color", new Color(.03f, .04f, .07f, .85f));
        _speaker.AddThemeConstantOverride("outline_size", 4);
        _speaker.HorizontalAlignment = HorizontalAlignment.Center;
        _speaker.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomWide);
        _speaker.OffsetTop = -178;
        _speaker.OffsetBottom = -152;
        AddChild(_speaker);
        _middle = ChamberStyle.Text("StoryMiddle", "", 24, ChamberStyle.Cream);
        _middle.HorizontalAlignment = HorizontalAlignment.Center;
        _middle.VerticalAlignment = VerticalAlignment.Center;
        _middle.AddThemeConstantOverride("line_spacing", 14);
        _middle.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_middle);
        _note = ChamberStyle.Text("StoryNote", "", ChamberStyle.SmallSize, ChamberStyle.Muted);
        _note.HorizontalAlignment = HorizontalAlignment.Center;
        _note.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomWide);
        _note.OffsetTop = -96;
        _note.OffsetBottom = -70;
        AddChild(_note);
    }

    public void Play(IEnumerable<Step> steps, Action done)
    {
        _steps.Clear();
        _steps.AddRange(steps);
        _done = done;
        _index = -1;
        DoubleClickTo = -1;
        Visible = true;
        Next();
    }

    public void Cancel()
    {
        _index = -1;
        _done = null;
        _steps.Clear();
        Visible = false;
    }

    public void Skip() { if (Running && !_steps[_index].NoSkip) Next(); }

    /// <summary>12-08: go on from the current step even if it is NoSkip (the CG4 step, when its CG is over).</summary>
    public void Advance() { if (Running) Next(); }

    /// <summary>追加版 (the ending): a double click before this step jumps straight to it (-1 = no such step).</summary>
    public int DoubleClickTo { get; set; } = -1;

    /// <summary>Jump to a later step without playing the ones between (their Enter does not run).</summary>
    public void JumpTo(int index)
    {
        if (!Running || index <= _index || index >= _steps.Count) return;
        _index = index - 1;
        Next();
    }

    private void Next()
    {
        if (Running) _steps[_index].Animate?.Invoke(1);
        _index++;
        _time = 0;
        if (_index >= _steps.Count)
        {
            _index = -1;
            Visible = false;
            var done = _done;
            _done = null;
            done?.Invoke();
            return;
        }
        var step = _steps[_index];
        _cover.Color = step.FromCover ?? step.Cover;
        _noise.Visible = step.Noise;
        _title.Text = step.Big ? step.Caption : "";
        _caption.Text = step.Big || step.Centered ? "" : step.Caption;
        _middle.Text = step.Centered && !step.Big ? step.Caption : "";
        _speaker.Text = step.Big || step.Centered || step.Caption == "" ? "" : step.Speaker;
        _title.AddThemeFontOverride("font", step.Spaced ? Spaced : ChamberStyle.Serif);   // 迭代 8: the name as on the title
        _note.Text = step.Note;
        _note.Visible = step.NoteAfter <= 0;
        step.Enter?.Invoke();
        step.Animate?.Invoke(0);
    }

    public override void _Process(double delta)
    {
        if (_index < 0 || Held) return;
        _time += delta;
        var step = _steps[_index];
        if (!_note.Visible && _time >= step.NoteAfter) _note.Visible = true;
        if (_time >= step.Seconds) Next();
        else
        {
            float t = (float)(_time / step.Seconds);
            step.Animate?.Invoke(t);
            if (step.FromCover is { } from) _cover.Color = from.Lerp(step.Cover, t);
        }
    }

    public override void _GuiInput(InputEvent input)
    {
        if (_index >= 0 && input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            if (!Held)
            {
                if (input is InputEventMouseButton { DoubleClick: true } && DoubleClickTo > _index) JumpTo(DoubleClickTo);
                else Skip();
            }
            AcceptEvent();
        }
    }

    /// <summary>A lost signal: grey snow and a few rolling bars.</summary>
    private partial class StaticNoise : Control
    {
        private readonly Random _random = new();

        public override void _Process(double delta) => QueueRedraw();

        public override void _Draw()
        {
            var size = Size;
            const float cell = 6;
            for (float y = 0; y < size.Y; y += cell)
                for (float x = 0; x < size.X; x += cell)
                {
                    float v = (float)_random.NextDouble();
                    DrawRect(new Rect2(x, y, cell, cell), new Color(v, v, v, .55f));
                }
            float band = (float)(Time.GetTicksMsec() / 4 % (ulong)Math.Max(1, (int)size.Y));
            DrawRect(new Rect2(0, band, size.X, 18), new Color(1, 1, 1, .18f));
        }
    }
}
