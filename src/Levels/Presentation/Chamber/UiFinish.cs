using System.Collections.Generic;
using Godot;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>
/// UI 质感 (12-07): a finish over every button and panel that wears a ChamberStyle box — a hairline of light along
/// the top edge, a very faint sheen, small ticks in the corners (the viewfinder's brackets, small), and eased
/// hover / press states. Nothing moves and no text changes. It hangs itself on controls as they enter the tree, so
/// the screens need no change; the whole thing is one switch, interface.uiFinish in data/camera-levels.json
/// (environment UI_FINISH=0 / 1 overrides it, for before / after pictures). No screen reading, no blur.
/// </summary>
public static class UiFinish
{
    public static bool Enabled { get; private set; }
    private static bool _started;
    private const string Mark = "ui_finish";

    private sealed class State
    {
        public float Hot, Down;
        public Tween? HotTween, DownTween;
    }

    private static GradientTexture2D? _fall;
    /// <summary>White at the top fading to clear at the bottom; drawn tinted and flipped for every sheen and wash.</summary>
    private static GradientTexture2D Fall => _fall ??= new GradientTexture2D
    {
        Width = 4, Height = 64, Fill = GradientTexture2D.FillEnum.Linear,
        FillFrom = new Vector2(0, 0), FillTo = new Vector2(0, 1),
        Gradient = new Gradient { Offsets = new[] { 0f, 1f }, Colors = new[] { Colors.White, new Color(1, 1, 1, 0) } }
    };

    private static GradientTexture2D? _rise;
    /// <summary>The same the other way up: clear at the top, white at the foot.</summary>
    private static GradientTexture2D Rise => _rise ??= new GradientTexture2D
    {
        Width = 4, Height = 64, Fill = GradientTexture2D.FillEnum.Linear,
        FillFrom = new Vector2(0, 1), FillTo = new Vector2(0, 0),
        Gradient = new Gradient { Offsets = new[] { 0f, 1f }, Colors = new[] { Colors.White, new Color(1, 1, 1, 0) } }
    };

    private static ImageTexture? _grain;
    /// <summary>Fine specks (white, mostly clear) tiled over panels: the body of the pane has a tooth to it.</summary>
    private static ImageTexture Grain
    {
        get
        {
            if (_grain != null) return _grain;
            var image = Image.CreateEmpty(96, 96, false, Image.Format.Rgba8);
            var random = new RandomNumberGenerator { Seed = 20261207 };
            for (int y = 0; y < 96; y++)
                for (int x = 0; x < 96; x++)
                {
                    float v = random.Randf();
                    image.SetPixel(x, y, new Color(1, 1, 1, v * v * v * .5f));
                }
            return _grain = ImageTexture.CreateFromImage(image);
        }
    }

    /// <summary>Called by ChamberStyle before it builds its first widget.</summary>
    public static void Ensure()
    {
        if (_started) return;
        _started = true;
        string forced = OS.GetEnvironment("UI_FINISH");
        Enabled = forced == "" ? LevelDemoConfig.Load().Ui.UiFinish : forced != "0";
        if (!Enabled || Engine.GetMainLoop() is not SceneTree tree) return;
        tree.NodeAdded += node =>
        {
            // The style overrides are usually set right after the control is added: look one step later.
            if (node is Button or PanelContainer or Panel) Callable.From(() => Dress(node)).CallDeferred();
        };
        var waiting = new Stack<Node>();
        waiting.Push(tree.Root);
        while (waiting.Count > 0)
        {
            var node = waiting.Pop();
            Dress(node);
            foreach (var child in node.GetChildren()) waiting.Push(child);
        }
    }

    private static StyleBoxFlat? Frame(Control control, string name) =>
        control.HasThemeStyleboxOverride(name) && control.GetThemeStylebox(name) is StyleBoxFlat { BorderWidthTop: > 0, BorderWidthLeft: > 0 } box ? box : null;

    private static void Dress(Node node)
    {
        if (!GodotObject.IsInstanceValid(node) || node is not Control control || control.HasMeta(Mark)) return;
        if (control is Button button)
        {
            if (Frame(button, "normal") == null) return;
            control.SetMeta(Mark, true);
            var state = new State();
            button.MouseEntered += () => Ease(button, state, true, 1, .09f);
            button.MouseExited += () => Ease(button, state, true, 0, .16f);
            button.ButtonDown += () => Ease(button, state, false, 1, .04f);
            button.ButtonUp += () => Ease(button, state, false, 0, .14f);
            button.Draw += () => PaintButton(button, state);
        }
        else if (control is PanelContainer or Panel)
        {
            if (Frame(control, "panel") == null) return;
            control.SetMeta(Mark, true);
            control.TextureRepeat = CanvasItem.TextureRepeatEnum.Enabled;
            control.Draw += () => PaintPanel(control);
        }
        else return;
        control.QueueRedraw();
    }

    private static void Ease(Button button, State state, bool hot, float to, float seconds)
    {
        if (!GodotObject.IsInstanceValid(button) || !button.IsInsideTree()) return;
        if (button.Disabled && to > 0) return;
        var old = hot ? state.HotTween : state.DownTween;
        old?.Kill();
        float from = hot ? state.Hot : state.Down;
        var tween = button.CreateTween();
        tween.TweenMethod(Callable.From<float>(v =>
        {
            if (hot) state.Hot = v; else state.Down = v;
            button.QueueRedraw();
        }), from, to, seconds).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        if (hot) state.HotTween = tween; else state.DownTween = tween;
    }

    private static bool Near(Color a, Color b) =>
        Mathf.Abs(a.R - b.R) < .02f && Mathf.Abs(a.G - b.G) < .02f && Mathf.Abs(a.B - b.B) < .02f;

    private static void Ticks(Control on, Rect2 r, float arm, Color color, float width = 1)
    {
        foreach (var (corner, dir) in new[]
        {
            (r.Position, new Vector2(1, 1)), (new Vector2(r.End.X, r.Position.Y), new Vector2(-1, 1)),
            (new Vector2(r.Position.X, r.End.Y), new Vector2(1, -1)), (r.End, new Vector2(-1, -1)),
        })
        {
            on.DrawLine(corner, corner + new Vector2(dir.X * arm, 0), color, width);
            on.DrawLine(corner, corner + new Vector2(0, dir.Y * arm), color, width);
        }
    }

    private static void PaintPanel(Control panel)
    {
        if (Frame(panel, "panel") is not { } box) return;
        var size = panel.Size;
        if (size.X < 24 || size.Y < 24) return;
        float line = box.BorderWidthTop;
        var inside = new Rect2(line, line, size.X - line * 2, size.Y - line * 2);
        var light = ChamberStyle.Cream;
        bool small = size.Y < 44 || size.X < 90;   // chips and plates: sheen only, no inner frame or ticks
        // A faint sheen from the top, a faint weight at the foot: the panel reads as a pane, not a flat fill.
        panel.DrawTextureRect(Grain, inside, true, light with { A = .04f });
        panel.DrawTextureRect(Fall, new Rect2(inside.Position, new Vector2(inside.Size.X, Mathf.Min(inside.Size.Y * .5f, 110))), false, light with { A = .06f });
        float foot = Mathf.Min(inside.Size.Y * .4f, 70);
        panel.DrawTextureRect(Rise, new Rect2(inside.Position.X, inside.End.Y - foot, inside.Size.X, foot), false, new Color(0, 0, 0, .22f));
        // The hairline of light just under the top border.
        panel.DrawLine(new Vector2(inside.Position.X + 8, inside.Position.Y + .5f), new Vector2(inside.End.X - 8, inside.Position.Y + .5f), light with { A = .2f }, 1);
        // A second, fainter frame inside the first: an engraved plate rather than a drawn box.
        if (!small && size.Y > 60)
            panel.DrawRect(new Rect2(4.5f, 4.5f, size.X - 9, size.Y - 9), box.BorderColor with { A = .2f }, false, 1);
        // Corner ticks on the border, in the border's own colour at full strength.
        if (!small) Ticks(panel, new Rect2(Vector2.One * .5f, size - Vector2.One), Mathf.Min(14, size.Y * .2f), box.BorderColor.Lightened(.2f) with { A = 1 }, Mathf.Max(line, 1) + 1);
    }

    private static void PaintButton(Button button, State state)
    {
        string shown = button.Disabled ? "disabled" : "normal";
        if (Frame(button, shown) is not { } box) return;
        var size = button.Size;
        if (size.X < 16 || size.Y < 16) return;
        float line = box.BorderWidthTop;
        var inside = new Rect2(line, line, size.X - line * 2, size.Y - line * 2);
        var gold = ChamberStyle.Gold;
        bool solid = Near(box.BgColor, gold) && box.BgColor.A > .9f;   // the gold (first choice) button
        float live = button.Disabled ? .35f : 1;
        float hot = button.Disabled ? 0 : state.Hot, down = button.Disabled ? 0 : state.Down;

        button.DrawTextureRect(Fall, new Rect2(inside.Position, new Vector2(inside.Size.X, inside.Size.Y * .55f)), false,
            (solid ? Colors.White : ChamberStyle.Cream) with { A = (solid ? .24f : .085f) * live });
        button.DrawTextureRect(Rise, new Rect2(inside.Position.X, inside.End.Y - inside.Size.Y * .5f, inside.Size.X, inside.Size.Y * .5f), false,
            new Color(0, 0, 0, (solid ? .2f : .16f) * live));
        button.DrawLine(new Vector2(inside.Position.X + 3, inside.Position.Y + .5f), new Vector2(inside.End.X - 3, inside.Position.Y + .5f),
            (solid ? Colors.White : ChamberStyle.Cream) with { A = (solid ? .4f : .12f) * live }, 1);

        // The frame itself is quiet (ChamberStyle dims it); the corners carry the gold, and open on hover.
        // A chosen button (主光, the picked option of a setting) keeps its full gold frame and gets no ticks, so
        // chosen and hovered never look alike. Boxes too small for ticks (the card's ×, narrow chips) go without.
        // Chosen: a thick frame (sowing), the chosen fill (a setting's option), or the whole button tinted gold (the lamp in hand).
        bool tinted = Near(button.Modulate, gold) && !Near(gold, Colors.White);
        bool chosen = !solid && (box.BorderWidthTop >= 2 || Near(box.BgColor, ChamberStyle.Current.ChosenFill) && box.BorderColor.A > .9f || tinted);
        // A plain button whose screen gave it the full gold frame itself (the seed button is restyled as it changes):
        // quiet it like the others.
        if (!solid && !chosen && box.BorderColor.A > .9f && Near(box.BorderColor, gold)) box.BorderColor = gold with { A = .42f };
        if (tinted) button.DrawRect(new Rect2(.5f, .5f, size.X - 1, size.Y - 1), Colors.White, false, 1);
        bool ticked = !solid && !chosen && size.Y >= 30 && size.X >= 56;
        if (ticked)
            Ticks(button, new Rect2(Vector2.One * .5f, size - Vector2.One), 5 + 5 * hot, gold.Lightened(.1f + .2f * hot) with { A = live }, 2);
        if (hot > .01f && !solid)
        {
            // Hover: warmth rises from the foot and the corners take their ticks.
            button.DrawTextureRect(Rise, new Rect2(inside.Position.X, inside.End.Y - inside.Size.Y * .8f, inside.Size.X, inside.Size.Y * .8f), false, gold with { A = .22f * hot });
            if (!ticked && !chosen) button.DrawRect(new Rect2(.5f, .5f, size.X - 1, size.Y - 1), gold.Lightened(.2f) with { A = .7f * hot }, false, 1);
        }
        if (down > .01f)
        {
            // Press: the top goes dark, as if pushed in under the frame.
            button.DrawTextureRect(Fall, new Rect2(inside.Position, new Vector2(inside.Size.X, inside.Size.Y * .7f)), false, new Color(0, 0, 0, .45f * down));
            button.DrawRect(inside, new Color(0, 0, 0, .12f * down));
        }
    }
}
