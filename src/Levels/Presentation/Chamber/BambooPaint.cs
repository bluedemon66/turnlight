using System;
using Godot;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>
/// 迭代 3：窜天竹和菩提藤的「画面质感」贴图，全部在第一次用到时由代码生成（不读图片文件）。
/// 都是接近白色的明暗图，乘在 <see cref="BambooRig"/> 原来的顶点颜色上，所以受光、雾、蔫的颜色照旧。
/// 几张图拼在一张 <see cref="Atlas"/> 里，整棵竹子一次交给渲染器（逐个形状画在这台机器上太慢）。
///
/// - <see cref="Culm"/>：一节竹竿。横向按圆柱角度排（贴到竹竿上时纤维往两边挤，显得圆），纵向一节一张、上下接得上。
///   纵向纤维、几条深一点的筋、零星的褐色斑点，靠下的节略暗、靠上的节略泛白（竹粉）。
/// - <see cref="Blade"/>：竹叶。u 沿叶长（0 叶柄 → 1 叶尖），v 横过叶面（0.5 是主脉）。浅色主脉、几条平行脉、
///   叶缘略暗、叶尖微微焦黄。
/// - <see cref="Heart"/>：菩提叶。羽状侧脉斜向叶尖，叶面中间亮、叶缘暗。
/// - <see cref="Bark"/>：藤皮。纵向的皮纹和几处深色裂口。
/// - <see cref="Shadow"/>：地上的竹影（给 plant_shadow.gdshader 用，只看透明度）：一根细竿、几个节、两侧几簇叶。
/// </summary>
public static class BambooPaint
{
    /// <summary>总开关（data/camera-levels.json interface.bambooPainted）：false 回到 12-07 的纯色块画法。</summary>
    public static bool On = true;

    private static ImageTexture? _atlas, _shadow;

    /// <summary>
    /// The pictures side by side in one texture (256 × 256), so the whole rig can go to the renderer as one triangle
    /// array (see BambooRig.Flush): culm 64×256 at (0,0), blade 128×32 at (64,0), heart 128×64 at (64,32),
    /// bark 32×256 (two repeats) at (192,0), plain white 16×16 at (232,0) for the shapes without a picture.
    /// </summary>
    public static Texture2D Atlas => _atlas ??= MakeAtlas();
    public static readonly Rect2 CulmRegion = new(0, 0, 64, 256), BladeRegion = new(64, 0, 128, 32),
        HeartRegion = new(64, 32, 128, 64), BarkRegion = new(192, 0, 32, 256);
    public static readonly Vector2 WhiteUv = new(240f / 256, 8f / 256);
    public const float AtlasSize = 256;
    public static Texture2D Shadow => _shadow ??= ImageTexture.CreateFromImage(Make(48, 256, ShadowPixel));

    private static ImageTexture MakeAtlas()
    {
        var atlas = Image.CreateEmpty(256, 256, false, Image.Format.Rgba8);
        atlas.Fill(Colors.White);
        void Put(Image image, Rect2 at) => atlas.BlitRect(image, new Rect2I(0, 0, image.GetWidth(), image.GetHeight()), (Vector2I)at.Position);
        Put(Make(64, 256, CulmPixel), CulmRegion);
        Put(Make(128, 32, BladePixel), BladeRegion);
        Put(Make(128, 64, HeartPixel), HeartRegion);
        var bark = Make(32, 128, BarkPixel);
        Put(bark, new Rect2(192, 0, 32, 128));
        Put(bark, new Rect2(192, 128, 32, 128));
        return ImageTexture.CreateFromImage(atlas);
    }

    private static Image Make(int w, int h, Func<float, float, int, int, Color> pixel)
    {
        var image = Image.CreateEmpty(w, h, false, Image.Format.Rgba8);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                image.SetPixel(x, y, pixel((x + .5f) / w, (y + .5f) / h, w, h));
        return image;
    }

    // ---- Noise (periodic, so the pictures tile) ---------------------------------------------------

    private static float Hash(int x, int y, int seed)
    {
        uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
        h = (h ^ (h >> 13)) * 1274126177u;
        return ((h ^ (h >> 16)) & 0xffffff) / (float)0xffffff;
    }

    /// <summary>Value noise on a <paramref name="px"/> × <paramref name="py"/> lattice that wraps at 0 and 1 in both directions.</summary>
    private static float Noise(float u, float v, int px, int py, int seed)
    {
        float x = u * px, y = v * py;
        int x0 = (int)MathF.Floor(x), y0 = (int)MathF.Floor(y);
        float fx = x - x0, fy = y - y0;
        fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
        int Wx(int i) => ((i % px) + px) % px;
        int Wy(int i) => ((i % py) + py) % py;
        float a = Hash(Wx(x0), Wy(y0), seed), b = Hash(Wx(x0 + 1), Wy(y0), seed);
        float c = Hash(Wx(x0), Wy(y0 + 1), seed), d = Hash(Wx(x0 + 1), Wy(y0 + 1), seed);
        return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
    }

    private static float Smooth(float a, float b, float t) { t = Mathf.Clamp((t - a) / (b - a), 0, 1); return t * t * (3 - 2 * t); }

    // ---- Pictures --------------------------------------------------------------------------------

    /// <summary>u across the culm by angle (0 left edge … 1 right edge), v along one internode (0 lower node … 1 upper node).</summary>
    private static Color CulmPixel(float u, float v, int w, int h)
    {
        // Fibres: fine vertical grain (many columns, few rows) over a slower drift.
        float grain = Noise(u, v, 48, 3, 1) * .6f + Noise(u, v, 96, 5, 2) * .4f;
        float drift = Noise(u, v, 4, 2, 3);
        float l = .86f + (grain - .5f) * .3f + (drift - .5f) * .26f;
        // A few darker ribs running the length.
        float rib = Noise(u, v, 12, 1, 4);
        if (rib > .66f) l -= (rib - .66f) * 1.1f;
        // Lower end of the internode a touch darker, the top under the next node a touch paler (竹粉).
        l *= 1 - .07f * Smooth(.18f, 0, v);
        float bloom = Smooth(.8f, .97f, v) * .06f;
        var c = new Color(l + bloom, l + bloom, l * .97f + bloom * 1.1f);
        // Speckles: small brown flecks stretched along the grain.
        float fleck = Noise(u * 1f, v * 1f, 40, 22, 5);
        if (fleck > .83f)
        {
            float k = Smooth(.83f, .93f, fleck) * .45f;
            c = c.Lerp(new Color(c.R * .72f, c.G * .62f, c.B * .45f), k);
        }
        return new Color(Mathf.Min(c.R, 1), Mathf.Min(c.G, 1), Mathf.Min(c.B, 1));
    }

    /// <summary>u along the blade (0 stalk … 1 tip), v across (0 one edge … 1 the other, 0.5 the midrib).</summary>
    private static Color BladePixel(float u, float v, int w, int h)
    {
        float d = MathF.Abs(v - .5f) * 2;
        float l = .82f + .12f * (1 - d * d);
        // Parallel veins, converging on the tip because the blade narrows there.
        float veins = MathF.Pow(MathF.Abs(MathF.Sin(d * MathF.PI * 4.5f)), 12);
        l += veins * .1f * (1 - u * .6f);
        // Midrib: a pale line, fading toward the tip.
        l += MathF.Exp(-(d / .06f) * (d / .06f)) * .22f * (1 - Smooth(.7f, 1, u));
        // The blade is folded a little along the midrib: one side of it catches more light.
        l += (v > .5f ? .07f : -.05f) * Smooth(.0f, .12f, d) * (1 - Smooth(.4f, .9f, d));
        // Edges darker; the base where it folds darker.
        l *= 1 - .28f * Smooth(.68f, 1, d);
        l *= 1 - .12f * Smooth(.12f, 0, u);
        l += (Noise(u, v, 8, 3, 7) - .5f) * .1f;
        var c = new Color(l, l, l);
        // The tip dries a little (yellow-brown).
        float dry = Smooth(.82f, 1, u) * .4f;
        c = c.Lerp(new Color(l * 1.05f, l * .86f, l * .52f), dry);
        return new Color(Mathf.Min(c.R, 1), Mathf.Min(c.G, 1), Mathf.Min(c.B, 1));
    }

    /// <summary>The 菩提 leaf: u along (0 stalk … 1 drip tip), v across.</summary>
    private static Color HeartPixel(float u, float v, int w, int h)
    {
        float d = MathF.Abs(v - .5f) * 2;
        float l = .8f + .16f * (1 - d * d);
        // Midrib.
        l += MathF.Exp(-(d / .05f) * (d / .05f)) * .2f;
        // Side veins: from the midrib slanting toward the tip, curving along the edge.
        float slant = u - d * .42f;
        float vein = MathF.Pow(MathF.Abs(MathF.Cos(slant * MathF.PI * 7.5f)), 18) * (1 - Smooth(.55f, .92f, d)) * Smooth(.03f, .1f, d);
        l += vein * .16f;
        // The edge and the stalk end in shade.
        l *= 1 - .22f * Smooth(.7f, 1, d);
        l *= 1 - .1f * Smooth(.08f, 0, u);
        l += (Noise(u, v, 6, 4, 11) - .5f) * .05f;
        return new Color(Mathf.Min(l, 1), Mathf.Min(l * .99f, 1), Mathf.Min(l * .94f, 1));
    }

    /// <summary>u across the stem, v along it.</summary>
    private static Color BarkPixel(float u, float v, int w, int h)
    {
        float d = MathF.Abs(u - .5f) * 2;
        float grain = Noise(u, v, 8, 4, 13) * .55f + Noise(u, v, 16, 6, 14) * .45f;
        float l = .82f + (grain - .5f) * .26f;
        float crack = Noise(u, v, 6, 10, 15);
        if (crack > .74f) l -= (crack - .74f) * 1.1f;
        l *= 1 - .2f * Smooth(.6f, 1, d);
        return new Color(Mathf.Clamp(l, 0, 1), Mathf.Clamp(l * .97f, 0, 1), Mathf.Clamp(l * .92f, 0, 1));
    }

    /// <summary>The bamboo's shadow on the soil (only alpha matters): v 0 far end … 1 the foot.</summary>
    private static Color ShadowPixel(float u, float v, int w, int h)
    {
        float x = (u - .5f) * w, y = v * h;
        // The culm: thin, a little thicker at the foot, a bump at each node.
        float half = 4f + 3f * v;
        float node = MathF.Abs(((y / 34f) % 1) - .5f);
        if (node > .45f) half += 2f;
        float a = Smooth(half + 1, half - .5f, MathF.Abs(x));
        // Tufts of leaves at some nodes, alternating sides, toward the far end.
        for (int k = 0; k < 6; k++)
        {
            float ny = 20 + k * 34;
            if (ny > h * .8f) break;
            float side = k % 2 == 0 ? 1 : -1;
            for (int b = 0; b < 4; b++)
            {
                float ang = (-.5f + b * .32f) * side;
                var dir = new Vector2(MathF.Sin(ang) * side * 1.0f + side * .9f, -MathF.Cos(ang) * .6f).Normalized();
                var p = new Vector2(x, y - ny);
                float along = p.Dot(dir);
                float across = MathF.Abs(p.X * dir.Y - p.Y * dir.X);
                float len = 18 + 5 * Hash(k, b, 3);
                if (along < 0 || along > len) continue;
                float width = 4.5f * MathF.Sin(MathF.PI * along / len);
                a = MathF.Max(a, Smooth(width + .8f, width - .4f, across) * .85f);
            }
        }
        return new Color(1, 1, 1, a);
    }
}
