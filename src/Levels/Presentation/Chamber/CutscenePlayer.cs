using System;
using Godot;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>
/// 12-08 CG: one full-screen video over the game and the HUD (art/cg/*.ogv, Ogg Theora). Black behind it; the picture
/// keeps 16:9 and fills the screen as far as it can, the rest stays black. While it plays every click and key is
/// taken here (nothing reaches the game). Skip (12-09，Xingtong 8：音量键、随手一按就跳过了): any click or key only shows
/// 「长按 E 跳过」 at the bottom right (about 2 s, then it fades); holding E for <see cref="HoldSeconds"/> skips, a ring
/// beside the words filling while it is held and emptying when E is let go. Esc, Space, the mouse and the volume keys
/// never skip. Skipping, the end of the video and a file that is missing or will not
/// load all go through <see cref="Finish"/>, which runs the done action once.
/// Its sound goes to the Music bus, so the settings' 总音量 and 音乐 apply (like SoundDirector's music).
/// </summary>
public partial class CutscenePlayer : CanvasLayer
{
    public const string Cg1 = "res://art/cg/cg1.ogv", Cg3 = "res://art/cg/cg3.ogv", Cg4 = "res://art/cg/cg4.ogv";
    public const string SkipLine = "长按 E 跳过";
    private const double HintSeconds = 2, HintFade = .3;
    /// <summary>12-09: how long E has to be held to skip.</summary>
    public const double HoldSeconds = 1;
    /// <summary>A video that never reports its end is let go this long after its length (or after MaxSeconds).</summary>
    private const double Grace = 3, MaxSeconds = 180;

    private readonly Control _root;
    private readonly VideoStreamPlayer _video;
    private readonly Label _hint;
    private readonly HoldRing _ring;
    private Action? _done;
    private double _hintLeft, _elapsed, _limit, _held;
    private bool _eDown;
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
        // 12-09: the ring left of the words that fills while E is held.
        _ring = new HoldRing { Name = "SkipRing", MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        _ring.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomRight);
        float words = ChamberStyle.Serif.GetStringSize(SkipLine, HorizontalAlignment.Left, -1, ChamberStyle.SmallSize).X;
        _ring.OffsetRight = -36 - words - 10;
        _ring.OffsetLeft = _ring.OffsetRight - 22;
        _ring.OffsetTop = -51;
        _ring.OffsetBottom = -29;
        _root.AddChild(_ring);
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
        _held = 0;
        _eDown = false;
        _hint.Visible = _ring.Visible = false;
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
        _hint.Visible = _ring.Visible = false;
        _hintLeft = 0;
        _held = 0;
        _eDown = false;
        Current = "";
    }

    public override void _Process(double delta)
    {
        if (!Playing) return;
        _elapsed += delta;
        if (_elapsed > _limit) { Finish(); return; }
        // 12-09: E held — the words stay up and the ring fills; a full ring skips. Let go, and it empties at once.
        // (A release lost to the window losing focus must not leave it filling: ask the keyboard as well.)
        if (_eDown && !Input.IsPhysicalKeyPressed(Key.E) && !Input.IsKeyPressed(Key.E)) _eDown = false;
        if (_eDown)
        {
            _held += delta;
            _hintLeft = HintSeconds;
            if (_held >= HoldSeconds) { Finish(); return; }
        }
        else _held = 0;
        if (_hintLeft > 0)
        {
            _hintLeft -= delta;
            float alpha = (float)Math.Clamp(_hintLeft / HintFade, 0, 1);
            _hint.Modulate = _ring.Modulate = new Color(1, 1, 1, alpha);
            if (_hintLeft <= 0) _hint.Visible = _ring.Visible = false;
        }
        _ring.Progress = (float)(_held / HoldSeconds);
    }

    private static bool IsE(InputEventKey key) => (key.PhysicalKeycode == Key.None ? key.Keycode : key.PhysicalKeycode) == Key.E;

    /// <summary>While playing, every input stops here (this layer is the last child of the game, so it hears first).</summary>
    public override void _Input(InputEvent input)
    {
        if (!Playing) return;
        GetViewport().SetInputAsHandled();
        if (input is InputEventKey { Pressed: false } up && IsE(up)) { _eDown = false; return; }
        bool press = input is InputEventMouseButton { Pressed: true } or InputEventKey { Pressed: true, Echo: false }
            or InputEventJoypadButton { Pressed: true } or InputEventScreenTouch { Pressed: true };
        if (!press) return;
        if (input is InputEventMouseButton { ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown or MouseButton.WheelLeft or MouseButton.WheelRight }) return;
        if (input is InputEventKey key && IsE(key)) _eDown = true;
        _hintLeft = HintSeconds;
        _hint.Modulate = _ring.Modulate = Colors.White;
        _hint.Visible = _ring.Visible = true;
    }

    /// <summary>Tests only: skip at once, as a player holding E.</summary>
    public void SkipForTest() => Finish();
    /// <summary>Tests only: how far the hold to skip has come, 0..1.</summary>
    public float HoldProgressForTest() => (float)(_held / HoldSeconds);
}

/// <summary>12-09: a small ring beside 「长按 E 跳过」 that fills clockwise from the top while E is held.</summary>
public partial class HoldRing : Control
{
    private float _progress;
    public float Progress
    {
        get => _progress;
        set { value = Mathf.Clamp(value, 0, 1); if (Mathf.IsEqualApprox(value, _progress)) return; _progress = value; QueueRedraw(); }
    }

    public override void _Draw()
    {
        var center = Size * .5f;
        float radius = Mathf.Min(Size.X, Size.Y) * .5f - 2;
        DrawArc(center, radius, 0, Mathf.Tau, 40, new Color(.85f, .85f, .82f, .3f), 2, true);
        if (_progress > 0)
            DrawArc(center, radius, -Mathf.Pi / 2, -Mathf.Pi / 2 + Mathf.Tau * _progress, 40, ChamberStyle.Gold, 2.6f, true);
    }
}
