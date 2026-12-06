using System;
using Godot;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>
/// The two short shows of a won day (植物美术生产/README, 12-06): a pansy gives the mutant sun flower
/// seed (3.0 s: the field dims, three coloured lights circle the flower, the seed rises, hovers and
/// flies to the seed bar), and a bud opens into a lantern seed (1.2 s). Drawn on the field overlay
/// in screen pixels; frees itself when done.
/// </summary>
public partial class SeedShow : Node2D
{
    public enum Kind { Mutant, Bud }

    private static readonly Color[] Forms = { new(.45f, .85f, 1f), new(1f, .85f, .3f), new(.5f, 1f, .5f) };
    private static GradientTexture2D? _soft;
    private static GradientTexture2D Soft => _soft ??= new GradientTexture2D
    {
        Width = 128, Height = 128, Fill = GradientTexture2D.FillEnum.Radial,
        FillFrom = new Vector2(.5f, .5f), FillTo = new Vector2(1f, .5f),
        Gradient = new Gradient { Offsets = new[] { 0f, .45f, 1f }, Colors = new[] { Colors.White, new Color(1, 1, 1, .45f), new Color(1, 1, 1, 0) } }
    };

    private readonly Kind _kind;
    private readonly Vector2 _at, _target;
    private readonly float _size;
    private readonly Texture2D _seed;
    private readonly Texture2D? _bud;
    private readonly Node2D _glow = new() { Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add } };
    private GradientTexture2D? _dim;
    private float _dimSize;
    private double _time;

    public float Length => _kind == Kind.Mutant ? 3f : 1.2f;

    /// <param name="at">Mutant: the heart of the flower. Bud: the middle of the bud.</param>
    /// <param name="size">Mutant: the height of the plant. Bud: the height of the bud. Both in pixels.</param>
    /// <param name="target">Mutant: where the seed flies to (the seed bar).</param>
    public SeedShow(Kind kind, Vector2 at, float size, Texture2D seed, Texture2D? bud = null, Vector2 target = default)
    {
        _kind = kind;
        _at = at;
        _size = size;
        _seed = seed;
        _bud = bud;
        _target = target;
        ZIndex = 40;
        AddChild(_glow);
        _glow.Draw += DrawGlow;
    }

    public override void _Process(double delta)
    {
        _time += delta;
        if (_time >= Length) { QueueFree(); return; }
        QueueRedraw();
        _glow.QueueRedraw();
    }

    private static float Smooth(double x) { float t = Mathf.Clamp((float)x, 0, 1); return t * t * (3 - 2 * t); }

    private void Spot(Vector2 at, float size, Color color) =>
        _glow.DrawTextureRect(Soft, new Rect2(at - Vector2.One * size * .5f, Vector2.One * size), false, color);

    private void Picture(Texture2D texture, Vector2 at, float height, float turn, float alpha, Rect2? part = null, Vector2 pivot = default)
    {
        var all = texture.GetSize();
        var source = part ?? new Rect2(Vector2.Zero, all);
        float scale = height / all.Y;
        DrawSetTransform(at, turn, Vector2.One * scale);
        DrawTextureRectRegion(texture, new Rect2(source.Position - all * .5f - pivot, source.Size), source, new Color(1, 1, 1, alpha));
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
    }

    public override void _Draw()
    {
        if (_kind == Kind.Mutant) DrawMutant(); else DrawBud();
    }

    private void DrawGlow()
    {
        if (_kind == Kind.Mutant) GlowMutant(); else GlowBud();
    }

    // ---- 变异种子结出 ---------------------------------------------------------------------------

    private Vector2 SeedPlace(out float scale)
    {
        float rise = Smooth((_time - 1.2) / .9), fly = Smooth((_time - 2.6) / .4);
        scale = rise * Mathf.Lerp(1f, .3f, fly);
        return (_at - new Vector2(0, _size * .32f * rise)).Lerp(_target, fly);
    }

    private void DrawMutant()
    {
        // The field goes dark around this plant.
        float dark = .55f * Smooth(_time / .5) * (1 - Smooth((_time - 2.6) / .4));
        if (_dim == null)
        {
            _dimSize = Mathf.Max(_size * 14, 3400);
            float radius = _dimSize * .5f;
            _dim = new GradientTexture2D
            {
                Width = 256, Height = 256, Fill = GradientTexture2D.FillEnum.Radial,
                FillFrom = new Vector2(.5f, .5f), FillTo = new Vector2(1f, .5f),
                Gradient = new Gradient
                {
                    Offsets = new[] { 0f, _size * .7f / radius, _size * 2f / radius, 1f },
                    Colors = new[] { new Color(0, 0, 0, 0), new Color(0, 0, 0, 0), Colors.Black, Colors.Black }
                }
            };
        }
        var middle = _at + new Vector2(0, _size * .2f);
        DrawTextureRect(_dim, new Rect2(middle - Vector2.One * _dimSize * .5f, Vector2.One * _dimSize), false, new Color(1, 1, 1, dark));

        if (_time < 1.2) return;
        var place = SeedPlace(out float scale);
        float turn = Mathf.Pi * (Smooth((_time - 1.2) / .9) - 1);
        float alpha = 1 - Smooth((_time - 2.85) / .15);
        Picture(_seed, place, _size * .3f * scale, turn, alpha);
    }

    private void GlowMutant()
    {
        // 青、黄、绿三色柔光绕着花轮流亮，越来越快。
        float u = Mathf.Clamp((float)((_time - .4) / .9), 0, 1);
        float shown = Smooth((_time - .4) / .2) * (1 - Smooth((_time - 1.3) / .3));
        if (shown > 0)
            for (int i = 0; i < 3; i++)
            {
                float angle = Mathf.Tau * (u * u * 2.5f + i / 3f);
                float turn = Mathf.Max(0, Mathf.Cos(Mathf.Tau * (u * u * 4f - i / 3f)));
                var at = _at + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle) * .5f) * _size * .42f;
                Spot(at, _size * .75f, Forms[i] with { A = shown * (.3f + .6f * turn) });
            }
        if (_time < 1.2) return;
        var place = SeedPlace(out float scale);
        float fade = 1 - Smooth((_time - 2.85) / .15);
        Spot(place, _size * .95f * scale, new Color(1, 1, 1, .8f * fade * (1 - .35f * Smooth((_time - 2.1) / .5))));
        // 悬停时三个颜色的光点绕它一圈。
        float around = (float)((_time - 2.1) / .5);
        if (around is > 0 and < 1)
            for (int i = 0; i < 3; i++)
            {
                float angle = Mathf.Tau * (around + i / 3f);
                Spot(place + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle) * .6f) * _size * .24f, _size * .2f,
                    Forms[i] with { A = Mathf.Sin(Mathf.Pi * around) });
            }
    }

    // ---- 花苞变灯笼草种子 -----------------------------------------------------------------------

    private void DrawBud()
    {
        float open = Mathf.Clamp((float)((_time - .35) / .25), 0, 1);
        float after = Mathf.Clamp((float)((_time - .6) / .6), 0, 1);
        if (_bud != null && open < 1)
        {
            float swell = _size * Mathf.Lerp(1f, 1.12f, Smooth(_time / .35));
            var all = _bud.GetSize();
            if (open <= 0) Picture(_bud, _at, swell, 0, 1);
            else
                for (int side = -1; side <= 1; side += 2)
                {
                    // Each half turns outwards about the foot of the bud and fades.
                    var part = new Rect2(side < 0 ? 0 : all.X * .5f, 0, all.X * .5f, all.Y);
                    var foot = _at + new Vector2(0, swell * .5f);
                    Picture(_bud, foot + new Vector2(side * swell * .04f * open, 0), swell, side * Mathf.DegToRad(35) * open, 1 - open, part, new Vector2(0, all.Y * .5f));
                }
        }
        if (_time < .35) return;
        // The seed springs from 60% to 100%, dips a little and comes back.
        float spring = 1 + 2.2f * Mathf.Pow(open - 1, 3) + 1.2f * Mathf.Pow(open - 1, 2);
        float height = _size * 1.05f * Mathf.Lerp(.6f, 1f, spring);
        float dip = _size * .06f * Mathf.Sin(Mathf.Pi * Mathf.Min(after * 2, 1));
        Picture(_seed, _at + new Vector2(0, dip), height, 0, 1 - Smooth((after - .75) / .25));
    }

    private void GlowBud()
    {
        float open = Mathf.Clamp((float)((_time - .35) / .25), 0, 1);
        float after = Mathf.Clamp((float)((_time - .6) / .6), 0, 1);
        // 花苞里透出暖光，裂开时一团白光，然后退掉。
        if (_time < .35) Spot(_at, _size * 1.5f, new Color(1f, .8f, .45f, .7f * Smooth(_time / .35)));
        else Spot(_at, _size * (1.5f + .8f * open), new Color(1f, .97f, .9f, (1 - after) * .9f));
        if (after <= 0) return;
        for (int i = 0; i < 6; i++)
        {
            float side = (i - 2.5f) / 2.5f;
            var at = _at + new Vector2(side * _size * (.25f + .35f * after), -_size * (.2f + (.6f + .25f * Mathf.Abs(side)) * after));
            Spot(at, _size * .22f, new Color(1f, .9f, .6f, 1 - after));
        }
    }
}
