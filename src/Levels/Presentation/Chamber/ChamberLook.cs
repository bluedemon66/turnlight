using Godot;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>
/// 迭代 10：画面方案（data/camera-levels.json interface.look，设置里「画面方案」）。default 是现在的画面，一个值都不改；
/// 其余三套只换参数，不换代码路径：3D 的环境、地面和穹顶的几个颜色、3D 的颜色校正表（<see cref="SceneGrade"/>），
/// 2D 植物和竹藤的着色器里同一个全局参数 look 选的曲线（feed_grade.gdshaderinc 的 look_color、plant_lit 暗处的样子），
/// 只做乘法的后期（chamber_post_lite 的扫描线、颗粒、暗角颜色、纸纹、滚动的暗带），界面的调色板（<see cref="ChamberStyle"/>）。
/// 都不读屏幕（迭代 5：读一次整幅屏幕在这台核显上要 15～25 毫秒），所以选了非 default 的方案时高档也用 chamber_post_lite。
/// - paper「纸上记录」：整间舱压成暖灰的纸色，光是纸上留出来的白，穹顶的骨架成了墨线；植物在光里是淡彩，离开光褪成铅笔稿。
/// - dawn「温室清晨」：整体提亮，暗处是清晨的冷青、亮处更暖，玻璃透出天色，监控的扫描线和颗粒去掉。
/// - feed「夜视监控」：单色的夜视绿，亮度就是生机（暗处的植株沉下去），扫描线、颗粒更重，一条暗带慢慢往下滚。
/// </summary>
public static class ChamberLook
{
    public enum Kind { Default, Paper, Dawn, Feed }

    public static Kind Current { get; private set; } = Kind.Default;

    public static readonly Kind[] All = { Kind.Default, Kind.Paper, Kind.Dawn, Kind.Feed };

    public static Kind Parse(string? name) => name?.Trim().ToLowerInvariant() switch
    {
        "paper" => Kind.Paper,
        "dawn" => Kind.Dawn,
        "feed" => Kind.Feed,
        _ => Kind.Default,
    };

    public static string Key(Kind kind) => kind switch { Kind.Paper => "paper", Kind.Dawn => "dawn", Kind.Feed => "feed", _ => "default" };

    public static string Name(Kind kind) => kind switch { Kind.Paper => "纸上记录", Kind.Dawn => "温室清晨", Kind.Feed => "夜视监控", _ => "默认" };

    public static void Set(Kind kind) => Current = kind;

    /// <summary>The look's value for the global shader parameter <c>look</c> (0 default, 1 paper, 2 dawn, 3 feed).</summary>
    public static float ShaderId => (float)Current;

    // ---- 3D ------------------------------------------------------------------------------------------
    public static Color Background => Current switch
    {
        Kind.Paper => new Color(.05f, .045f, .04f),
        Kind.Dawn => new Color(.16f, .2f, .26f),
        _ => new Color(.012f, .016f, .024f),
    };

    public static Color Ambient => Current switch
    {
        Kind.Paper => new Color(.62f, .6f, .58f),
        Kind.Dawn => new Color(.78f, .82f, .9f),
        Kind.Feed => new Color(.5f, .54f, .62f),
        _ => new Color(.42f, .48f, .6f),
    };

    /// <summary>chamber_floor's ambient (the stone and soil away from any light).</summary>
    public static Color FloorAmbient => Current switch
    {
        Kind.Paper => new Color(.36f, .35f, .335f),
        Kind.Dawn => new Color(.4f, .43f, .47f),   // 12-07 做深: lower, so the lit cells stand out; the sun tints it in the shader
        Kind.Feed => new Color(.27f, .29f, .33f),
        _ => new Color(.2f, .22f, .28f),
    };

    public static Color GlassLow => Current switch
    {
        Kind.Paper => new Color(.3f, .28f, .26f),
        Kind.Dawn => new Color(.3f, .33f, .38f),
        _ => new Color(.035f, .05f, .085f),
    };

    public static Color GlassHigh => Current switch
    {
        Kind.Paper => new Color(.42f, .4f, .37f),
        Kind.Dawn => new Color(.3f, .43f, .6f),   // a clear morning blue at the zenith, not white
        Kind.Feed => new Color(.12f, .15f, .2f),
        _ => new Color(.09f, .13f, .2f),
    };

    public static float GlassWarm => Current switch { Kind.Dawn => 1.4f, Kind.Paper => .3f, _ => .6f };

    public static Color Strut => Current switch
    {
        Kind.Paper => new Color(.03f, .028f, .026f),
        Kind.Dawn => new Color(.2f, .22f, .25f),
        _ => new Color(.085f, .1f, .13f),
    };

    public static Color Ring => Current switch
    {
        Kind.Paper => new Color(.06f, .055f, .05f),
        Kind.Dawn => new Color(.12f, .13f, .15f),
        _ => new Color(.07f, .075f, .085f),
    };

    /// <summary>12-07 温室清晨做深: how much of the sunrise the glass and the floor show (0 for every other look).</summary>
    public static float Sunrise => Current == Kind.Dawn ? 1f : 0f;

    // 最终版 (12-07): dawn's three extras, each with its own switch in camera-levels.json's interface (dawnDrops,
    // dawnGlint, dawnLeaves). The environment variable DAWN_FX overrides all three for measuring: "none", "all", or a
    // list such as "drops,glint".
    private static bool[]? _extras;
    private static bool Extra(int index)
    {
        if (_extras == null)
        {
            var ui = LevelDemoConfig.Load().Ui;
            _extras = new[] { ui.DawnDrops, ui.DawnGlint, ui.DawnLeaves };
            string forced = OS.GetEnvironment("DAWN_FX").Trim().ToLowerInvariant();
            if (forced != "")
                _extras = new[] { forced == "all" || forced.Contains("drops"), forced == "all" || forced.Contains("glint"), forced == "all" || forced.Contains("leaves") };
        }
        return Current == Kind.Dawn && _extras[index];
    }

    /// <summary>Drops running down the misted low glass (chamber_glass <c>drops</c>).</summary>
    public static float Drops => Extra(0) ? 1f : 0f;
    /// <summary>The chamber's warm light glancing off the panes (chamber_glass <c>glint</c>).</summary>
    public static float Glint => Extra(1) ? 1f : 0f;
    /// <summary>A leaf drifting down the side of the picture now and then (DawnLeaves).</summary>
    public static bool Leaves => Extra(2);

    // ---- 12-09 钢笔素描（interface.sketchFloor）---------------------------------------------------------
    // 落雪 12-09「把地板的纹理换成钢笔素描风格，改一改场景的美术」。只在 default 和 dawn 两套里起作用（paper / feed 原样）。
    // 地面：纸色打底，墨色的排线 / 交叉排线按受光画明暗（亮处留白），格子边和砖缝是抖动的墨线，土用短划和点；
    // 穹顶：骨架成墨线，玻璃上很淡的斜排线。false = 原来的地面和穹顶，一个值都不改。
    private static bool? _sketchConfig;
    /// <summary>Tests and captures (SetSketchForTest): overrides interface.sketchFloor; null = the config.</summary>
    public static bool? SketchOverride { get; set; }
    public static bool SketchOn
    {
        get
        {
            _sketchConfig ??= LevelDemoConfig.Load().Ui.SketchFloor;
            return (SketchOverride ?? _sketchConfig.Value) && Current is Kind.Default or Kind.Dawn;
        }
    }
    public static float Sketch => SketchOn ? 1f : 0f;

    // ---- 12-10 贴图地面（interface.photoFloor）----------------------------------------------------------
    // 落雪 12-10「先把土壤换成这个图片的样子，然后按照这个风格生成混凝土的纹理做地板」。所有画面方案都起作用。
    private static bool? _photoConfig;
    /// <summary>Tests and captures (SetPhotoFloorForTest): overrides interface.photoFloor; null = the config.</summary>
    public static bool? PhotoOverride { get; set; }
    private static bool? _metalRimConfig;
    /// <summary>Tests and captures (SetPhotoRimForTest): overrides interface.photoFloorMetalRim; null = the config.</summary>
    public static bool? MetalRimOverride { get; set; }
    /// <summary>12-10 第二版: the field's frame in metal instead of wood (落雪: wood first, metal if wood does not work).</summary>
    public static bool MetalRim
    {
        get
        {
            _metalRimConfig ??= LevelDemoConfig.Load().Ui.PhotoFloorMetalRim;
            return MetalRimOverride ?? _metalRimConfig.Value;
        }
    }
    public static bool PhotoOn
    {
        get
        {
            _photoConfig ??= LevelDemoConfig.Load().Ui.PhotoFloor;
            return PhotoOverride ?? _photoConfig.Value;
        }
    }

    /// <summary>The paper the floor is drawn on (lit by the chamber's light like the stone was): grey-blue sketch paper by default, an old warm sheet at dawn.</summary>
    public static Color SketchPaper => Current == Kind.Dawn ? new Color(.47f, .44f, .39f) : new Color(.41f, .42f, .45f);
    /// <summary>The ink: deep blue-black.</summary>
    public static Color SketchInk => Current == Kind.Dawn ? new Color(.2f, .125f, .07f) : new Color(.17f, .105f, .06f);
    /// <summary>What the far floor fades to (the paper in the chamber's shade, no longer drawn on).</summary>
    public static Color SketchFar => Current == Kind.Dawn ? new Color(.2f, .2f, .21f) : new Color(.05f, .055f, .07f);

    public static float GlowIntensity => Current switch { Kind.Dawn => 1.15f, Kind.Paper => .55f, _ => .9f };

    /// <summary>
    /// The 3D's colour correction for the look (display space, after the tone mapping), as a function: ChamberView turns it
    /// into the environment's 32³ table. Default never comes here (it keeps the feed grade of 迭代 5).
    /// </summary>
    public static Vector3 SceneGrade(Kind kind, Vector3 c)
    {
        float lum = c.X * .3f + c.Y * .59f + c.Z * .11f;
        switch (kind)
        {
            case Kind.Paper:
            {
                // Everything becomes a tone of the paper: the darkest is brown ink, the light is the paper left blank.
                float t = Smooth(.12f, .82f, Mathf.Sqrt(lum));
                var ink = new Vector3(.25f, .2f, .16f);
                var paper = new Vector3(.95f, .925f, .85f);
                var col = ink.Lerp(paper, t);
                // A wash of the colour that was there, more of it in the light (the lamp's warmth on the paper).
                col += (c - new Vector3(lum, lum, lum)) * (.25f + .45f * t);
                return col;
            }
            case Kind.Dawn:
            {
                var col = c * .88f + new Vector3(.06f, .09f, .12f) * (1 - Smooth(0, .6f, lum));
                col = col.Lerp(col * new Vector3(1.07f, 1, .86f), Smooth(.4f, .95f, lum));
                float l2 = col.X * .3f + col.Y * .59f + col.Z * .11f;
                return new Vector3(l2, l2, l2).Lerp(col, 1.12f);
            }
            case Kind.Feed:
                return FeedRamp(lum);
            default:
                return c;
        }
    }

    /// <summary>Night-vision green by brightness (the same curve as feed_grade.gdshaderinc's for the 2D).</summary>
    public static Vector3 FeedRamp(float lum)
    {
        float k = Mathf.Pow(Mathf.Clamp(lum * 1.7f + .025f, 0, 1), .8f);
        var g = new Vector3(0, .03f, .012f).Lerp(new Vector3(.38f, .95f, .46f), k);
        return g.Lerp(new Vector3(.9f, 1, .88f), Smooth(.78f, 1, k));
    }

    private static float Smooth(float a, float b, float x)
    {
        float t = Mathf.Clamp((x - a) / (b - a), 0, 1);
        return t * t * (3 - 2 * t);
    }

    // ---- 后期（chamber_post_lite）---------------------------------------------------------------------
    /// <summary>Scan lines, grain, vignette depth, the vignette's colour, paper grain (0 / 1), the rolling dark band (0 / 1).</summary>
    public static (float Scan, float Grain, float Vignette, Color Edge, float Paper, float Roll) Post => Current switch
    {
        Kind.Paper => (0, .05f, .3f, new Color(.84f, .74f, .6f), 1, 0),
        Kind.Dawn => (0, .03f, .26f, new Color(.9f, .95f, 1f), 0, 0),
        Kind.Feed => (.09f, .16f, .55f, new Color(.55f, .75f, .55f), 0, 1),
        _ => (.035f, .09f, .45f, new Color(1, 1, 1), 0, 0),
    };
}
