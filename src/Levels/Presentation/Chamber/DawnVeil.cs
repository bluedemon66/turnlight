using System.Collections.Generic;
using Godot;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>
/// 12-07 温室清晨做深: under dawn the top bar's small words sit on bright glass and wash out. Two things, dawn only:
/// a faint cool-dark band fading down from the top of the screen (over the 3D and the field, under every HUD control:
/// the first child of Hud/Root), and a dark outline on the top bar's labels (day, clock, CAM / REC, the day's opening
/// line, 生机, goal, tasks, 奖励点). Any other look hides the band and takes the outlines off again, so default is untouched.
/// No screen reading. ChamberView.ApplyLook calls <see cref="Apply"/>; the HUD may not exist yet at that moment (the
/// look is set before the HUD is built) and task lines are rebuilt each day, so it also watches nodes entering the tree.
/// </summary>
public static class DawnVeil
{
    private const string VeilName = "DawnVeil", Mark = "dawn_ink";
    /// <summary>Base-resolution (1280×720) height; the canvas_items stretch scales it with the window.
    /// Taller than the two lines of the left because the right column (goal, tasks, 奖励点) runs down to ~160.</summary>
    private const float Height = 160;
    private static readonly Color Tint = new(.05f, .08f, .14f);
    private static readonly Color Ink = new(.03f, .05f, .09f, .85f);
    private const int InkSize = 3;
    private static readonly HashSet<string> TopBar = new() { "Cam", "Rec", "Day", "Level", "Clock", "Score", "Goal", "Tasks", "Points", "Opening" };
    private static bool _hooked;

    private static bool On => ChamberLook.Current == ChamberLook.Kind.Dawn;

    private static GradientTexture2D? _fade;
    private static GradientTexture2D Fade => _fade ??= new GradientTexture2D
    {
        Width = 4, Height = 128, Fill = GradientTexture2D.FillEnum.Linear,
        FillFrom = new Vector2(0, 0), FillTo = new Vector2(0, 1),
        Gradient = new Gradient
        {
            Offsets = new[] { 0f, .62f, 1f },
            Colors = new[] { Tint with { A = .45f }, Tint with { A = .2f }, Tint with { A = 0 } },
        },
    };

    public static void Apply(Node view)
    {
        Hook();
        if (view.GetParent()?.GetNodeOrNull<Control>("Hud/Root") is { } root) Dress(root);
    }

    private static void Hook()
    {
        if (_hooked || Engine.GetMainLoop() is not SceneTree tree) return;
        _hooked = true;
        tree.NodeAdded += node =>
        {
            if (node is Control root && IsHudRoot(root))
                Callable.From(() => { if (GodotObject.IsInstanceValid(root)) Dress(root); }).CallDeferred();
            else if (node is Label label && On)
                Callable.From(() => { if (GodotObject.IsInstanceValid(label) && InTopBar(label)) Inked(label, true); }).CallDeferred();
        };
    }

    /// <summary>The HUD root's child the node sits under, if that child is part of the top bar.</summary>
    private static bool InTopBar(Node node)
    {
        for (var n = node; n.GetParent() is { } parent; n = parent)
            if (IsHudRoot(parent))
                return TopBar.Contains(n.Name);
        return false;
    }

    private static bool IsHudRoot(Node node) =>
        node is Control && node.Name == "Root" && node.GetParent() is CanvasLayer layer && layer.Name == "Hud";

    private static void Dress(Control root)
    {
        bool on = On;
        var veil = root.GetNodeOrNull<TextureRect>(VeilName);
        if (veil == null && on)
        {
            veil = new TextureRect
            {
                Name = VeilName, Texture = Fade, StretchMode = TextureRect.StretchModeEnum.Scale,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            veil.SetAnchorsPreset(Control.LayoutPreset.TopWide);
            veil.OffsetLeft = veil.OffsetRight = veil.OffsetTop = 0;
            veil.OffsetBottom = Height;
            root.AddChild(veil);
            root.MoveChild(veil, 0);   // under every HUD control
        }
        if (veil != null) veil.Visible = on;
        // 最终版: the leaf that drifts down the side now and then, just above the band and under every HUD control.
        var leaves = root.GetNodeOrNull<DawnLeaves>("DawnLeaves");
        if (leaves == null && ChamberLook.Leaves)
        {
            leaves = new DawnLeaves();
            root.AddChild(leaves);
            root.MoveChild(leaves, 1);
        }
        if (leaves != null) leaves.Visible = ChamberLook.Leaves;
        foreach (var child in root.GetChildren())
            if (TopBar.Contains(child.Name)) Walk(child, on);
    }

    private static void Walk(Node node, bool on)
    {
        if (node is Label label) Inked(label, on);
        foreach (var child in node.GetChildren()) Walk(child, on);
    }

    private static void Inked(Label label, bool on)
    {
        if (on)
        {
            label.AddThemeColorOverride("font_outline_color", Ink);
            // Small words (tasks, 生机, 奖励点) get a thinner line: three pixels round a 12-pixel glyph clogs it and hides
            // the stroke through a lost task.
            label.AddThemeConstantOverride("outline_size", label.GetThemeFontSize("font_size") <= 15 ? 2 : InkSize);
            label.SetMeta(Mark, true);
        }
        else if (label.HasMeta(Mark))
        {
            label.RemoveThemeColorOverride("font_outline_color");
            label.RemoveThemeConstantOverride("outline_size");
            label.RemoveMeta(Mark);
        }
    }
}
