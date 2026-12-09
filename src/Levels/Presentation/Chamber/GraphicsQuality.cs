using Godot;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>
/// 迭代 4：画质档位（data/camera-levels.json interface.quality：high / medium / low）。
/// high 是迭代 3 的画面原样；medium、low 只减看不太出来的开销，量到的帧率见 docs/auto-iterate-log.md 迭代 4。
/// interface.qualityAutoLower 为 true 时，开着玩、帧率连续几秒低于 <see cref="LowerBelowFps"/> 就降一档（只降不升，提示行说一句）。
/// </summary>
public static class GraphicsQuality
{
    public enum Level { Low, Medium, High }

    public static Level Current { get; private set; } = Level.High;

    public static Level Parse(string? name) => name?.Trim().ToLowerInvariant() switch
    {
        "low" => Level.Low,
        "medium" => Level.Medium,
        _ => Level.High,
    };

    public static string Name(Level level) => level switch { Level.Low => "低", Level.Medium => "中", _ => "高" };

    /// <summary>竹和藤静止时（镜头不动、没有演出）隔几帧重算一次形状（几株错开）；1 = 每帧。</summary>
    public static int RigInterval => Current switch { Level.Low => 6, Level.Medium => 3, _ => 1 };
    /// <summary>迭代 5：中、低档的摆动由 bamboo_rig.gdshader 做，静止时只为叶子的轻颤隔这么多帧重算一次。</summary>
    public static int RigStillInterval => Current switch { Level.Low => 24, Level.Medium => 12, _ => 1 };
    /// <summary>迭代 5：中、低档藤在爬、蔫下去、淡出这类慢变化时隔几帧重算一次（镜头在动或有演出时仍每帧）。</summary>
    public static int RigSlowInterval => Current switch { Level.Low => 3, Level.Medium => 2, _ => 1 };
    /// <summary>光柱体积每根光柱沿视线取样的步数（chamber_beam_volume.gdshader steps）。</summary>
    public static int BeamSteps => Current switch { Level.Low => 10, Level.Medium => 20, _ => 28 };
    /// <summary>地面石头和土的细节（chamber_floor.gdshader detail：2 原样，1 少一层噪声，0 少两层）。迭代 5 起地板和土用开局烘好的贴图，这一项只管坑壁和远处的雾。</summary>
    public static int FloorDetail => Current switch { Level.Low => 0, Level.Medium => 1, _ => 2 };
    /// <summary>浮尘粒子数量的倍数。</summary>
    public static float DustScale => Current switch { Level.Low => .4f, Level.Medium => .6f, _ => 1f };
    /// <summary>后期读整幅画面（chamber_post：色边、暗部冷亮部暖）；false 用只做乘法的 chamber_post_lite（暗角、扫描线、颗粒、破顶期的暖色），迭代 5 起暗部冷亮部暖由植物、竹藤的着色器和 3D 的颜色校正表做（feed_grade.gdshaderinc、ChamberView.SetFeedGrade）。读整幅画面在这台核显机器上每帧多 15～25 毫秒（迭代 5 量的）。</summary>
    // 迭代 10：选了 default 以外的画面方案（ChamberLook）时高档也不读屏幕，调色由方案自己做。
    public static bool PostReadsScreen => Current == Level.High && ChamberLook.Current == ChamberLook.Kind.Default;
    /// <summary>迭代 5：植物只在呼吸（没有换阶段的动作、大小没变）时隔几帧重画一次（几株错开）。</summary>
    public static int PlantBreathInterval => Current == Level.High ? 1 : 2;
    /// <summary>植物图弯曲时每一横条在屏幕上约多高（像素）；0 = 原样每 6 行原图一条。</summary>
    public static float PlantStripPixels => Current switch { Level.Low => 4f, Level.Medium => 2.5f, _ => 0f };
    /// <summary>泛光（WorldEnvironment glow）。</summary>
    public static bool Glow => Current != Level.Low;
    /// <summary>植物影子的模糊取样（plant_shadow.gdshader taps：5 = 5×5，3 = 3×3）。</summary>
    public static int ShadowTaps => Current == Level.High ? 5 : 3;

    /// <summary>Auto-lower: below this many frames a second for <see cref="LowerAfterSeconds"/> while the day runs.</summary>
    public const float LowerBelowFps = 24, LowerAfterSeconds = 4;

    public static void Set(Level level) => Current = level;
}
