using Godot;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>
/// Art-direction trial "cyanotype" (蓝晒): the chamber is a Prussian-blue print with pale
/// blueprint lines, plants are pale silhouettes that show their own colours only where light
/// has reached them, and they fade back to the print as their darkness rises.
/// Off by default; debug key F4 or <c>-- --cyano</c> turns it on.
/// </summary>
public static class CyanoLook
{
    public static bool On;

    public static readonly Color Deep = new(.055f, .157f, .314f);
    public static readonly Color Mid = new(.173f, .361f, .573f);
    public static readonly Color Pale = new(.91f, .94f, .96f);
    public static readonly Color Paper = new(.93f, .905f, .84f);
    public static readonly Color Warm = new(.965f, .77f, .41f);

    private static Shader? _plant;
    private static Texture2D? _grain;

    public static Texture2D Grain => _grain ??= new NoiseTexture2D
    {
        Width = 256, Height = 256, Seamless = true,
        Noise = new FastNoiseLite { Frequency = .02f, FractalOctaves = 4 }
    };

    public static ShaderMaterial PlantMaterial(float seed)
    {
        _plant ??= GD.Load<Shader>("res://shaders/plant_cyano.gdshader");
        var m = new ShaderMaterial { Shader = _plant };
        m.SetShaderParameter("grain", Grain);
        m.SetShaderParameter("seed", seed);
        return m;
    }

    /// <summary>How much of its own colour a plant shows: all of it in light, less as darkness nears wilting.</summary>
    public static float ExposureOf(bool lit, bool weak, double darkness, double wiltAt)
    {
        if (lit) return 1;
        float kept = 1 - Mathf.Pow(Mathf.Clamp((float)(darkness / wiltAt), 0, 1), .6f);   // fades early, so darkness shows before it is dangerous
        return weak ? Mathf.Max(kept, .35f) : kept;
    }
}
