using Godot;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>
/// 12-09（Xingtong 5）：结尾光漫开以后 3D 这一半的暖光。0 = 现在的画面方案原样（ApplyLook 放回），1 = 暖的环境光、
/// 地面和场外石地的环境色是暖褐、穹顶玻璃映出暖光、背景不再是冷黑。画面这一半在 FieldOverlay.Warmth。
/// </summary>
public partial class ChamberView
{
    private float _endingWarmth;

    // What the warm light comes to, the same for both looks (dawn is already warm and moves less).
    private static readonly Color WarmAmbient = new(.78f, .68f, .54f), WarmFloorAmbient = new(.36f, .3f, .23f),
        WarmGlassLow = new(.1f, .085f, .07f), WarmGlassHigh = new(.22f, .18f, .13f), WarmBackground = new(.05f, .04f, .032f);

    public void SetEndingWarmth(float amount)
    {
        amount = Mathf.Clamp(amount, 0, 1);
        if (Mathf.IsEqualApprox(amount, _endingWarmth)) return;
        _endingWarmth = amount;
        if (amount <= 0) { ApplyLook(); return; }
        bool own = ChamberLook.Current == ChamberLook.Kind.Default;
        // The look's own values (default: the shaders' defaults, which ApplyLook leaves in place).
        var floor = own ? new Color(.2f, .22f, .28f) : ChamberLook.FloorAmbient;
        var low = own ? new Color(.035f, .05f, .085f) : ChamberLook.GlassLow;
        var high = own ? new Color(.09f, .13f, .2f) : ChamberLook.GlassHigh;
        float warm = ChamberLook.GlassWarm;
        float k = amount;
        _environment.AmbientLightColor = ChamberLook.Ambient.Lerp(WarmAmbient, k);
        _environment.BackgroundColor = ChamberLook.Background.Lerp(WarmBackground, k);
        foreach (var m in new[] { _stone, _soil }) m.SetShaderParameter("ambient", floor.Lerp(WarmFloorAmbient, k));
        _glass.SetShaderParameter("low_color", low.Lerp(WarmGlassLow, k));
        _glass.SetShaderParameter("high_color", high.Lerp(WarmGlassHigh, k));
        _glass.SetShaderParameter("warm_amount", Mathf.Lerp(warm, Mathf.Max(warm, 1.1f), k));
    }

    public float EndingWarmthForTest() => _endingWarmth;
}
