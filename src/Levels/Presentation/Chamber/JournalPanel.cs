using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>
/// The panel behind the 「实验日志」 tab on the left edge: two pages, the day's log and the codex
/// (文案定稿 第三节：植物、环境、机制；没见过的显示「未记录」). The words come from data/texts.json.
/// </summary>
public partial class JournalPanel : PanelContainer
{
    public Label LogText { get; }
    /// <summary>Which codex entries are unlocked (asked each time the list is rebuilt).</summary>
    public Func<string, bool> Unlocked { get; set; } = _ => true;
    /// <summary>Whether the player has reached a day (points marked fromDay stay hidden until then).</summary>
    public static Func<int, bool> DayReached { get; set; } = _ => true;
    /// <summary>
    /// 文案 0.6：codex words that depend on the day — 「{sun}」 is 光源母体 on days 1–6 and 阳光花 from day 7
    /// (species.json name / laterName).
    /// </summary>
    public static Func<string, string> Words { get; set; } = s => s;
    public Func<string?, Texture2D?> IconOf { get; set; } = _ => null;
    public event Action? PageChanged;

    private readonly Button _logTab, _codexTab;
    private readonly ScrollContainer _scroll = new() { Name = "Scroll" };
    private readonly VBoxContainer _codex = new() { Name = "Codex", Visible = false };
    private readonly HBoxContainer _chips = new() { Name = "Categories" };
    private readonly VBoxContainer _entries = new() { Name = "Entries" };
    private TextData _texts = new();
    private string _category = "", _open = "", _listKey = "";
    private bool _onCodex;

    public bool OnCodex => _onCodex;
    public string OpenEntryForTest => _open;

    public JournalPanel()
    {
        Name = "Journal";
        Visible = false;
        var box = ChamberStyle.Box(ChamberStyle.Panel with { A = .9f }, ChamberStyle.Gold);
        box.ContentMarginLeft = box.ContentMarginRight = ChamberStyle.PanelPadX;
        box.ContentMarginTop = box.ContentMarginBottom = ChamberStyle.PanelPadY;
        AddThemeStyleboxOverride("panel", box);
        var column = new VBoxContainer { Name = "Column" };
        column.AddThemeConstantOverride("separation", 8);
        AddChild(column);

        var tabs = new HBoxContainer { Name = "Tabs" };
        tabs.AddThemeConstantOverride("separation", 18);
        column.AddChild(tabs);
        _logTab = Tab("LogTab", 18);
        _codexTab = Tab("CodexTab", 18);
        _logTab.Pressed += () => ShowPage(false);
        _codexTab.Pressed += () => ShowPage(true);
        tabs.AddChild(_logTab);
        tabs.AddChild(_codexTab);
        column.AddChild(new ColorRect { Color = ChamberStyle.GoldDim, CustomMinimumSize = new Vector2(0, 1), MouseFilter = MouseFilterEnum.Ignore });

        _scroll.SizeFlagsVertical = SizeFlags.ExpandFill;
        _scroll.HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled;
        var bar = _scroll.GetVScrollBar();
        bar.AddThemeStyleboxOverride("scroll", new StyleBoxFlat { BgColor = new Color(1, 1, 1, .04f), ContentMarginLeft = 2, ContentMarginRight = 2 });
        foreach (var state in new[] { "grabber", "grabber_highlight", "grabber_pressed" })
            bar.AddThemeStyleboxOverride(state, new StyleBoxFlat { BgColor = state == "grabber" ? ChamberStyle.GoldDim : ChamberStyle.Gold });
        column.AddChild(_scroll);
        var page = new VBoxContainer { Name = "Page", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _scroll.AddChild(page);

        LogText = ChamberStyle.Text("JournalText", "", ChamberStyle.SmallSize, ChamberStyle.Cream);
        LogText.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        LogText.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        LogText.AddThemeConstantOverride("line_spacing", ChamberStyle.LineSpacing);
        page.AddChild(LogText);

        _codex.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _codex.AddThemeConstantOverride("separation", 8);
        page.AddChild(_codex);
        _chips.AddThemeConstantOverride("separation", 14);
        _codex.AddChild(_chips);
        _entries.AddThemeConstantOverride("separation", 2);
        _codex.AddChild(_entries);
    }

    private static Button Tab(string name, int size)
    {
        var b = TutorialLayer.Quiet(name, "", size);
        b.AddThemeColorOverride("font_pressed_color", ChamberStyle.Cream);
        return b;
    }

    private static void Mark(Button tab, bool on)
    {
        tab.AddThemeColorOverride("font_color", on ? ChamberStyle.Cream : ChamberStyle.Muted);
        var line = new StyleBoxFlat { BgColor = Colors.Transparent, BorderColor = on ? ChamberStyle.Gold : Colors.Transparent, BorderWidthBottom = 2, ContentMarginBottom = 5, ContentMarginTop = 4 };
        foreach (var state in new[] { "normal", "hover", "pressed" }) tab.AddThemeStyleboxOverride(state, line);
    }

    public void Setup(TextData texts)
    {
        _texts = texts;
        _category = texts.Categories.FirstOrDefault()?.Id ?? "";
        _codexTab.Text = texts.CodexName;
        ShowPage(false);
    }

    public void SetJournalName(string name) => _logTab.Text = name;

    public void ShowPage(bool codex)
    {
        _onCodex = codex;
        LogText.Visible = !codex;
        _codex.Visible = codex;
        Mark(_logTab, !codex);
        Mark(_codexTab, codex);
        _scroll.ScrollVertical = 0;
        if (codex) Rebuild(force: true);
        PageChanged?.Invoke();
    }

    /// <summary>Open the codex on one entry (the 「图鉴」 link of a new-entry card).</summary>
    public void OpenEntry(string id)
    {
        var entry = _texts.Codex.FirstOrDefault(e => e.Id == id);
        if (entry == null) return;
        _category = entry.Category;
        _open = id;
        Visible = true;
        ShowPage(true);
    }

    /// <summary>Called every frame while the codex page shows: rebuilds only when what is unlocked changed.</summary>
    public void Rebuild(bool force = false)
    {
        if (!_onCodex) return;
        string key = _category + "/" + _open + "/" + Enumerable.Range(1, 12).Count(DayReached) + "/" + Words("{sun}") + "/" + string.Join(",", _texts.Codex.Where(e => Unlocked(e.Id)).Select(e => e.Id));
        if (!force && key == _listKey) return;
        _listKey = key;
        foreach (var child in _chips.GetChildren()) { _chips.RemoveChild(child); child.QueueFree(); }
        foreach (var child in _entries.GetChildren()) { _entries.RemoveChild(child); child.QueueFree(); }
        foreach (var category in _texts.Categories)
        {
            var mine = _texts.Codex.Where(e => e.Category == category.Id).ToList();
            var chip = Tab($"Cat_{category.Id}", 15);
            chip.Text = $"{category.Name} {mine.Count(e => Unlocked(e.Id))}/{mine.Count}";
            Mark(chip, category.Id == _category);
            string id = category.Id;
            chip.Pressed += () => { _category = id; _open = ""; _scroll.ScrollVertical = 0; Rebuild(force: true); };
            _chips.AddChild(chip);
        }
        foreach (var entry in _texts.Codex.Where(e => e.Category == _category))
        {
            bool known = Unlocked(entry.Id), open = known && entry.Id == _open;
            var row = TutorialLayer.Quiet($"Entry_{entry.Id}", known ? $"{(open ? "▾" : "▸")}  {Words(entry.Name)}" : $"·  {_texts.UnknownText}", 17);
            row.Alignment = HorizontalAlignment.Left;
            row.Disabled = !known;
            row.AddThemeColorOverride("font_color", open ? ChamberStyle.Gold : ChamberStyle.Cream);
            row.AddThemeColorOverride("font_disabled_color", ChamberStyle.Muted with { A = .45f });
            string id = entry.Id;
            row.Pressed += () => { _open = _open == id ? "" : id; Rebuild(force: true); };
            _entries.AddChild(row);
            if (!open) continue;
            var body = new MarginContainer { Name = $"Body_{entry.Id}" };
            body.AddThemeConstantOverride("margin_left", 22);
            body.AddThemeConstantOverride("margin_bottom", 10);
            body.AddChild(CodexBody(entry, IconOf(entry.Species), heading: false));
            _entries.AddChild(body);
        }
    }

    /// <summary>
    /// One codex entry laid out: (name,) the one-liner, the points, the note, the remark. With <paramref name="intro"/>
    /// (the card for a new plant, 文案 0.6) an entry that has 「能力」 shows only that and the remark.
    /// </summary>
    public static VBoxContainer CodexBody(CodexEntry entry, Texture2D? icon, bool heading, bool intro = false)
    {
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", 6);
        if (heading)
        {
            var head = new HBoxContainer();
            head.AddThemeConstantOverride("separation", 10);
            if (icon != null)
                head.AddChild(new TextureRect { Texture = icon, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, CustomMinimumSize = new Vector2(30, 30), MouseFilter = MouseFilterEnum.Ignore });
            head.AddChild(ChamberStyle.Text("Name", Words(entry.Name), ChamberStyle.TitleSize, ChamberStyle.Cream));
            column.AddChild(head);
        }
        bool abilities = intro && entry.Intro.Length > 0;
        if (!abilities && entry.Line.Length > 0)
            column.AddChild(Wrapped("Line", Words(entry.Line), 16, heading ? ChamberStyle.Gold : ChamberStyle.Cream with { A = .9f }));
        foreach (string point in (abilities ? entry.Intro : entry.Points).Where(p => DayReached(p.FromDay)).Select(p => Words(p.Text)))
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 8);
            var dot = ChamberStyle.Text("Dot", "·", 15, ChamberStyle.Gold);
            dot.SizeFlagsVertical = SizeFlags.ShrinkBegin;
            row.AddChild(dot);
            row.AddChild(Wrapped("Point", point, 15, ChamberStyle.Cream with { A = .86f }));
            column.AddChild(row);
        }
        if (!abilities && entry.Note.Length > 0) column.AddChild(Wrapped("Note", "备注　" + Words(entry.Note), 14, ChamberStyle.Muted));
        if (entry.Remark.Length > 0) column.AddChild(Wrapped("Remark", "短评　" + Words(entry.Remark), 14, ChamberStyle.Muted));
        return column;
    }

    /// <summary>
    /// 12-09（Xingtong 9：图鉴里的重点用别的颜色）：in data/texts.json a codex text marks what matters with [k]…[/k]
    /// (numbers with their units, each stage's 生机, the conditions, what makes the day fail); it is shown in the UI's gold.
    /// Text with marks becomes a RichTextLabel set like the Label it replaces; text without stays a Label.
    /// </summary>
    private static Control Wrapped(string name, string text, int size, Color color)
    {
        if (text.Contains("[k]"))
        {
            var rich = new RichTextLabel
            {
                Name = name, BbcodeEnabled = true, FitContent = true, ScrollActive = false, AutowrapMode = TextServer.AutowrapMode.WordSmart,
                MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(120, 0),
            };
            rich.AddThemeFontOverride("normal_font", ChamberStyle.Serif);
            rich.AddThemeFontSizeOverride("normal_font_size", size);
            rich.AddThemeColorOverride("default_color", color);
            rich.AddThemeColorOverride("font_shadow_color", ChamberStyle.Current.Halo with { A = .7f * ChamberStyle.Current.Halo.A });
            rich.AddThemeConstantOverride("shadow_offset_x", 0);
            rich.AddThemeConstantOverride("shadow_offset_y", 1);
            rich.AddThemeConstantOverride("shadow_outline_size", 4);
            rich.AddThemeConstantOverride("line_separation", ChamberStyle.LineSpacing);
            rich.Text = Keyed(text, ChamberStyle.Gold with { A = color.A });
            return rich;
        }
        var label = ChamberStyle.Text(name, text, size, color);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        label.CustomMinimumSize = new Vector2(120, 0);
        label.AddThemeConstantOverride("line_spacing", ChamberStyle.LineSpacing);
        return label;
    }

    /// <summary>12-09: 「[k]…[/k]」 as BBCode in <paramref name="key"/>'s colour; any other bracket is shown as it is.</summary>
    public static string Keyed(string text, Color key)
    {
        const string open = "\u0001", close = "\u0002";
        string s = text.Replace("[k]", open).Replace("[/k]", close).Replace("[", "[lb]");
        return s.Replace(open, $"[color=#{key.ToHtml(true)}]").Replace(close, "[/color]");
    }

    /// <summary>12-09: a codex text without its marks (for anything that shows it as plain text).</summary>
    public static string Plain(string text) => text.Replace("[k]", "").Replace("[/k]", "");
}

/// <summary>
/// A new codex entry shown once at the right edge (第一次拿到一种种子、第一次遇到一种环境). It does not pause
/// or block anything; it goes by itself after a while, or when closed. 「图鉴」 opens the codex on it.
/// </summary>
public partial class CodexCard : PanelContainer
{
    public event Action<string>? OpenRequested;
    private readonly Queue<(CodexEntry Entry, Texture2D? Icon)> _waiting = new();
    /// <summary>12-08: where the card's top sits — under the goal, 约定 and 奖励点 lines at the top right (ChamberGame).</summary>
    public float Top { get; set; } = 150;
    private readonly VBoxContainer _column = new();
    private readonly Label _title;
    private Control? _body;
    private double _left;
    private float _alpha;
    private string _id = "";

    public bool Held { get; set; }
    public double Seconds { get; set; } = 14;
    public string CurrentId => _left > 0 ? _id : "";

    public CodexCard(string title, string codexName)
    {
        Name = "CodexCard";
        Visible = false;
        var box = ChamberStyle.Box(ChamberStyle.Deep(.93f), ChamberStyle.Gold);
        box.ContentMarginLeft = box.ContentMarginRight = ChamberStyle.PanelPadX;
        box.ContentMarginTop = box.ContentMarginBottom = ChamberStyle.PanelPadY;
        AddThemeStyleboxOverride("panel", box);
        _column.AddThemeConstantOverride("separation", 8);
        AddChild(_column);
        var head = new HBoxContainer();
        _title = ChamberStyle.Text("Title", title, 12, ChamberStyle.Muted, ChamberStyle.Mono);
        _title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _title.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        head.AddChild(_title);
        var open = TutorialLayer.Quiet("Open", codexName + " ›", 14);
        open.Pressed += () => { OpenRequested?.Invoke(_id); _left = 0; };
        head.AddChild(open);
        var close = TutorialLayer.Quiet("Close", "×", 18);
        close.Pressed += () => _left = 0;
        head.AddChild(close);
        _column.AddChild(head);
    }

    public void Offer(CodexEntry entry, Texture2D? icon)
    {
        if (entry.Id == _id && _left > 0 || _waiting.Any(w => w.Entry.Id == entry.Id)) return;
        _waiting.Enqueue((entry, icon));
    }

    public void Clear()
    {
        _waiting.Clear();
        _left = 0;
    }

    public override void _Process(double delta)
    {
        bool hovered = Visible && GetGlobalRect().HasPoint(GetGlobalMousePosition());
        if (_left > 0 && !hovered) _left -= delta;
        else if (_left <= 0 && _alpha <= 0 && _waiting.Count > 0 && !Held)
        {
            var (entry, icon) = _waiting.Dequeue();
            _id = entry.Id;
            if (_body != null) { _column.RemoveChild(_body); _body.QueueFree(); }
            _body = JournalPanel.CodexBody(entry, icon, heading: true, intro: true);
            _body.CustomMinimumSize = new Vector2(300, 0);
            _column.AddChild(_body);
            _left = Seconds;
        }
        float target = _left > 0 ? 1 : 0;
        _alpha = Mathf.MoveToward(_alpha, target, (float)delta / (target > 0 ? .3f : .4f));
        Visible = _alpha > 0;
        if (!Visible) return;
        Modulate = new Color(1, 1, 1, _alpha);
        Vector2 screen = GetViewportRect().Size, size = GetCombinedMinimumSize();
        Size = size;
        Position = new Vector2(screen.X - 40 - size.X + (1 - _alpha) * 10, Top).Round();
    }
}
