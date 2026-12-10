using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>
/// The tutorial's picture (文案定稿 第一节): everything dims except the highlighted things, which get a thin
/// gold line; a small box with the step's words sits beside the first of them. While it shows it takes every
/// click — except, when <see cref="PassThrough"/> is set, clicks inside a highlight, which reach what is under it.
/// The steps themselves are run by ChamberGame (ChamberGame.Guide.cs).
/// </summary>
public partial class TutorialLayer : Control
{
    private const int MaxQuads = 12;
    private const string DimShader = @"
shader_type canvas_item;
uniform vec2 quads[48];
uniform int quad_count = 0;
uniform vec2 size = vec2(1280.0, 720.0);
uniform float dim = 0.42;
uniform float feather = 14.0;
float inside(vec2 p, int q) {
    float d = 1e6;
    for (int i = 0; i < 4; i++) {
        vec2 a = quads[q * 4 + i];
        vec2 b = quads[q * 4 + ((i + 1) % 4)];
        vec2 e = b - a;
        d = min(d, (e.x * (p.y - a.y) - e.y * (p.x - a.x)) / max(length(e), 0.001));
    }
    return smoothstep(-feather, 0.0, d);
}
void fragment() {
    vec2 p = UV * size;
    float open = 0.0;
    for (int q = 0; q < quad_count; q++) open = max(open, inside(p, q));
    COLOR = vec4(0.0, 0.005, 0.02, dim * (1.0 - open));
}";

    /// <summary>12-10 引导文字框三类步骤（《关卡引导》3.2「引导文字框规则」）：阅读步按任意键继续，操作步做指令行里的事，观察步只看。</summary>
    public enum GuideKind { Read, Act, Watch }

    public event Action? Clicked;
    public event Action<int>? Chosen;
    public event Action? Skipped;

    /// <summary>Clicks inside a highlight go to what is under it (the seed button, a pit, the card's button).</summary>
    public bool PassThrough { get; set; }
    public Rect2 BubbleRect => new(_bubble.Position, _bubble.Size);

    private readonly ColorRect _dim = new() { Name = "Dim", MouseFilter = MouseFilterEnum.Ignore };
    private readonly Control _lines = new() { Name = "Lines", MouseFilter = MouseFilterEnum.Ignore };
    private readonly PanelContainer _bubble = new() { Name = "Bubble" };
    private readonly Label _counter, _text, _action, _click;
    private readonly HBoxContainer _keycaps = new() { Name = "Keycaps" };
    private readonly List<(Control cap, bool active)> _caps = new();
    private string _capsKey = "";
    private GuideKind _kind = GuideKind.Act;
    private float _clock;
    private readonly HBoxContainer _choices = new() { Name = "Choices" };
    private readonly Button _skip;
    private readonly ShaderMaterial _material = new();
    private readonly List<Vector2[]> _quads = new();
    private readonly Vector2[] _packed = new Vector2[MaxQuads * 4];
    private string _balancedFrom = "\0", _balancedTo = "", _actionTo = "";   // 折行结果按原文缓存，文字不变就不重算
    private string _choiceKey = "";
    private float _shown;

    public TutorialLayer()
    {
        Name = "Tutorial";
        Visible = false;
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _material.Shader = new Shader { Code = DimShader };
        _dim.Material = _material;
        _dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_dim);
        _lines.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _lines.Draw += DrawLines;
        AddChild(_lines);

        var box = ChamberStyle.Box(ChamberStyle.Deep(.95f), ChamberStyle.Gold);
        box.ContentMarginLeft = box.ContentMarginRight = ChamberStyle.PanelPadX;
        box.ContentMarginTop = box.ContentMarginBottom = ChamberStyle.PanelPadY;
        _bubble.AddThemeStyleboxOverride("panel", box);
        _bubble.MouseFilter = MouseFilterEnum.Pass;
        AddChild(_bubble);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 8);
        _bubble.AddChild(column);
        _counter = ChamberStyle.Text("Counter", "", ChamberStyle.SmallSize, ChamberStyle.Muted, ChamberStyle.Mono);
        column.AddChild(_counter);
        _text = ChamberStyle.Text("Text", "", ChamberStyle.BodySize, ChamberStyle.Cream);
        _text.CustomMinimumSize = new Vector2(300, 0);
        _text.AddThemeConstantOverride("line_spacing", ChamberStyle.LineSpacing);
        column.AddChild(_text);
        _action = ChamberStyle.Text("Action", "", ChamberStyle.BodySize, ChamberStyle.Gold);
        _action.CustomMinimumSize = new Vector2(300, 0);
        _action.AddThemeConstantOverride("line_spacing", ChamberStyle.LineSpacing);
        _action.Visible = false;
        column.AddChild(_action);
        _keycaps.AddThemeConstantOverride("separation", 6);
        _keycaps.Visible = false;
        column.AddChild(_keycaps);
        var foot = new HBoxContainer();
        foot.AddThemeConstantOverride("separation", 12);
        column.AddChild(foot);
        _choices.AddThemeConstantOverride("separation", 12);
        foot.AddChild(_choices);
        _click = ChamberStyle.Text("Click", "", ChamberStyle.SmallSize, ChamberStyle.Muted);
        _click.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        foot.AddChild(_click);
        foot.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
        _skip = Quiet("Skip", "", 14);
        _skip.Pressed += () => Skipped?.Invoke();
        foot.AddChild(_skip);
    }

    /// <summary>A text-only button: muted words that brighten under the mouse.</summary>
    public static Button Quiet(string name, string text, int size)
    {
        var b = ChamberStyle.Button(name, text, size);
        foreach (var state in new[] { "normal", "hover", "pressed", "disabled" })
            b.AddThemeStyleboxOverride(state, new StyleBoxEmpty());
        b.AddThemeColorOverride("font_color", ChamberStyle.Muted);
        b.AddThemeColorOverride("font_hover_color", ChamberStyle.Cream);
        b.MouseDefaultCursorShape = CursorShape.PointingHand;
        return b;
    }

    public string TextForTest => (_text.Text + _action.Text).Replace("\n", "");
    public string ClickTextForTest => _click.Visible ? _click.Text : "";
    public string ActionForTest => _action.Visible ? _action.Text.Replace("\n", "") : "";
    public bool BreathingForTest => _kind == GuideKind.Act && _quads.Count > 0;

    /// <summary>
    /// Break each paragraph into lines of about the same width, at most <paramref name="max"/> pixels, after a
    /// punctuation mark where one is near — so no line is left with one or two characters on it.
    /// </summary>
    public static string Balanced(string text, float max, int size)
    {
        float Width(string s) => ChamberStyle.Serif.GetStringSize(s, HorizontalAlignment.Left, -1, size).X;
        var lines = new List<string>();
        foreach (string paragraph in text.Split('\n'))
        {
            string rest = paragraph;
            int count = Mathf.CeilToInt(Width(rest) / max);
            for (; count > 1; count--)
            {
                float target = Width(rest) / count;
                int cut = -1, fallback = rest.Length - 1;
                for (int i = 1; i < rest.Length; i++)
                {
                    float w = Width(rest[..i]);
                    if (w > max) break;
                    if (w <= target * 1.04f) fallback = i;
                    if (w >= target * .72f && "，。：；、！？".Contains(rest[i - 1]) && (cut < 0 || Mathf.Abs(w - target) < Mathf.Abs(Width(rest[..cut]) - target))) cut = i;
                }
                if (cut < 0) cut = fallback;
                lines.Add(rest[..cut]);
                rest = rest[cut..].TrimStart();
            }
            lines.Add(rest);
        }
        return string.Join("\n", lines);
    }

    /// <summary>
    /// Show one step. <paramref name="quads"/> are the highlights on screen (four corners each, any winding);
    /// the box is placed beside the first one, or mid-screen when there is none.
    /// </summary>
    public void Present(string counter, string text, IReadOnlyList<Vector2[]> quads, bool passThrough,
        IReadOnlyList<string>? choices, string clickText, string skipText,
        GuideKind kind = GuideKind.Act, IReadOnlyList<string>? keycaps = null, IReadOnlyList<string>? activeKeys = null)
    {
        if (!Visible) _shown = 0;
        Visible = true;
        _kind = kind;
        _dim.Visible = kind != GuideKind.Watch;   // 观察步不压暗，玩家要看清场上的变化
        _lines.Visible = _bubble.Visible = true;
        PassThrough = passThrough;
        _counter.Text = counter;
        _counter.Visible = counter.Length > 0;
        if (text != _balancedFrom)
        {
            _balancedFrom = text;
            // 「▶」开头的最后一行是指令行：单独一个金色的框，写明对象和动作。
            int at = text.IndexOf('▶');
            string main = at < 0 ? text : text[..at].TrimEnd((char)10), action = at < 0 ? "" : text[at..];
            _balancedTo = Balanced(main, 372, 18);
            _actionTo = Balanced(action, 372, 18);
        }
        _text.Text = _balancedTo;
        _text.Visible = _balancedTo.Length > 0;
        _action.Text = _actionTo;
        _action.Visible = _actionTo.Length > 0;
        ShowKeycaps(keycaps, activeKeys);
        _click.Text = clickText;
        _click.Visible = clickText.Length > 0;
        _skip.Text = skipText;
        _skip.Visible = skipText.Length > 0;
        string key = choices == null ? "" : string.Join("|", choices);
        if (key != _choiceKey)
        {
            _choiceKey = key;
            foreach (var child in _choices.GetChildren()) { _choices.RemoveChild(child); child.QueueFree(); }
            for (int i = 0; choices != null && i < choices.Count; i++)
            {
                int index = i;
                var b = ChamberStyle.Button($"Choice{i}", choices[i], ChamberStyle.BodySize, primary: i == 0);
                b.CustomMinimumSize = new Vector2(112, 36);
                b.Pressed += () => Chosen?.Invoke(index);
                _choices.AddChild(b);
            }
        }
        _choices.Visible = key.Length > 0;

        _quads.Clear();
        foreach (var q in quads.Take(MaxQuads)) _quads.Add(Clockwise(q));
        for (int i = 0; i < _quads.Count; i++)
            for (int k = 0; k < 4; k++) _packed[i * 4 + k] = _quads[i][k];
        _material.SetShaderParameter("quads", _packed);
        _material.SetShaderParameter("quad_count", _quads.Count);
        _material.SetShaderParameter("size", Size);
        PlaceBubble();
        _lines.QueueRedraw();
    }

    public void Dismiss()
    {
        Visible = false;
        _quads.Clear();
    }

    /// <summary>
    /// 12-10 受控引导：一步里没有字、只能看的时候（看它长、讲光字幕之外的等待），画面什么都不压、不画，但整屏照旧拦住点击，
    /// 玩家什么也点不到。
    /// </summary>
    public void Watch()
    {
        if (!Visible) _shown = 1;
        Visible = true;
        PassThrough = false;
        _quads.Clear();
        _dim.Visible = _lines.Visible = _bubble.Visible = false;
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        _shown = Mathf.Min(1, _shown + (float)delta / .22f);
        Modulate = new Color(1, 1, 1, _shown);
        _clock += (float)delta;
        float breath = Breath;
        // 阅读步的「按任意键继续」一明一暗；要按的键帽也跟着呼吸。
        if (_click.Visible && _kind == GuideKind.Read) _click.Modulate = new Color(1, 1, 1, .45f + .55f * breath);
        else _click.Modulate = Colors.White;
        foreach (var (cap, active) in _caps) cap.Modulate = active ? new Color(1, 1, 1, .6f + .4f * breath) : new Color(1, 1, 1, .4f);
        if (_kind == GuideKind.Act && _quads.Count > 0) _lines.QueueRedraw();   // 要操作的对象呼吸式高亮
    }

    /// <summary>0..1, one full light-dark-light every 1.6 s.</summary>
    private float Breath => .5f - .5f * Mathf.Cos(_clock * Mathf.Tau / 1.6f);

    private void ShowKeycaps(IReadOnlyList<string>? keys, IReadOnlyList<string>? active)
    {
        string key = keys == null || keys.Count == 0 ? "" : string.Join(",", keys) + "|" + string.Join(",", active ?? Array.Empty<string>());
        if (key == _capsKey) return;
        _capsKey = key;
        foreach (var child in _keycaps.GetChildren()) { _keycaps.RemoveChild(child); child.QueueFree(); }
        _caps.Clear();
        _keycaps.Visible = key.Length > 0;
        if (key.Length == 0) return;
        foreach (string k in keys!)
        {
            bool on = active != null && active.Contains(k);
            var box = ChamberStyle.Box(ChamberStyle.Deep(.9f), on ? ChamberStyle.Gold : ChamberStyle.Muted);
            box.ContentMarginLeft = box.ContentMarginRight = 10;
            box.ContentMarginTop = box.ContentMarginBottom = 3;
            var cap = new PanelContainer { Name = "Key" + k, CustomMinimumSize = new Vector2(34, 30), MouseFilter = MouseFilterEnum.Ignore };
            cap.AddThemeStyleboxOverride("panel", box);
            var label = ChamberStyle.Text("Letter", k, ChamberStyle.BodySize, on ? ChamberStyle.Gold : ChamberStyle.Muted, ChamberStyle.Mono);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            cap.AddChild(label);
            _keycaps.AddChild(cap);
            _caps.Add((cap, on));
        }
    }

    public override bool _HasPoint(Vector2 point) =>
        !(PassThrough && _quads.Any(q => Geometry2D.IsPointInPolygon(point, q)));

    public override void _GuiInput(InputEvent input)
    {
        if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true })
        {
            AcceptEvent();
            Clicked?.Invoke();
        }
        else if (input is InputEventMouseButton) AcceptEvent();
    }

    private static Vector2[] Clockwise(Vector2[] q)
    {
        float area = 0;
        for (int i = 0; i < q.Length; i++) area += q[i].Cross(q[(i + 1) % q.Length]);
        return area >= 0 ? q : q.Reverse().ToArray();
    }

    private static Rect2 Bounds(Vector2[] q)
    {
        var r = new Rect2(q[0], Vector2.Zero);
        foreach (var p in q) r = r.Expand(p);
        return r;
    }

    private void PlaceBubble()
    {
        Vector2 screen = Size, size = _bubble.GetCombinedMinimumSize();
        _bubble.Size = size;
        if (_quads.Count == 0)
        {
            // 观察步没有高亮时，字幕贴在底部，不盖住场上正在变的植物。
            _bubble.Position = _kind == GuideKind.Watch
                ? new Vector2((screen.X - size.X) * .5f, screen.Y - 100 - size.Y).Round()
                : ((screen - size) * .5f - new Vector2(0, 40)).Round();
            return;
        }
        Rect2 anchor = Bounds(_quads[0]);
        var all = _quads.Select(q => Bounds(q).Grow(10)).ToList();
        const float gap = 30, left = 52, top = 138, bottom = 100;
        Vector2 mid = anchor.GetCenter();
        float cy = Mathf.Clamp(mid.Y - size.Y * .5f, top, screen.Y - bottom - size.Y);
        float cx = Mathf.Clamp(mid.X - size.X * .5f, left, screen.X - 40 - size.X);
        // 迭代 6 (重拍引导时看到 B2 的框压在高亮的光格上): besides the four sides of the first highlight, try
        // the four sides of all highlights together, so a box never has to sit on one of them.
        var whole = _quads.Select(Bounds).Aggregate((x, y) => x.Merge(y));
        float wy = Mathf.Clamp(whole.GetCenter().Y - size.Y * .5f, top, screen.Y - bottom - size.Y);
        float wx = Mathf.Clamp(whole.GetCenter().X - size.X * .5f, left, screen.X - 40 - size.X);
        var spots = new[]
        {
            new Vector2(anchor.End.X + gap, cy), new Vector2(anchor.Position.X - gap - size.X, cy),
            new Vector2(cx, anchor.End.Y + gap), new Vector2(cx, anchor.Position.Y - gap - size.Y),
            new Vector2(whole.End.X + gap, wy), new Vector2(whole.Position.X - gap - size.X, wy),
            new Vector2(wx, whole.End.Y + gap), new Vector2(wx, whole.Position.Y - gap - size.Y),
        };
        Vector2 best = spots[0];
        float bestCost = float.MaxValue;
        for (int i = 0; i < spots.Length; i++)
        {
            var r = new Rect2(spots[i], size);
            float cost = i * 10;
            if (r.Position.X < left || r.End.X > screen.X - 40 || r.Position.Y < top - 60 || r.End.Y > screen.Y - bottom) cost += 10000;
            cost += all.Where(a => a.Intersects(r)).Sum(a => a.Intersection(r).Area) * .05f;
            if (cost < bestCost) { bestCost = cost; best = spots[i]; }
        }
        best.X = Mathf.Clamp(best.X, 20, screen.X - 20 - size.X);
        best.Y = Mathf.Clamp(best.Y, 20, screen.Y - 20 - size.Y);
        _bubble.Position = best.Round();
    }

    private void DrawLines()
    {
        var gold = ChamberStyle.Gold;
        bool breathing = _kind == GuideKind.Act;
        float glow = breathing ? Breath : 0;
        foreach (var q in _quads)
        {
            var loop = q.Append(q[0]).ToArray();
            _lines.DrawPolyline(loop, new Color(0, 0, 0, .35f), 3.5f, true);
            if (breathing) _lines.DrawPolyline(loop, gold with { A = .10f + .30f * glow }, 9f, true);   // 呼吸的光晕
            _lines.DrawPolyline(loop, breathing ? gold.Lerp(ChamberStyle.Cream, .45f * glow) : gold, breathing ? 1.4f + 1.8f * glow : 1.4f, true);
        }
        if (_quads.Count == 0) return;
        // A leader from the box to what it talks about, as the info cards have.
        Rect2 a = Bounds(_quads[0]), b = BubbleRect;
        if (a.Intersects(b)) return;
        Vector2 from = new(Mathf.Clamp(a.GetCenter().X, b.Position.X, b.End.X), Mathf.Clamp(a.GetCenter().Y, b.Position.Y, b.End.Y));
        Vector2 to = new(Mathf.Clamp(from.X, a.Position.X, a.End.X), Mathf.Clamp(from.Y, a.Position.Y, a.End.Y));
        if (from.DistanceTo(to) < 6) return;
        _lines.DrawLine(from, to, gold with { A = .8f }, 1.2f, true);
        _lines.DrawCircle(to, 3, ChamberStyle.Cream);
    }
}

/// <summary>
/// One line near the bottom of the screen for the things met the first time (文案定稿 第一节末尾的表): it
/// shows for a few seconds and goes by itself, never pauses and never takes a click. Lines wait their turn.
/// </summary>
public partial class HintLine : PanelContainer
{
    private readonly Label _label;
    private readonly Queue<(string Text, double Seconds)> _waiting = new();
    private double _left;
    private float _alpha;

    /// <summary>Held back while something else has the player's eye (the tutorial, a story scene).</summary>
    public bool Held { get; set; }
    public string Current { get; private set; } = "";
    public int Shown { get; private set; }

    public HintLine()
    {
        Name = "FirstHint";
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
        var box = new StyleBoxFlat
        {
            BgColor = ChamberStyle.Deep(.88f), BorderColor = ChamberStyle.Gold, BorderWidthLeft = 3,
            ContentMarginLeft = ChamberStyle.PanelPadX, ContentMarginRight = ChamberStyle.PanelPadX, ContentMarginTop = 6, ContentMarginBottom = 6,
        };
        AddThemeStyleboxOverride("panel", box);
        _label = ChamberStyle.Text("Text", "", ChamberStyle.BodySize, ChamberStyle.Cream);
        AddChild(_label);
    }

    public void Say(string text, double seconds)
    {
        if (text.Length == 0 || text == Current || _waiting.Any(w => w.Text == text)) return;
        _waiting.Enqueue((text, seconds));
    }

    public void Clear()
    {
        _waiting.Clear();
        _left = 0;
    }

    public override void _Process(double delta)
    {
        if (_left > 0) _left -= delta;
        else if (_alpha <= 0 && _waiting.Count > 0 && !Held)
        {
            (Current, _left) = _waiting.Dequeue();
            _label.Text = Current;
            Shown++;
        }
        float target = _left > 0 ? 1 : 0;
        _alpha = Mathf.MoveToward(_alpha, target, (float)delta / (target > 0 ? .25f : .45f));
        if (_alpha <= 0 && _left <= 0) Current = "";
        Visible = _alpha > 0;
        if (!Visible) return;
        Modulate = new Color(1, 1, 1, _alpha);
        Vector2 screen = GetViewportRect().Size, size = GetCombinedMinimumSize();
        Size = size;
        // 迭代 7: in the band between the column letters (about 600 px down on every field size) and the
        // bottom buttons (from 646), not over the letters and the front row as before (screen.Y - 178).
        Position = new Vector2((screen.X - size.X) * .5f, screen.Y - 32 - ChamberStyle.BarHeight - 4 - size.Y - (1 - _alpha) * 6).Round();
    }
}
