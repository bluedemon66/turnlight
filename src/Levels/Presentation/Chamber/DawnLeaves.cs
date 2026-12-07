using System.Collections.Generic;
using Godot;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>
/// 最终版 (12-07) 温室清晨: now and then one leaf drifts down the side of the picture. Very few and slow: one every
/// 16–28 seconds, at most two at once, only in the outer fifth on either side (never over the field), fading out
/// before the bottom bar. Small and dull (olive, ochre) and without any glow, so it cannot be taken for the seed
/// or bud shows. Real seconds, so the game's speed buttons do not hurry it. Sits in Hud/Root just above DawnVeil's
/// band, under every HUD control. Switch: interface.dawnLeaves (ChamberLook.Leaves).
/// </summary>
public partial class DawnLeaves : Control
{
    private sealed class Leaf
    {
        public float X, Y, Speed, Sway, Phase, Period, Size, Spin;
        public Color Color;
    }

    private static readonly Color[] Tones = { new(.36f, .44f, .26f), new(.46f, .5f, .28f), new(.58f, .47f, .25f) };
    private readonly List<Leaf> _leaves = new();
    private readonly RandomNumberGenerator _random = new();
    private double _next = 8, _clock;

    public DawnLeaves()
    {
        Name = "DawnLeaves";
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.FullRect);
        _random.Randomize();
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        double real = Engine.TimeScale > .001 ? delta / Engine.TimeScale : delta;
        if (real > .1) real = .1;
        _clock += real;
        _next -= real;
        if (_next <= 0 && _leaves.Count < 2)
        {
            bool left = _random.Randf() < .5f;
            _leaves.Add(new Leaf
            {
                X = Size.X * (left ? _random.RandfRange(.035f, .17f) : _random.RandfRange(.83f, .965f)),
                Y = -16, Speed = _random.RandfRange(26, 38), Sway = _random.RandfRange(16, 30),
                Phase = _random.RandfRange(0, Mathf.Tau), Period = _random.RandfRange(3.2f, 4.6f),
                Size = _random.RandfRange(.8f, 1.25f), Spin = _random.RandfRange(-.4f, .4f),
                Color = Tones[_random.RandiRange(0, Tones.Length - 1)],
            });
            _next = _random.RandfRange(16, 28);
        }
        if (_leaves.Count == 0) return;
        foreach (var leaf in _leaves) leaf.Y += leaf.Speed * (float)real;
        _leaves.RemoveAll(leaf => leaf.Y > Size.Y * .8f);
        QueueRedraw();
    }

    public override void _Draw()
    {
        foreach (var leaf in _leaves)
        {
            float swing = Mathf.Sin(leaf.Phase + (float)_clock * Mathf.Tau / leaf.Period);
            // It falls a little faster through the middle of each swing, like a leaf does.
            var at = new Vector2(leaf.X + leaf.Sway * swing, leaf.Y - 4 * Mathf.Abs(swing));
            float alpha = .78f * Mathf.Clamp(leaf.Y / 30, 0, 1) * Mathf.Clamp((Size.Y * .8f - leaf.Y) / (Size.Y * .2f), 0, 1);
            if (alpha <= 0) continue;
            float turn = leaf.Spin + .9f * Mathf.Cos(leaf.Phase + (float)_clock * Mathf.Tau / leaf.Period);
            DrawSetTransform(at, turn, Vector2.One * leaf.Size);
            var shape = new Vector2[] { new(-9, 0), new(-5, -3), new(0, -4), new(5, -2.6f), new(9, 0), new(5, 2.6f), new(0, 3.6f), new(-5, 2.6f) };
            DrawColoredPolygon(shape, leaf.Color with { A = alpha });
            DrawLine(new Vector2(-11, .4f), new Vector2(8, 0), leaf.Color.Darkened(.35f) with { A = alpha }, 1);
        }
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
    }
}
