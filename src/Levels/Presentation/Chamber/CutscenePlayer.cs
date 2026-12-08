using System;
using Godot;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>
/// 12-08 CG: one full-screen video over the game and the HUD (art/cg/*.ogv, Ogg Theora). Black behind it; the picture
/// keeps 16:9 and fills the screen as far as it can, the rest stays black. While it plays every click and key is
/// taken here (nothing reaches the game). Skip: the first click or key shows 「再按一次跳过」 at the bottom right for
/// about 2 s; another one within that time skips. Skipping, the end of the video and a file that is missing or will not
/// load all go through <see cref="Finish"/>, which runs the done action once.
/// Its sound goes to the Music bus, so the settings' 总音量 and 音乐 apply (like SoundDirector's music).
/// </summary>
public partial class CutscenePlayer : CanvasLayer
{
    public const string Cg1 = "res://art/cg/cg1.ogv", Cg3 = "res://art/cg/cg3.ogv", Cg4 = "res://art/cg/cg4.ogv";
    public const string SkipLine = "再按一次跳过";
    private const double HintSeconds = 2, HintFade = .3;
    /// <summary>A video that never reports its end is let go this long after its length (or after MaxSeconds).</summary>
    private const double Grace = 3, MaxSeconds = 180;

    private readonly Control _root;
    private readonly VideoStreamPlayer _video;
    private readonly Label _hint;
    private Action? _done;
    private double _hintLeft, _elapsed, _limit;
    private int _run;   // which Play a deferred finish belongs to

    public bool Playing => _done != null;
    public string Current { get; private set; } = "";

    public CutscenePlayer()
    {
        Name = "Cutscene";
        Layer = 10;   // over the field (1), the HUD and story scenes (2) and the shell (3)
        ProcessMode = ProcessModeEnum.Always;
        _root = new Control { Name = "Root", MouseFilter = Control.MouseFilterEnum.Stop, Visible = false };
        _root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);
        var black = new ColorRect { Color = Colors.Black, MouseFilter = Control.MouseFilterEnum.Ignore };
        black.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(black);
        var frame = new AspectRatioContainer
        {
            Ratio = 16f / 9f,
            StretchMode = AspectRatioContainer.StretchModeEnum.Fit,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        frame.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(frame);
        _video = new VideoStreamPlayer { Name = "Video", Expand = true, Bus = ChamberAudio.Music, MouseFilter = Control.MouseFilterEnum.Ignore };
        frame.AddChild(_video);
        _video.Finished += Finish;
        _hint = ChamberStyle.Text("SkipHint", SkipLine, ChamberStyle.SmallSize, new Color(.85f, .85f, .82f));
        _hint.HorizontalAlignment = HorizontalAlignment.Right;
        _hint.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomRight);
        _hint.OffsetLeft = -360;
        _hint.OffsetRight = -36;
        _hint.OffsetTop = -52;
        _hint.OffsetBottom = -28;
        _hint.MouseFilter = Control.MouseFilterEnum.Ignore;
        _hint.Visible = false;
        _root.AddChild(_hint);
    }

    /// <summary>Play the video at <paramref name="path"/>; <paramref name="done"/> runs once when it ends or is skipped.
    /// A missing or broken file counts as played (done runs on the next idle frame, never inside this call).</summary>
    public void Play(string path, Action done)
    {
        if (Playing) Finish();   // never two at once: the earlier one counts as finished
        _done = done;
        int run = ++_run;
        Current = path;
        _elapsed = 0;
        _hintLeft = 0;
        _hint.Visible = false;
        _root.Visible = true;
        VideoStream? stream = null;
        try
        {
            if (ResourceLoader.Exists(path)) stream = ResourceLoader.Load<VideoStream>(path);
        }
        catch (Exception e)
        {
            GD.PushWarning($"CG {path}: {e.Message}");
        }
        if (stream == null)
        {
            GD.PushWarning($"CG {path} 没有找到或读不出来，当作已播完。");
            FinishLater(run);
            return;
        }
        _video.Stream = stream;
        _video.Play();
        double length = _video.GetStreamLength();
        _limit = length > 0 ? length + Grace : MaxSeconds;
        if (!_video.IsPlaying()) FinishLater(run);
    }

    private void FinishLater(int run) => Callable.From(() => { if (run == _run) Finish(); }).CallDeferred();

    /// <summary>Stop without running the done action (the day was left some other way).</summary>
    public void Abort()
    {
        if (!Playing) return;
        _done = null;
        Close();
    }

    private void Finish()
    {
        if (!Playing) return;
        var done = _done;
        _done = null;
        Close();
        done?.Invoke();
    }

    private void Close()
    {
        _video.Stop();
        _video.Stream = null;
        _root.Visible = false;
        _hint.Visible = false;
        _hintLeft = 0;
        Current = "";
    }

    public override void _Process(double delta)
    {
        if (!Playing) return;
        _elapsed += delta;
        if (_elapsed > _limit) { Finish(); return; }
        if (_hintLeft > 0)
        {
            _hintLeft -= delta;
            _hint.Modulate = new Color(1, 1, 1, (float)Math.Clamp(_hintLeft / HintFade, 0, 1));
            if (_hintLeft <= 0) _hint.Visible = false;
        }
    }

    /// <summary>While playing, every input stops here (this layer is the last child of the game, so it hears first).</summary>
    public override void _Input(InputEvent input)
    {
        if (!Playing) return;
        GetViewport().SetInputAsHandled();
        bool press = input is InputEventMouseButton { Pressed: true } or InputEventKey { Pressed: true, Echo: false }
            or InputEventJoypadButton { Pressed: true } or InputEventScreenTouch { Pressed: true };
        if (!press) return;
        if (input is InputEventMouseButton { ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown or MouseButton.WheelLeft or MouseButton.WheelRight }) return;
        if (_hintLeft > 0) { Finish(); return; }
        _hintLeft = HintSeconds;
        _hint.Modulate = Colors.White;
        _hint.Visible = true;
    }

    /// <summary>Tests only: press twice, as a player skipping.</summary>
    public void SkipForTest() => Finish();
}
