using Godot;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>Colors, fonts and widget factories for the camera-feed interface.</summary>
public static class ChamberStyle
{
    public static readonly Color Gold = new("d6b47c");
    public static readonly Color GoldDim = new(.84f, .7f, .48f, .45f);
    public static readonly Color Cream = new("efe5cf");
    public static readonly Color Muted = new("98a0ad");
    public static readonly Color Warn = new("e0826b");
    public static readonly Color Engrave = new(.84f, .72f, .5f, .7f);
    public static readonly Color Panel = new(.025f, .035f, .055f, .74f);
    public static readonly Color Track = new(.13f, .15f, .2f, .9f);

    // 迭代 6: one type scale and one set of spacings for every panel (info card, result card, codex, guide box,
    // bottom bar, field plates). Display is only for the day's name and the result's title; Title for a panel's
    // first line; Body for what it says; Small for notes, keys and counters. Before this the panels used
    // 12 / 14 / 15 / 16 / 17 / 18 / 20 / 21 / 24 / 34 each on their own.
    public const int DisplaySize = 32, TitleSize = 21, BodySize = 18, SmallSize = 15;
    /// <summary>Button padding (sides, top and bottom); PadSmall for plates on the field.</summary>
    public const int PadX = 14, PadY = 6, PadSmall = 10;
    /// <summary>Panel padding (info card, guide box, journal, codex card, hint box); the result card is wider.</summary>
    public const int PanelPadX = 18, PanelPadY = 12, ResultPadX = 48, ResultPadY = 24;
    /// <summary>Space between the rows of a panel, and between the lines of one wrapped text.</summary>
    public const int RowGap = 8, LineSpacing = 5;
    /// <summary>Frame and rule width.</summary>
    public const float Line = 1;
    /// <summary>The bottom bar: button height, least width, and the gap between buttons.</summary>
    public const int BarHeight = 42, BarMinWidth = 84, BarGap = 12;

    public static readonly Font Serif = new SystemFont
    {
        FontNames = new[] { "Noto Serif SC", "Source Han Serif SC", "Songti SC", "SimSun", "serif" },
        Antialiasing = TextServer.FontAntialiasing.Gray,
    };

    public static readonly Font Mono = new SystemFont
    {
        FontNames = new[] { "Consolas", "Cascadia Mono", "Courier New", "monospace" },
    };

    public static Label Text(string name, string text, int size, Color color, Font? font = null)
    {
        var label = new Label { Name = name, Text = text, MouseFilter = Control.MouseFilterEnum.Ignore };
        label.AddThemeFontOverride("font", font ?? Serif);
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        label.AddThemeColorOverride("font_shadow_color", new Color(0, 0, 0, .7f));
        label.AddThemeConstantOverride("shadow_offset_x", 0);
        label.AddThemeConstantOverride("shadow_offset_y", 1);
        label.AddThemeConstantOverride("shadow_outline_size", 4);
        return label;
    }

    public static Button Button(string name, string text, int size = BodySize, bool primary = false)
    {
        var button = new Button { Name = name, Text = text, FocusMode = Control.FocusModeEnum.None };
        button.AddThemeFontOverride("font", Serif);
        button.AddThemeFontSizeOverride("font_size", size);
        SetPrimary(button, primary);
        return button;
    }

    /// <summary>迭代 8: an option of a setting — the chosen one framed and lettered in gold, the others quieter.</summary>
    public static void SetChosen(Button button, bool chosen)
    {
        var fill = chosen ? new Color(.13f, .11f, .07f, .92f) : Panel;
        var line = chosen ? Gold : GoldDim;
        button.AddThemeColorOverride("font_color", chosen ? Gold : Cream with { A = .7f });
        button.AddThemeColorOverride("font_hover_color", chosen ? Gold : Colors.White);
        button.AddThemeStyleboxOverride("normal", Box(fill, line));
        button.AddThemeStyleboxOverride("hover", Box(chosen ? fill : new Color(.06f, .07f, .1f, .85f), Gold.Lightened(.2f)));
        button.AddThemeStyleboxOverride("pressed", Box(new Color(.1f, .09f, .06f, .9f), Gold));
    }

    /// <summary>迭代 8: switch a button between the plain look and the gold one (the first choice of a menu).</summary>
    public static void SetPrimary(Button button, bool primary)
    {
        button.AddThemeColorOverride("font_color", primary ? new Color("1a140c") : Cream);
        button.AddThemeColorOverride("font_hover_color", primary ? new Color("1a140c") : Colors.White);
        button.AddThemeColorOverride("font_pressed_color", primary ? new Color("1a140c") : Gold);
        button.AddThemeColorOverride("font_disabled_color", Muted with { A = .5f });
        button.AddThemeStyleboxOverride("normal", Box(primary ? Gold : Panel, Gold));
        button.AddThemeStyleboxOverride("hover", Box(primary ? Gold.Lightened(.15f) : new Color(.06f, .07f, .1f, .85f), Gold.Lightened(.2f)));
        button.AddThemeStyleboxOverride("pressed", Box(primary ? Gold.Darkened(.1f) : new Color(.1f, .09f, .06f, .9f), Gold));
        button.AddThemeStyleboxOverride("disabled", Box(Panel with { A = .4f }, GoldDim with { A = .25f }));
        button.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
    }

    public static StyleBoxFlat Box(Color fill, Color border, int width = 1) => new()
    {
        BgColor = fill,
        BorderColor = border,
        BorderWidthLeft = width, BorderWidthTop = width, BorderWidthRight = width, BorderWidthBottom = width,
        CornerRadiusTopLeft = 2, CornerRadiusTopRight = 2, CornerRadiusBottomLeft = 2, CornerRadiusBottomRight = 2,
        ContentMarginLeft = PadX, ContentMarginRight = PadX, ContentMarginTop = PadY, ContentMarginBottom = PadY,
    };

    /// <summary>迭代 6: the frame of a panel (info card, guide box, journal, codex card): Box with the panel padding.</summary>
    public static StyleBoxFlat PanelBox(Color fill, Color border, int width = 1)
    {
        var box = Box(fill, border, width);
        box.ContentMarginLeft = box.ContentMarginRight = PanelPadX;
        box.ContentMarginTop = box.ContentMarginBottom = PanelPadY;
        return box;
    }

    public static void Place(Control control, float x, float y, float width, float height)
    {
        control.Position = new Vector2(x, y);
        control.Size = new Vector2(width, height);
    }
}

/// <summary>A thin progress line with an optional target tick.</summary>
public partial class MeterBar : Control
{
    public float Value { get; set; }
    public float Mark { get; set; } = -1;
    public Color Fill { get; set; } = ChamberStyle.Gold;

    public MeterBar() => MouseFilter = MouseFilterEnum.Ignore;

    public override void _Draw()
    {
        var r = new Rect2(Vector2.Zero, Size);
        DrawRect(r, ChamberStyle.Track);
        DrawRect(new Rect2(Vector2.Zero, new Vector2(Size.X * Mathf.Clamp(Value, 0, 1), Size.Y)), Fill);
        DrawRect(r, ChamberStyle.GoldDim, false, 1);
        if (Mark >= 0)
        {
            float x = Size.X * Mathf.Clamp(Mark, 0, 1);
            DrawLine(new Vector2(x, -5), new Vector2(x, Size.Y + 5), ChamberStyle.Cream, 1.5f);
        }
    }
}

/// <summary>
/// Camera viewfinder drawn over the whole screen: corner brackets, rules beside the hint,
/// and the leader lines from the info cards to their plants.
/// </summary>
public partial class CameraFrame : Control
{
    /// <summary>Leader lines from each open info card to its plant (card edge, plant).</summary>
    public System.Collections.Generic.List<(Vector2 From, Vector2 To)> Leaders { get; } = new();
    public float HintHalfWidth { get; set; } = 160;

    public CameraFrame()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
    }

    public override void _Draw()
    {
        var c = ChamberStyle.Cream with { A = .75f };
        const float inset = 14, arm = 34;
        var s = Size;
        foreach (var (corner, dir) in new[]
        {
            (new Vector2(inset, inset), new Vector2(1, 1)),
            (new Vector2(s.X - inset, inset), new Vector2(-1, 1)),
            (new Vector2(inset, s.Y - inset), new Vector2(1, -1)),
            (new Vector2(s.X - inset, s.Y - inset), new Vector2(-1, -1)),
        })
        {
            DrawLine(corner, corner + new Vector2(dir.X * arm, 0), c, 2);
            DrawLine(corner, corner + new Vector2(0, dir.Y * arm), c, 2);
        }
        // Rule under the level name and divider before the timer.
        DrawLine(new Vector2(40, 96), new Vector2(176, 96), ChamberStyle.GoldDim, 1);
        DrawLine(new Vector2(194, 50), new Vector2(194, 100), ChamberStyle.GoldDim, 1);
        float mid = s.X * .5f, y = s.Y - 19;
        DrawLine(new Vector2(mid - HintHalfWidth - 110, y), new Vector2(mid - HintHalfWidth - 14, y), ChamberStyle.GoldDim, 1);
        DrawLine(new Vector2(mid + HintHalfWidth + 14, y), new Vector2(mid + HintHalfWidth + 110, y), ChamberStyle.GoldDim, 1);
        foreach (var (from, to) in Leaders)
        {
            DrawLine(from, to, ChamberStyle.Gold with { A = .8f }, 1.2f, true);
            DrawCircle(to, 3, ChamberStyle.Cream);
        }
    }
}
