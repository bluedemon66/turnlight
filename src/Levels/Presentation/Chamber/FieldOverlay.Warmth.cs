using System;
using Godot;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>
/// 12-09（Xingtong 5：灯被拉下来后，字幕说光照到了每一格，但画面没变，该黑的地方还是黑的）。结尾「光漫开 → 环视 → 定格」的
/// 整体暖光，只是画面（ChamberGame.Ending.cs 每帧给 <see cref="Warmth"/> 和 <see cref="PretendUpright"/>）：
/// · 一层不读规则的调色（读屏幕）：暗部往暖褐色提起来（越暗提得越多，没有暗格），去掉冷色，饱和度略加，画面下半（地面）
///   再铺一层很淡的金色；亮部轻轻压住，不刷白、不过曝；
/// · 空气里慢慢往上浮的光尘（金色小点，淡入淡出）；
/// · 后期的暗角退到很浅；
/// · 蔫着的植株在光到的那一圈直起来（PretendUpright ≥ 0.5：换回它这一阶段的图、不再发灰发褐，竹和藤也不再蔫）——
///   和第 7 天演出「醒」一样只改画面；残骸不在其中。
/// 3D 那边（环境光、地面的环境色、穹顶玻璃的暖光）在 ChamberView.SetEndingWarmth。Warmth 0 时一切原样。
/// </summary>
public partial class FieldOverlay
{
    /// <summary>12-09: a wilted plant shown standing again, 0..1 (≥ 0.5 its picture of the stage it is in). The picture only.</summary>
    public Func<int, float>? PretendUpright { get; set; }

    private float _warmth;
    private ColorRect? _warmGrade;
    private ShaderMaterial? _warmMaterial;
    private CpuParticles2D? _motes;
    private Variant _postVignette;

    /// <summary>12-09: the ending's warm light over the whole picture, 0..1.</summary>
    public float Warmth
    {
        get => _warmth;
        set
        {
            value = Mathf.Clamp(value, 0, 1);
            if (Mathf.IsEqualApprox(value, _warmth)) return;
            bool was = _warmth > 0;
            _warmth = value;
            ApplyWarmth(was);
        }
    }

    private bool Upright(int slot) => PretendUpright != null && PretendUpright(slot) >= .5f;

    private const string WarmShader = @"shader_type canvas_item;
uniform sampler2D screen_tex : hint_screen_texture, filter_linear;
uniform float amount = 0.0;
void fragment() {
    vec3 c = texture(screen_tex, SCREEN_UV).rgb;
    float l = dot(c, vec3(0.299, 0.587, 0.114));
    // The shadows lifted toward a warm umber, the darker the more: no cell stays black.
    vec3 w = c + vec3(0.15, 0.105, 0.055) * pow(1.0 - l, 2.4);
    // The cold cast taken out.
    w *= vec3(1.03, 1.0, 0.9);
    // A little more colour, so the flowers stay full.
    float g = dot(w, vec3(0.299, 0.587, 0.114));
    w = mix(vec3(g), w, 1.1);
    // A very faint gold over the ground (the lower part of the picture).
    w += vec3(0.045, 0.032, 0.008) * smoothstep(0.3, 1.0, SCREEN_UV.y);
    // Highlights eased down, never washed out.
    w -= max(w - 0.86, vec3(0.0)) * 0.55;
    COLOR = vec4(mix(c, w, amount), 1.0);
}";

    private void ApplyWarmth(bool was)
    {
        float w = _warmth;
        if (w > 0 && _warmGrade == null)
        {
            _warmMaterial = new ShaderMaterial { Shader = new Shader { Code = WarmShader } };
            _warmGrade = new ColorRect { Name = "EndingWarmth", ZIndex = 31, MouseFilter = MouseFilterEnum.Ignore, Material = _warmMaterial };
            _warmGrade.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            AddChild(_warmGrade);
            _motes = Motes();
            AddChild(_motes);
        }
        if (_warmGrade != null)
        {
            _warmGrade.Visible = w > .001f;
            _warmMaterial!.SetShaderParameter("amount", w);
        }
        if (_motes != null)
        {
            _motes.Emitting = w > .05f;
            _motes.Visible = w > .001f;
            _motes.Modulate = new Color(1, 1, 1, w);
        }
        // The feed's vignette eases off (chamber_post_lite; the screen-reading post has none of its own).
        if (_post.Material is ShaderMaterial post)
        {
            if (!was) _postVignette = post.GetShaderParameter("vignette");
            float from = _postVignette.VariantType == Variant.Type.Nil ? .45f : (float)_postVignette;
            if (w > 0) post.SetShaderParameter("vignette", Mathf.Lerp(from, .12f, w));
            else post.SetShaderParameter("vignette", _postVignette);
        }
    }

    /// <summary>Light dust floating slowly up through the whole picture.</summary>
    private CpuParticles2D Motes()
    {
        var size = GetViewportRect().Size;
        var dot = new GradientTexture2D
        {
            Width = 24, Height = 24, Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = new Vector2(.5f, .5f), FillTo = new Vector2(1f, .5f),
            Gradient = new Gradient { Offsets = new[] { 0f, .35f, 1f }, Colors = new[] { Colors.White, new Color(1, 1, 1, .5f), new Color(1, 1, 1, 0) } }
        };
        var fade = new Gradient
        {
            Offsets = new[] { 0f, .2f, .75f, 1f },
            Colors = new[] { new Color(1f, .86f, .55f, 0), new Color(1f, .88f, .6f, .75f), new Color(1f, .9f, .66f, .6f), new Color(1f, .9f, .7f, 0) }
        };
        return new CpuParticles2D
        {
            Name = "EndingMotes", ZIndex = 33, Amount = 90, Lifetime = 9, Preprocess = 9, Emitting = false, Visible = false,
            Texture = dot, Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add },
            Position = size * .5f, EmissionShape = CpuParticles2D.EmissionShapeEnum.Rectangle, EmissionRectExtents = size * .55f,
            Direction = Vector2.Up, Spread = 35, InitialVelocityMin = 4, InitialVelocityMax = 13, Gravity = new Vector2(0, -1.5f),
            ScaleAmountMin = .25f, ScaleAmountMax = .75f, ColorRamp = fade, LocalCoords = true,
        };
    }

    /// <summary>Tests and captures: whether the ending's warm layer is on screen, and how far.</summary>
    public float WarmthForTest() => _warmGrade?.Visible == true ? _warmth : 0;
}
