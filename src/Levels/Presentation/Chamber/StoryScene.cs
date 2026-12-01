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
    public enum PrintEffect { None, Wash, Bleach }

    public sealed record Step(double Seconds, string Caption, Color Cover, bool Noise = false, Action? Enter = null, bool Big = false, Action<float>? Animate = null, Color? FromCover = null,
        PrintEffect Effect = PrintEffect.None, Color? Ink = null);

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

    public void Cancel()
    {
        _index = -1;
        _done = null;
        _steps.Clear();
        Visible = false;
    }

    public void Skip() { if (Running) Next(); }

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
        if (step.Effect != PrintEffect.None && CyanoLook.On)
        {
            var material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/cyano_story.gdshader") };
            material.SetShaderParameter("grain", CyanoLook.Grain);
            material.SetShaderParameter("bleach", step.Effect == PrintEffect.Bleach);
            _cover.Color = Colors.White;
            _cover.Material = material;
        }
        else if (_cover.Material != null) _cover.Material = null;
        if (CyanoLook.On)
        {
            var label = step.Big ? _title : _caption;
            label.AddThemeColorOverride("font_color", step.Ink ?? CyanoLook.Pale);
            label.AddThemeColorOverride("font_shadow_color", step.Ink.HasValue
                ? Colors.Transparent : CyanoLook.Deep with { A = .6f });
        }
        _noise.Visible = step.Noise;
        _title.Text = step.Big ? step.Caption : "";
        _caption.Text = step.Big ? "" : step.Caption;
        step.Enter?.Invoke();
        step.Animate?.Invoke(0);
    }

    public override void _Process(double delta)
    {
        if (_index < 0) return;
        _time += delta;
        var step = _steps[_index];
        if (_time >= step.Seconds) Next();
        else
        {
            float t = (float)(_time / step.Seconds);
            step.Animate?.Invoke(t);
            if (_cover.Material is ShaderMaterial effect) effect.SetShaderParameter("progress", t);
            else if (step.FromCover is { } from) _cover.Color = from.Lerp(step.Cover, t);
        }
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
