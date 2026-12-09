using Godot;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>Colors, fonts and widget factories for the camera-feed interface.</summary>
public static class ChamberStyle
{
    /// <summary>
    /// 迭代 10: the interface colours as one palette per 画面方案 (ChamberLook). Default is the colours as they were.
    /// Deep is the fill of the solid panels (result card, guide box, menus); Ink the letters on a gold button;
    /// HoverFill / PressFill / ChosenFill the button states.
    /// </summary>
    public sealed record Palette(Color Gold, Color GoldDim, Color Cream, Color Muted, Color Warn, Color Engrave, Color Panel,
        Color Track, Color Deep, Color Ink, Color HoverFill, Color PressFill, Color ChosenFill, Color Halo);

    public static readonly Palette DefaultPalette = new(
        new("d6b47c"), new(.84f, .7f, .48f, .45f), new("efe5cf"), new("98a0ad"), new("e0826b"), new(.84f, .72f, .5f, .7f),
        new(.025f, .035f, .055f, .74f), new(.13f, .15f, .2f, .9f), new(.03f, .04f, .06f), new("1a140c"),
        new(.06f, .07f, .1f, .85f), new(.1f, .09f, .06f, .9f), new(.13f, .11f, .07f, .92f), new(0, 0, 0));

    /// <summary>纸上记录: ink on paper — paper-coloured panels, brown-black letters, a red-brown ink for the accent.</summary>
    public static readonly Palette PaperPalette = new(
        new("9a3b1f"), new(.6f, .23f, .12f, .45f), new("2a2018"), new("6e6152"), new("b8321c"), new(.6f, .25f, .14f, .7f),
        new(.95f, .92f, .84f, .82f), new(.78f, .73f, .64f, .9f), new(.95f, .92f, .85f), new("f6efe0"),
        new(.9f, .86f, .77f, .9f), new(.84f, .78f, .68f, .9f), new(.92f, .85f, .73f, .94f), new(.97f, .94f, .87f, .55f));

    /// <summary>温室清晨: lighter slate panels, a paler gold.</summary>
    public static readonly Palette DawnPalette = new(
        new("e6c48c"), new(.9f, .77f, .55f, .5f), new("f4efe4"), new("a9b4c2"), new("e8866c"), new(.9f, .78f, .56f, .7f),
        new(.07f, .09f, .12f, .62f), new(.2f, .23f, .28f, .9f), new(.07f, .09f, .12f), new("1c160e"),
        new(.11f, .13f, .17f, .8f), new(.15f, .14f, .11f, .88f), new(.19f, .17f, .12f, .9f), new(0, 0, 0));

    /// <summary>夜视监控: phosphor green on near-black, warnings in amber.</summary>
    public static readonly Palette FeedPalette = new(
        new("8fe39a"), new(.5f, .85f, .55f, .45f), new("d9f5d6"), new("7f9a82"), new("ffb25c"), new(.55f, .85f, .58f, .7f),
        new(.01f, .03f, .015f, .78f), new(.08f, .16f, .09f, .9f), new(.01f, .03f, .015f), new("061208"),
        new(.03f, .07f, .04f, .85f), new(.05f, .1f, .05f, .9f), new(.06f, .13f, .07f, .92f), new(0, 0, 0));

    public static Palette Current { get; private set; } = DefaultPalette;

    public static Palette PaletteFor(ChamberLook.Kind kind) => kind switch
    {
        ChamberLook.Kind.Paper => PaperPalette,
        ChamberLook.Kind.Dawn => DawnPalette,
        ChamberLook.Kind.Feed => FeedPalette,
        _ => DefaultPalette,
    };

    public static Color Gold => Current.Gold;
    public static Color GoldDim => Current.GoldDim;
    public static Color Cream => Current.Cream;
    public static Color Muted => Current.Muted;
    public static Color Warn => Current.Warn;
    public static Color Engrave => Current.Engrave;
    public static Color Panel => Current.Panel;
    public static Color Track => Current.Track;
    /// <summary>迭代 10: the solid panels' fill with the given opacity (was new Color(.03f, .04f, .06f, a) in each panel).</summary>
    public static Color Deep(float alpha) => Current.Deep with { A = alpha };

    /// <summary>
    /// 迭代 10: switch the palette. Controls built before keep their overrides, so every colour override and flat
    /// style box under <paramref name="root"/> that matches a colour of the old palette (by RGB; its opacity is kept)
    /// takes the new palette's colour. Things drawn in _Draw read the palette when they draw.
    /// </summary>
    public static void UsePalette(Palette next, Node? root)
    {
        var old = Current;
        if (ReferenceEquals(old, next)) return;
        Current = next;
        if (root == null) return;
        var pairs = new (Color From, Color To)[]
        {
            (old.Gold, next.Gold), (old.GoldDim, next.GoldDim), (old.Cream, next.Cream), (old.Muted, next.Muted),
            (old.Warn, next.Warn), (old.Engrave, next.Engrave), (old.Panel, next.Panel), (old.Track, next.Track),
            (old.Deep, next.Deep), (old.Ink, next.Ink), (old.HoverFill, next.HoverFill), (old.PressFill, next.PressFill),
            (old.ChosenFill, next.ChosenFill),
            (old.Gold.Lightened(.15f), next.Gold.Lightened(.15f)), (old.Gold.Lightened(.2f), next.Gold.Lightened(.2f)),
            (old.Gold.Darkened(.1f), next.Gold.Darkened(.1f)),
        };
        Color Map(Color c)
        {
            foreach (var (from, to) in pairs)
                if (Mathf.Abs(c.R - from.R) < .004f && Mathf.Abs(c.G - from.G) < .004f && Mathf.Abs(c.B - from.B) < .004f)
                    return to with { A = c.A };
            return c;
        }
        Color Halo(Color c) => c.R == old.Halo.R && c.G == old.Halo.G && c.B == old.Halo.B ? next.Halo with { A = c.A / old.Halo.A * next.Halo.A } : c;
        Repaint(root, Map, Halo);
    }

    private static readonly string[] ColorNames =
        { "font_color", "font_hover_color", "font_pressed_color", "font_disabled_color", "font_focus_color", "font_outline_color" };
    private static readonly string[] BoxNames = { "normal", "hover", "pressed", "disabled", "panel", "focus" };

    private static void Repaint(Node node, System.Func<Color, Color> map, System.Func<Color, Color> halo)
    {
        if (node is Control control)
        {
            foreach (var name in ColorNames)
                if (control.HasThemeColorOverride(name))
                    control.AddThemeColorOverride(name, map(control.GetThemeColor(name)));
            if (control.HasThemeColorOverride("font_shadow_color"))
                control.AddThemeColorOverride("font_shadow_color", halo(control.GetThemeColor("font_shadow_color")));
            foreach (var name in BoxNames)
                if (control.HasThemeStyleboxOverride(name) && control.GetThemeStylebox(name) is StyleBoxFlat flat)
                {
                    flat.BgColor = map(flat.BgColor);
                    flat.BorderColor = map(flat.BorderColor);
                }
            if (control is ColorRect rect) rect.Color = map(rect.Color);
            control.QueueRedraw();
        }
        else if (node is CanvasItem item) item.QueueRedraw();
        foreach (var child in node.GetChildren()) Repaint(child, map, halo);
    }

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
        UiFinish.Ensure();
        var label = new Label { Name = name, Text = text, MouseFilter = Control.MouseFilterEnum.Ignore };
        label.AddThemeFontOverride("font", font ?? Serif);
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        label.AddThemeColorOverride("font_shadow_color", Current.Halo with { A = .7f * Current.Halo.A });   // Halo.A scales the usual .7
        label.AddThemeConstantOverride("shadow_offset_x", 0);
        label.AddThemeConstantOverride("shadow_offset_y", 1);
        label.AddThemeConstantOverride("shadow_outline_size", 4);
        return label;
    }

    public static Button Button(string name, string text, int size = BodySize, bool primary = false)
    {
        UiFinish.Ensure();
        var button = new Button { Name = name, Text = text, FocusMode = Control.FocusModeEnum.None };
        button.AddThemeFontOverride("font", Serif);
        button.AddThemeFontSizeOverride("font_size", size);
        SetPrimary(button, primary);
        return button;
    }

    /// <summary>迭代 8: an option of a setting — the chosen one framed and lettered in gold, the others quieter.</summary>
    public static void SetChosen(Button button, bool chosen)
    {
        var fill = chosen ? Current.ChosenFill : Panel;
        var line = chosen ? Gold : GoldDim;
        button.AddThemeColorOverride("font_color", chosen ? Gold : Cream with { A = .7f });
        button.AddThemeColorOverride("font_hover_color", chosen ? Gold : Godot.Colors.White);
        button.AddThemeStyleboxOverride("normal", Box(fill, line));
        button.AddThemeStyleboxOverride("hover", Box(chosen ? fill : Current.HoverFill, Gold.Lightened(.2f)));
        button.AddThemeStyleboxOverride("pressed", Box(Current.PressFill, Gold));
    }

    /// <summary>迭代 8: switch a button between the plain look and the gold one (the first choice of a menu).</summary>
    public static void SetPrimary(Button button, bool primary)
    {
        button.AddThemeColorOverride("font_color", primary ? Current.Ink : Cream);
        button.AddThemeColorOverride("font_hover_color", primary ? Current.Ink : Godot.Colors.White);
        button.AddThemeColorOverride("font_pressed_color", primary ? Current.Ink : Gold);
        button.AddThemeColorOverride("font_disabled_color", Muted with { A = .5f });
        // UI 质感: the plain button's frame is quiet and its corners carry the gold (UiFinish draws them).
        button.AddThemeStyleboxOverride("normal", Box(primary ? Gold : Panel, UiFinish.Enabled && !primary ? Gold with { A = .42f } : Gold));
        button.AddThemeStyleboxOverride("hover", Box(primary ? Gold.Lightened(.15f) : Current.HoverFill, UiFinish.Enabled && !primary ? Gold with { A = .42f } : Gold.Lightened(.2f)));
        button.AddThemeStyleboxOverride("pressed", Box(primary ? Gold.Darkened(.1f) : Current.PressFill, Gold));
        button.AddThemeStyleboxOverride("disabled", Box(Panel with { A = .4f }, GoldDim with { A = .25f }));
        button.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
    }

    public static StyleBoxFlat Box(Color fill, Color border, int width = 1)
    {
        UiFinish.Ensure();
        var box = new StyleBoxFlat
        {
            BgColor = fill,
            BorderColor = border,
            BorderWidthLeft = width, BorderWidthTop = width, BorderWidthRight = width, BorderWidthBottom = width,
            CornerRadiusTopLeft = 2, CornerRadiusTopRight = 2, CornerRadiusBottomLeft = 2, CornerRadiusBottomRight = 2,
            ContentMarginLeft = PadX, ContentMarginRight = PadX, ContentMarginTop = PadY, ContentMarginBottom = PadY,
        };
        return box;
    }

    /// <summary>迭代 6: the frame of a panel (info card, guide box, journal, codex card): Box with the panel padding.</summary>
    public static StyleBoxFlat PanelBox(Color fill, Color border, int width = 1)
    {
        var box = Box(fill, border, width);
        if (UiFinish.Enabled && fill.A > .3f)
        {
            // UI 质感: a soft shadow under the panels, so they sit above the picture instead of in it. Buttons go
            // without: several are restyled every frame, and on the HD 5500 their shadows cost about 2 frames a second.
            box.ShadowColor = new Color(0, 0, 0, .36f * fill.A);
            box.ShadowSize = 6;
            box.ShadowOffset = new Vector2(0, 2);
        }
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
    /// <summary>迭代 10: null = the palette's gold when it draws (follows 画面方案).</summary>
    public Color? Fill { get; set; }

    public MeterBar() => MouseFilter = MouseFilterEnum.Ignore;

    public override void _Draw()
    {
        var r = new Rect2(Vector2.Zero, Size);
        DrawRect(r, ChamberStyle.Track);
        float filled = Size.X * Mathf.Clamp(Value, 0, 1);
        var fill = Fill ?? ChamberStyle.Gold;
        DrawRect(new Rect2(Vector2.Zero, new Vector2(filled, Size.Y)), fill);
        if (UiFinish.Enabled && Size.Y >= 3)
        {
            // UI 质感: the track is sunk (dark along its top), the fill is lit along its top and bright at its head.
            DrawRect(new Rect2(filled, 0, Size.X - filled, Mathf.Max(1, Size.Y * .4f)), new Color(0, 0, 0, .35f));
            DrawRect(new Rect2(0, 0, filled, Mathf.Max(1, Size.Y * .34f)), new Color(1, 1, 1, .28f));
            DrawRect(new Rect2(0, Size.Y * .7f, filled, Size.Y * .3f), new Color(0, 0, 0, .2f));
            if (filled > 3) DrawRect(new Rect2(filled - 2, -1, 2, Size.Y + 2), fill.Lightened(.45f));
        }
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
