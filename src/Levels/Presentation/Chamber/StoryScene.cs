using System;
using System.Collections.Generic;
using Godot;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>
/// A simple scripted scene over the camera feed (关卡设计: 转折「现在，轮到你了」, the last pane, 拉灯).
/// Steps run one after another, each for a few seconds: a caption, a dim, static noise, a black or
/// white screen. A click skips to the next step. When the steps are done, <see cref="Done"/> runs.
/// TODO: the camera moves of these scenes (looking up from day 7, pulling up to the lab) are not made;
/// the scenes only change text, light and sound for now.
/// </summary>
public partial class StoryScene : Control
{
    public sealed record Step(double Seconds, string Caption, Color Cover, bool Noise = false, Action? Enter = null, bool Big = false);

    private readonly ColorRect _cover;
    private readonly StaticNoise _noise;
    private readonly Label _caption, _title;
    private readonly List<Step> _steps = new();
    private int _index = -1;
    private double _time;
    private Action? _done;

    public bool Running => _index >= 0;
    public string Caption => _index >= 0 ? (_steps[_index].Big ? _title.Text : _caption.Text) : "";
    public int StepIndex => _index;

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
        _caption = ChamberStyle.Text("StoryCaption", "", 24, ChamberStyle.Cream);
        _caption.HorizontalAlignment = HorizontalAlignment.Center;
        _caption.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomWide);
        _caption.OffsetTop = -150;
        _caption.OffsetBottom = -100;
        AddChild(_caption);
    }

    public void Play(IEnumerable<Step> steps, Action done)
    {
        _steps.Clear();
        _steps.AddRange(steps);
        _done = done;
        _index = -1;
        Visible = true;
        Next();
    }

    public void Skip() => Next();

    private void Next()
    {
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
        _cover.Color = step.Cover;
        _noise.Visible = step.Noise;
        _title.Text = step.Big ? step.Caption : "";
        _caption.Text = step.Big ? "" : step.Caption;
        step.Enter?.Invoke();
    }

    public override void _Process(double delta)
    {
        if (_index < 0) return;
        _time += delta;
        if (_time >= _steps[_index].Seconds) Next();
    }

    public override void _GuiInput(InputEvent input)
    {
        if (_index >= 0 && input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            Skip();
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
