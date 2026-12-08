using System;
using System.Collections.Generic;
using Godot;

namespace OneBeam.Levels.Presentation.Chamber;

// 迭代 8：游戏的外壳——标题、暂停菜单、设置。全部沿用 ChamberStyle（黑底细金线，字号 32 / 21 / 18 / 15），
// 和关卡里的信息卡、结算卡是一套。玩家看得到的字照 文案定稿 的写法约定。

/// <summary>
/// The title over the live chamber (参考《INSIDE》《Limbo》: the title is the first shot of the game, no picture of its own;
/// 《Papers, Please》: a few plain words and the menu). The camera's own marks — REC, the camera number, a running
/// timecode, the corner brackets — are drawn here first, as in the days.
/// </summary>
public partial class TitleScreen : Control
{
    public event Action? ContinuePressed, StartPressed, SettingsPressed, QuitPressed;

    private readonly Label _rec, _cam, _time, _note, _status;
    private readonly Button _continue, _start, _settings, _quit;
    private readonly ColorRect _cover;
    private bool _confirmStart, _hasSave;
    private double _clock;
    private Tween? _fade;

    public string ContinueTextForTest => _continue.Visible ? _continue.Text : "";
    public string NoteForTest => _note.Text;

    public TitleScreen()
    {
        Name = "Title";
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var shade = new Shade();
        AddChild(shade);

        _rec = Mark("Rec", "● REC", 16, ChamberStyle.Cream with { A = .8f }, ChamberStyle.Mono);
        ChamberStyle.Place(_rec, 40, 18, 90, 22);
        _cam = Mark("Cam", "CAM 01", 14, ChamberStyle.Muted, ChamberStyle.Mono);
        ChamberStyle.Place(_cam, 120, 20, 90, 22);
        _time = Mark("Time", "", 14, ChamberStyle.Muted, ChamberStyle.Mono);
        _time.HorizontalAlignment = HorizontalAlignment.Right;
        _time.SetAnchorsAndOffsetsPreset(LayoutPreset.TopRight);
        _time.OffsetLeft = -260; _time.OffsetRight = -40; _time.OffsetTop = 18; _time.OffsetBottom = 40;

        var name = Mark("Name", "一束光线", 44, ChamberStyle.Cream);
        name.AddThemeFontOverride("font", new FontVariation { BaseFont = ChamberStyle.Serif, SpacingGlyph = 14 });
        ChamberStyle.Place(name, 96, 196, 400, 64);
        var under = Mark("Under", "实验舱　监控画面", ChamberStyle.SmallSize, ChamberStyle.Muted);
        ChamberStyle.Place(under, 98, 276, 400, 22);
        AddChild(new Rule { Position = new Vector2(98, 268), Size = new Vector2(150, 1) });

        var menu = new VBoxContainer { Name = "Menu" };
        menu.AddThemeConstantOverride("separation", ChamberStyle.BarGap);
        ChamberStyle.Place(menu, 96, 334, 264, 0);
        AddChild(menu);
        _continue = Item(menu, "Continue", "继续", () => ContinuePressed?.Invoke());
        _start = Item(menu, "Start", "开始", PressStart);
        _settings = Item(menu, "Settings", "设置", () => SettingsPressed?.Invoke());
        _quit = Item(menu, "Quit", "退出", () => QuitPressed?.Invoke());
        _note = Mark("Note", "", ChamberStyle.SmallSize, ChamberStyle.Muted);
        ChamberStyle.Place(_note, 98, 572, 560, 22);
        _status = Mark("Status", "", ChamberStyle.SmallSize, ChamberStyle.Muted);
        _status.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomLeft);
        _status.OffsetLeft = 40; _status.OffsetRight = 600; _status.OffsetTop = -44; _status.OffsetBottom = -22;

        _cover = new ColorRect { Name = "Cover", Color = Colors.Black, MouseFilter = MouseFilterEnum.Ignore };
        _cover.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_cover);
    }

    private Label Mark(string name, string text, int size, Color color, Font? font = null)
    {
        var label = ChamberStyle.Text(name, text, size, color, font);
        AddChild(label);
        return label;
    }

    private static Button Item(Container menu, string name, string text, Action pressed)
    {
        var button = ChamberStyle.Button(name, text, ChamberStyle.TitleSize);
        button.CustomMinimumSize = new Vector2(0, 46);
        button.Alignment = HorizontalAlignment.Left;
        button.Pressed += pressed;
        menu.AddChild(button);
        return button;
    }

    /// <summary>
    /// <paramref name="save"/>: the line of the saved day (「第 4 天　引光」), or null with no save; the first button is
    /// then 「开始」. With a save, 「从第 1 天开始」 asks a second click before it overwrites.
    /// </summary>
    public void Setup(string? save, string status)
    {
        _hasSave = save != null;
        _confirmStart = false;
        _continue.Visible = _hasSave;
        _continue.Text = $"继续　　{save}";
        ChamberStyle.SetPrimary(_continue, _hasSave);
        ChamberStyle.SetPrimary(_start, !_hasSave);
        _start.Text = _hasSave ? "从第 1 天开始" : "开始";
        _note.Text = "";
        _status.Text = status;
    }

    private void PressStart()
    {
        if (_hasSave && !_confirmStart)
        {
            _confirmStart = true;
            _start.Text = "再点一次，从第 1 天开始";
            _note.Text = "存档会改成第 1 天。看过的引导和图鉴不受影响。";
            return;
        }
        StartPressed?.Invoke();
    }

    /// <summary>Out of black, slowly (the first shot), or at once.</summary>
    public void FadeIn(float seconds)
    {
        _fade?.Kill();
        _cover.Color = Colors.Black;
        _cover.Visible = true;
        _fade = CreateTween();
        _fade.TweenProperty(_cover, "color:a", 0f, seconds).SetTrans(Tween.TransitionType.Sine);
    }

    /// <summary>Into black, then <paramref name="then"/> (the day starts behind the cover, which then lifts).</summary>
    public void FadeOut(float seconds, Action then)
    {
        _fade?.Kill();
        _fade = CreateTween();
        _fade.TweenProperty(_cover, "color:a", 1f, seconds).SetTrans(Tween.TransitionType.Sine);
        _fade.TweenCallback(Callable.From(then));
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        _clock += delta;
        _rec.Modulate = new Color(1, 1, 1, _clock % 2 < 1.2 ? 1 : .25f);
        // A tape timecode: hours, minutes, seconds, frames (25 a second).
        var now = Time.GetTimeDictFromSystem();
        int frames = (int)(_clock * 25) % 25;
        _time.Text = $"{(int)now["hour"]:00}:{(int)now["minute"]:00}:{(int)now["second"]:00}:{frames:00}";
    }

    /// <summary>Darker on the left, where the words are; the field stays clear on the right.</summary>
    private partial class Shade : Control
    {
        public Shade()
        {
            MouseFilter = MouseFilterEnum.Ignore;
            SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        }

        public override void _Draw()
        {
            var s = Size;
            // 迭代 10: under another 画面方案 the shade is that palette's panel colour (paper on 纸上记录), so the title reads.
            var dark = ReferenceEquals(ChamberStyle.Current, ChamberStyle.DefaultPalette) ? new Color(.01f, .015f, .025f, .82f) : ChamberStyle.Deep(.82f);
            var clear = dark with { A = 0 };
            DrawPolygon(new[] { Vector2.Zero, new Vector2(s.X * .62f, 0), new Vector2(s.X * .62f, s.Y), new Vector2(0, s.Y) },
                new[] { dark, clear, clear, dark });
            DrawCorners();
        }

        private void DrawCorners()
        {
        var c = ChamberStyle.Cream with { A = .75f };
        const float inset = 14, arm = 34;
        var s = Size;
        foreach (var (corner, dir) in new[]
        {
            (new Vector2(inset, inset), new Vector2(1, 1)), (new Vector2(s.X - inset, inset), new Vector2(-1, 1)),
            (new Vector2(inset, s.Y - inset), new Vector2(1, -1)), (new Vector2(s.X - inset, s.Y - inset), new Vector2(-1, -1)),
        })
        {
            DrawLine(corner, corner + new Vector2(dir.X * arm, 0), c, 2);
            DrawLine(corner, corner + new Vector2(0, dir.Y * arm), c, 2);
        }
    }
    }
}

/// <summary>A thin gold rule (the line under the day's name in the days).</summary>
public partial class Rule : Control
{
    public Rule() => MouseFilter = MouseFilterEnum.Ignore;
    public override void _Draw() => DrawLine(Vector2.Zero, new Vector2(Size.X, 0), ChamberStyle.GoldDim, ChamberStyle.Line);
}

/// <summary>
/// Esc in a day: continue, restart the day, settings, back to the title. From day 7 the clock cannot be stopped
/// (规则：第 7 天起不能暂停), so the menu opens over the running day and says so in one line.
/// </summary>
public partial class PauseMenu : Control
{
    public event Action? ResumePressed, RestartPressed, SettingsPressed, TitlePressed;

    private readonly Label _title, _state, _best, _back;
    private readonly PanelContainer _panel;

    public string StateForTest => _state.Text;

    public PauseMenu()
    {
        Name = "PauseMenu";
        Visible = false;
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var dim = new ColorRect { Color = new Color(0, 0, 0, .5f), MouseFilter = MouseFilterEnum.Ignore };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(dim);
        _panel = new PanelContainer { Name = "Panel" };
        var box = ChamberStyle.PanelBox(ChamberStyle.Deep(.94f), ChamberStyle.Gold);
        box.ContentMarginLeft = box.ContentMarginRight = 36;
        box.ContentMarginTop = box.ContentMarginBottom = 24;
        _panel.AddThemeStyleboxOverride("panel", box);
        AddChild(_panel);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", ChamberStyle.RowGap);
        _panel.AddChild(column);
        _title = ChamberStyle.Text("Title", "", ChamberStyle.TitleSize, ChamberStyle.Cream);
        _state = ChamberStyle.Text("State", "", ChamberStyle.SmallSize, ChamberStyle.Gold);
        _best = ChamberStyle.Text("Best", "", ChamberStyle.SmallSize, ChamberStyle.Muted);
        column.AddChild(_title);
        column.AddChild(_state);
        column.AddChild(_best);
        column.AddChild(new Rule { CustomMinimumSize = new Vector2(0, 9) });
        Item(column, "Resume", "继续", () => ResumePressed?.Invoke(), true);
        Item(column, "Restart", "重开这一天", () => RestartPressed?.Invoke());
        Item(column, "Settings", "设置", () => SettingsPressed?.Invoke());
        Item(column, "ToTitle", "回到标题", () => TitlePressed?.Invoke());
        _back = ChamberStyle.Text("Back", "回到标题后，「继续」从这一天开局。", ChamberStyle.SmallSize, ChamberStyle.Muted);
        column.AddChild(new Control { CustomMinimumSize = new Vector2(0, 2) });
        column.AddChild(_back);
    }

    private static void Item(Container column, string name, string text, Action pressed, bool primary = false)
    {
        var button = ChamberStyle.Button(name, text, ChamberStyle.BodySize, primary);
        button.CustomMinimumSize = new Vector2(300, ChamberStyle.BarHeight);
        button.Pressed += pressed;
        column.AddChild(button);
    }

    /// <param name="title">「实验日志 · 第 3 天」.</param>
    /// <param name="state">The line under it: paused, or (from day 7) that the clock keeps running.</param>
    /// <param name="best">「这一天最好　生机 312」, or empty.</param>
    public void Open(string title, string state, string best)
    {
        _title.Text = title;
        _state.Text = state;
        _best.Text = best;
        _best.Visible = best.Length > 0;
        Visible = true;
        // As tall as its rows, in the middle of the screen.
        _panel.Size = Vector2.Zero;
        _panel.ResetSize();
        var size = _panel.GetCombinedMinimumSize();
        _panel.Position = (GetViewportRect().Size - size) * .5f;
    }
}

/// <summary>
/// The settings: three volumes, picture quality, full screen, and the guide switches (the tutorial, first-time hints,
/// the codex card popping up). Every change applies at once and is kept (user://settings.json).
/// </summary>
public partial class SettingsPanel : Control
{
    public event Action? BackPressed;
    public event Action<GameSettings>? Changed;

    private GameSettings _settings = new();
    private readonly PanelContainer _panel;
    private readonly GridContainer _grid;
    private readonly List<Action> _refresh = new();

    public SettingsPanel()
    {
        Name = "Settings";
        Visible = false;
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var dim = new ColorRect { Color = new Color(0, 0, 0, .55f), MouseFilter = MouseFilterEnum.Ignore };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(dim);
        _panel = new PanelContainer { Name = "Panel" };
        var box = ChamberStyle.PanelBox(ChamberStyle.Deep(.95f), ChamberStyle.Gold);
        box.ContentMarginLeft = box.ContentMarginRight = 40;
        box.ContentMarginTop = box.ContentMarginBottom = 26;
        _panel.AddThemeStyleboxOverride("panel", box);
        AddChild(_panel);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 12);
        _panel.AddChild(column);
        column.AddChild(ChamberStyle.Text("Title", "设置", ChamberStyle.TitleSize, ChamberStyle.Cream));
        column.AddChild(new Rule { CustomMinimumSize = new Vector2(0, 5) });
        _grid = new GridContainer { Columns = 2 };
        _grid.AddThemeConstantOverride("h_separation", 28);
        _grid.AddThemeConstantOverride("v_separation", 6);
        column.AddChild(_grid);

        Choice("难度", new[] { ("normal", "普通"), ("hard", "难") }, () => _settings.Difficulty, v => _settings.Difficulty = v);   // 12-08
        Volume("总音量", () => _settings.Master, v => _settings.Master = v);
        Volume("音乐", () => _settings.Music, v => _settings.Music = v);
        Volume("音效", () => _settings.Effects, v => _settings.Effects = v);
        Choice("画质", new[] { ("auto", "自动"), ("high", "高"), ("medium", "中"), ("low", "低") }, () => _settings.Quality, v => _settings.Quality = v);
        // 迭代 10: 画面方案 (ChamberLook). Empty in the file means camera-levels.json's interface.look, shown as the one in use.
        // 12-07: only 默认 and 温室清晨 are offered. paper / feed stay in ChamberLook and still work when written by
        // hand in camera-levels.json (interface.look); to offer them again, add ("paper", "纸上记录"), ("feed", "夜视监控") here.
        Choice("画面方案", new[] { ("default", "默认"), ("dawn", "温室清晨") },
            () => _settings.Look is { Length: > 0 } look ? look : ChamberLook.Key(ChamberLook.Current), v => _settings.Look = v);
        Choice("画面", new[] { ("full", "全屏"), ("window", "窗口") }, () => _settings.Fullscreen ? "full" : "window", v => _settings.Fullscreen = v == "full");
        Switch("新手引导", () => _settings.Tutorial, v => _settings.Tutorial = v);
        Switch("首次提示", () => _settings.Hints, v => _settings.Hints = v);
        Switch("图鉴自动弹出", () => _settings.CodexPopup, v => _settings.CodexPopup = v);

        var note = ChamberStyle.Text("Note", "画质「自动」：帧率一直偏低时自己降一档。\n新手引导只在第 1 天出现；已经看过的不会再出。", ChamberStyle.SmallSize, ChamberStyle.Muted);
        note.AddThemeConstantOverride("line_spacing", ChamberStyle.LineSpacing);
        column.AddChild(new Control { CustomMinimumSize = new Vector2(0, 2) });
        column.AddChild(note);
        var back = ChamberStyle.Button("Back", "返回", ChamberStyle.BodySize, primary: true);
        back.CustomMinimumSize = new Vector2(140, ChamberStyle.BarHeight);
        back.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        back.Pressed += () => BackPressed?.Invoke();
        column.AddChild(new Control { CustomMinimumSize = new Vector2(0, 4) });
        column.AddChild(back);
    }

    public void Open(GameSettings settings)
    {
        _settings = settings;
        foreach (var r in _refresh) r();
        Visible = true;
        _panel.ResetSize();
        var size = _panel.GetCombinedMinimumSize();
        _panel.Position = (GetViewportRect().Size - size) * .5f;
    }

    private Label RowName(string text)
    {
        var label = ChamberStyle.Text("Name", text, ChamberStyle.BodySize, ChamberStyle.Cream);
        label.CustomMinimumSize = new Vector2(120, ChamberStyle.BarHeight);
        label.VerticalAlignment = VerticalAlignment.Center;
        _grid.AddChild(label);
        return label;
    }

    private void Volume(string name, Func<float> get, Action<float> set)
    {
        RowName(name);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 16);
        var bar = new LevelBar { CustomMinimumSize = new Vector2(280, ChamberStyle.BarHeight) };
        var value = ChamberStyle.Text("Value", "", ChamberStyle.SmallSize, ChamberStyle.Muted, ChamberStyle.Mono);
        value.CustomMinimumSize = new Vector2(40, 0);
        value.VerticalAlignment = VerticalAlignment.Center;
        value.SizeFlagsVertical = SizeFlags.Fill;
        row.AddChild(bar);
        row.AddChild(value);
        _grid.AddChild(row);
        void Show() { bar.Value = get(); value.Text = $"{Mathf.RoundToInt(get() * 100),3}"; }
        bar.Moved += v => { set(v); Show(); Changed?.Invoke(_settings); };
        _refresh.Add(Show);
    }

    private void Choice(string name, (string Id, string Text)[] options, Func<string> get, Action<string> set)
    {
        RowName(name);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        var buttons = new List<(string Id, Button Button)>();
        void Show() { foreach (var (id, b) in buttons) ChamberStyle.SetChosen(b, id == get()); }
        foreach (var (id, text) in options)
        {
            var b = ChamberStyle.Button($"Option_{id}", text, ChamberStyle.BodySize);
            b.CustomMinimumSize = new Vector2(ChamberStyle.BarMinWidth, ChamberStyle.BarHeight);
            b.Pressed += () => { set(id); Show(); Changed?.Invoke(_settings); };
            row.AddChild(b);
            buttons.Add((id, b));
        }
        _grid.AddChild(row);
        _refresh.Add(Show);
    }

    private void Switch(string name, Func<bool> get, Action<bool> set) =>
        Choice(name, new[] { ("on", "开"), ("off", "关") }, () => get() ? "on" : "off", v => set(v == "on"));
}

/// <summary>A volume line: click or drag along it; ten steps.</summary>
public partial class LevelBar : Control
{
    public event Action<float>? Moved;
    private float _value;
    public float Value { get => _value; set { _value = Mathf.Clamp(value, 0, 1); QueueRedraw(); } }

    public LevelBar() => MouseFilter = MouseFilterEnum.Stop;

    public override void _GuiInput(InputEvent input)
    {
        bool press = input is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true };
        bool drag = input is InputEventMouseMotion motion && (motion.ButtonMask & MouseButtonMask.Left) != 0;
        if (!press && !drag) return;
        float x = ((InputEventMouse)input).Position.X;
        float v = Mathf.Round(Mathf.Clamp(x / Size.X, 0, 1) * 10) / 10;
        AcceptEvent();
        if (Mathf.IsEqualApprox(v, _value)) return;
        Value = v;
        Moved?.Invoke(v);
    }

    public override void _Draw()
    {
        float y = Size.Y * .5f;
        var track = new Rect2(0, y - 3, Size.X, 6);
        DrawRect(track, ChamberStyle.Track);
        DrawRect(new Rect2(0, y - 3, Size.X * _value, 6), ChamberStyle.Gold);
        DrawRect(track, ChamberStyle.GoldDim, false, 1);
        for (int i = 1; i < 10; i++) DrawLine(new Vector2(Size.X * i / 10, y + 6), new Vector2(Size.X * i / 10, y + 9), ChamberStyle.GoldDim, 1);
        float knob = Size.X * _value;
        DrawRect(new Rect2(knob - 2, y - 10, 4, 20), ChamberStyle.Cream);
    }
}
