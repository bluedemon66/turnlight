using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>
/// The inside of the biosphere chamber as seen by its camera: a stone plate with an
/// N x N grid of sunken pits, a dome of triangular glass panels on struts, and one beam
/// of light from a lamp that stays above the glass and is never shown.
/// Cell (column, row) sits at x = column - (N - 1) / 2, z = row - (N - 1) / 2; row 0 is
/// the back row, farthest from the camera.
/// </summary>
public partial class ChamberView : Node3D
{
    public const float PitInset = .09f;
    public const float PitDepth = .22f;
    public const float DomeRadius = 6f;
    // The dome is narrower side to side, so its panels frame the left and right of the picture.
    public const float DomeWidth = .66f;
    // Keep camera and enclosure in the same proportions as the field changes.
    private float RoomScale => GridSize / 5f * 1.32f;
    private float RoomRadius => DomeRadius * RoomScale;
    // 12-06: every shaft is drawn by one volume (chamber_beam_volume). Slot 0 main, 1-2 auxiliary,
    // 3.. sunlight through broken panes. Each has its own floating dust.
    private const int MaxShafts = 8;
    private readonly Shaft?[] _shafts = new Shaft?[MaxShafts];
    private readonly CpuParticles3D?[] _dust = new CpuParticles3D?[MaxShafts];
    private record struct Shaft(Vector2 Center, Vector2 Half, Vector2 Axis, float LampY, Vector2 Tilt, float Hard, Color Color);
    private readonly List<Vector2> _skyLandings = new();
    private readonly List<Vector3> _skyEntries = new();
    private readonly List<Vector3> _panelCenters = new();
    private readonly Vector3[] _auxEntries = new Vector3[2];
    private ShaderMaterial _glassGlow = null!, _strutMaterial = null!;
    private ImageTexture? _lightMap;
    private int _selectedBeam = -1;
    /// <summary>Sunlight comes down from here (upper left, behind the field), the same for every broken pane.</summary>
    private static readonly Vector3 SunDirection = new Vector3(-.42f, 1f, -.5f).Normalized();
    public static readonly Color LampColor = new(1f, .8f, .5f), SkyColor = new(1f, .98f, .93f);
    private readonly Vector2[] _auxCenters = new Vector2[2];
    private int _auxCount = -1;
    private const float LampHeight = 14f;
    private const int MaxShadowSegments = 48;

    private static readonly float[] RingElevations = { 0, 19, 37, 54, 70 };
    private const int PanelsPerRing = 11;

    public int GridSize { get; private set; } = 5;
    public Vector2 BeamHalf { get; private set; }
    // ---- The player's camera (12-07, 落雪): wheel = nearer / farther, left drag = turn ------------
    // The camera orbits a point on the field. Far end = the fixed view the game always had (the whole
    // field in frame); near end = plants clearly bigger. It can never leave the glass: the distance is
    // cut short where the dome is close (the dome is narrow side to side), so no angle shows the outside.

    /// <summary>Limits of the player's camera (data/camera-levels.json, interface.camera*).</summary>
    public record struct CameraLimits(float NearZoom, float YawDegrees, float PitchUpDegrees, float PitchDownDegrees, float WheelStep, float DragDegreesPerPixel);
    public CameraLimits Limits { get; set; } = new(.5f, 32, 9, 7, .09f, .18f);

    private float _yaw, _pitch, _zoom = 1, _yawGoal, _pitchGoal, _zoomGoal = 1;
    private Vector2 _focus, _focusGoal;
    private bool _show;

    /// <summary>False while a scripted shot (looking up at the lamp, pulling back) holds the camera.</summary>
    public bool CameraFree => !_show;
    /// <summary>True when the player has moved the camera away from the default view.</summary>
    public bool CameraMoved => Mathf.Abs(_yawGoal) > .002f || Mathf.Abs(_pitchGoal) > .002f || _zoomGoal < .998f;

    private Vector3 DefaultEye => new Vector3(0, 3.75f, 4.45f) * RoomScale;
    private Vector3 DefaultTarget => new Vector3(0, -.15f, -.05f) * RoomScale;

    // ---- 阶段切换和开局的镜头 (12-07, 代码对话) ---------------------------------------------------
    /// <summary>0 = the experiment's view; 1 = the breakthrough's: a little lower and nearer (第 7 天起). Eased by the phase-shift scene.</summary>
    public float Stance { get; set; }
    public float StancePitchDegrees { get; set; } = -3;
    public float StanceZoom { get; set; } = .95f;
    private float _arrive = 1, _arriveSeconds = 1, _arriveFrom = 1;

    /// <summary>A new day: the camera starts nearer (<paramref name="zoom"/> of the distance) and eases out to the player's view. It never locks the controls.</summary>
    public void Arrive(float seconds, float zoom)
    {
        if (seconds <= 0) return;
        _arrive = 0;
        _arriveSeconds = seconds;
        _arriveFrom = zoom;
    }

    private Transform3D ViewOf(float yaw, float pitch, float zoom, Vector2 focus)
    {
        float eased = _arrive * _arrive * (3 - 2 * _arrive);
        pitch += Mathf.DegToRad(StancePitchDegrees) * Stance;
        zoom *= Mathf.Lerp(1, StanceZoom, Stance) * Mathf.Lerp(_arriveFrom, 1, eased);
        var arm = DefaultEye - DefaultTarget;
        var target = DefaultTarget + new Vector3(focus.X, 0, focus.Y);
        float length = arm.Length();
        float elevation = Mathf.Asin(arm.Y / length) + pitch;
        var dir = new Vector3(Mathf.Sin(yaw) * Mathf.Cos(elevation), Mathf.Sin(elevation), Mathf.Cos(yaw) * Mathf.Cos(elevation));
        float distance = length * zoom;
        if (yaw != 0 || pitch != 0 || zoom != 1 || focus != Vector2.Zero)
            distance = Mathf.Min(distance, GlassDistance(target, dir) * .965f);
        return new Transform3D(Basis.Identity, target + dir * distance).LookingAt(target, Vector3.Up);
    }

    /// <summary>How far from <paramref name="from"/> along <paramref name="dir"/> the dome's glass is.</summary>
    private float GlassDistance(Vector3 from, Vector3 dir)
    {
        var scale = new Vector3(1 / (RoomRadius * DomeWidth), 1 / RoomRadius, 1 / RoomRadius);
        Vector3 o = from * scale, d = dir * scale;
        float a = d.Dot(d), b = o.Dot(d), c = o.Dot(o) - 1;
        float disc = b * b - a * c;
        return disc <= 0 ? 0 : (-b + Mathf.Sqrt(disc)) / a;
    }

    private Transform3D _normalCamera => ViewOf(_yaw, _pitch, _zoom, _focus);

    public void RestoreCamera()
    {
        Restores++;
        _show = false;
        SetCamera(_normalCamera);
    }

    /// <summary>Wheel: <paramref name="steps"/> &gt; 0 moves in. The ground under the pointer stays under the pointer.</summary>
    public void ZoomCamera(float steps, Vector2 pointer)
    {
        if (_show) return;
        float zoom = Mathf.Clamp(_zoomGoal * (1 - Limits.WheelStep * steps), Limits.NearZoom, 1);
        if (Mathf.IsEqualApprox(zoom, _zoomGoal))
        {
            // Already as near as it goes: more wheel walks the view towards the pointer, so the back
            // row can be brought out from under the top bar.
            var goal = ViewOf(_yawGoal, _pitchGoal, _zoomGoal, _focusGoal);
            if (steps > 0 && zoom < 1 && GroundUnder(pointer, goal) is { } there
                && GroundUnder(Camera.GetViewport().GetVisibleRect().Size * .5f, goal) is { } middle)
            {
                _focusGoal += new Vector2(there.X - middle.X, there.Z - middle.Z) * .25f;
                ClampFocus();
            }
            return;
        }
        var before = GroundUnder(pointer, ViewOf(_yawGoal, _pitchGoal, _zoomGoal, _focusGoal));
        var after = GroundUnder(pointer, ViewOf(_yawGoal, _pitchGoal, zoom, _focusGoal));
        _zoomGoal = zoom;
        if (before is { } b && after is { } a) _focusGoal += new Vector2(b.X - a.X, b.Z - a.Z);
        ClampFocus();
    }

    /// <summary>Left drag by <paramref name="pixels"/>: turn around the field, mostly sideways, a little up and down.</summary>
    public void TurnCamera(Vector2 pixels)
    {
        if (_show) return;
        float step = Mathf.DegToRad(Limits.DragDegreesPerPixel);
        float yaw = Mathf.DegToRad(Limits.YawDegrees);
        _yawGoal = Mathf.Clamp(_yawGoal - pixels.X * step, -yaw, yaw);
        _pitchGoal = Mathf.Clamp(_pitchGoal + pixels.Y * step * .6f, -Mathf.DegToRad(Limits.PitchDownDegrees), Mathf.DegToRad(Limits.PitchUpDegrees));
    }

    /// <summary>Back to the view that shows the whole field (something happened the player has to see). Keeps the angle unless asked.</summary>
    public void RecenterCamera(bool angleToo = false)
    {
        _zoomGoal = 1;
        _focusGoal = Vector2.Zero;
        if (angleToo) _yawGoal = _pitchGoal = 0;
    }

    /// <summary>迭代 9: the title looks a little to one side of the field (at once, both now and as the goal).</summary>
    public void TitleFocus(Vector2 focus)
    {
        _focus = _focusGoal = focus;
        if (!_show) SetCamera(_normalCamera);
    }

    /// <summary>Jump to the default view at once (tests, a new day in the fixed-camera part).</summary>
    public void ResetCamera()
    {
        _yaw = _pitch = _yawGoal = _pitchGoal = 0;
        _zoom = _zoomGoal = 1;
        _focus = _focusGoal = Vector2.Zero;
        if (!_show) SetCamera(_normalCamera);
    }

    // The nearer the camera, the farther from the middle it may look; at the far end it looks at the middle.
    private void ClampFocus()
    {
        float near = Mathf.Clamp((1 - _zoomGoal) / (1 - Limits.NearZoom), 0, 1);
        float reach = GridSize * .5f * near;
        // A little further towards the back, so the back row clears the top bar when near.
        _focusGoal = new Vector2(Mathf.Clamp(_focusGoal.X, -reach, reach), Mathf.Clamp(_focusGoal.Y, -reach - .7f * near, reach));
    }

    private Vector3? GroundUnder(Vector2 screen, Transform3D view)
    {
        var kept = Camera.Transform;
        SetCamera(view);
        Vector3 origin = Camera.ProjectRayOrigin(screen), dir = Camera.ProjectRayNormal(screen);
        SetCamera(kept);
        if (dir.Y > -1e-4f) return null;
        return origin + dir * (-origin.Y / dir.Y);
    }

    public override void _Process(double delta)
    {
        long __probe = PerfProbe.Start();
        try {
        if (Camera == null) return;
        _projDirty = true;
        float k = 1 - Mathf.Exp(-12 * (float)delta);
        _arrive = Mathf.Min(1, _arrive + (float)delta / _arriveSeconds);
        _yaw = Mathf.Lerp(_yaw, _yawGoal, k);
        _pitch = Mathf.Lerp(_pitch, _pitchGoal, k);
        _zoom = Mathf.Lerp(_zoom, _zoomGoal, k);
        _focus = _focus.Lerp(_focusGoal, k);
        if (Mathf.Abs(_yaw - _yawGoal) < 1e-4f) _yaw = _yawGoal;
        if (Mathf.Abs(_pitch - _pitchGoal) < 1e-4f) _pitch = _pitchGoal;
        if (Mathf.Abs(_zoom - _zoomGoal) < 1e-4f) _zoom = _zoomGoal;
        if (_focus.DistanceSquaredTo(_focusGoal) < 1e-8f) _focus = _focusGoal;
        if (!_show) SetCamera(_normalCamera);
            } finally { PerfProbe.Stop("ChamberView _Process", __probe); }
    }

    /// <summary>
    /// Front-to-back order of a cell as this camera sees it, 0 = farthest … GridSize − 1 = nearest
    /// (with the camera straight on this is the cell's row). Plants in front draw over those behind.
    /// </summary>
    public int DepthRow(int slot)
    {
        var toward = Camera.GlobalTransform.Basis.Z;      // from the scene toward the camera
        var flat = new Vector2(toward.X, toward.Z);
        if (flat.LengthSquared() < 1e-6f) return slot / GridSize;
        flat = flat.Normalized();
        var c = CellCenter(slot);
        float half = (GridSize - 1) * .5f * (Mathf.Abs(flat.X) + Mathf.Abs(flat.Y));
        float depth = new Vector2(c.X, c.Z).Dot(flat);
        return half < 1e-4f ? 0 : Mathf.Clamp(Mathf.RoundToInt((depth + half) / (2 * half) * (GridSize - 1)), 0, GridSize - 1);
    }

    public void LookUp(float t)
    {
        _show = true;
        LastStoryShot = Engine.GetProcessFrames();
        var top = _normalCamera.LookingAt(new Vector3(0, RoomRadius, 0), Vector3.Up);
        float weight = Mathf.Clamp(Mathf.Min(t * 3, (1 - t) * 3), 0, 1);
        SetCamera(_normalCamera.InterpolateWith(top, weight));
    }

    /// <summary>追加版 (the ending): the player's own view, and a scripted camera put anywhere (RestoreCamera ends it).</summary>
    public Transform3D NormalCamera => _normalCamera;
    public float DomeRoomRadius => RoomRadius;
    public void StoryCamera(Transform3D camera)
    {
        _show = true;
        LastStoryShot = Engine.GetProcessFrames();
        SetCamera(camera);
    }

    public void PullBack(float t)
    {
        _show = true;
        LastStoryShot = Engine.GetProcessFrames();
        SetCamera(_normalCamera.Translated(new Vector3(0, 3, 4) * t));
    }

    // ---- 窜天竹 / 菩提藤 (BambooRig, 12-07) ----------------------------------------------------

    /// <summary>Frame of the last story shot (LookUp / PullBack); a BambooRig glance gives way to it.</summary>
    public ulong LastStoryShot { get; private set; }
    /// <summary>Counts <see cref="RestoreCamera"/> calls (a new day, a skipped story), so a glance knows it was cut.</summary>
    public int Restores { get; private set; }

    /// <summary>Where the main lamp hangs (above the glass, out of the normal picture).</summary>
    public Vector3 LampPosition { get; private set; } = new(0, 20, -2);

    /// <summary>Height of the dome glass above the floor point <paramref name="p"/> (the flat panels sit a little inside the ellipsoid).</summary>
    public float GlassHeightAt(Vector3 p)
    {
        float r = RoomRadius, x = p.X / (DomeWidth * r), z = p.Z / r;
        float s = 1 - x * x - z * z;
        return s <= 0 ? 0 : r * Mathf.Sqrt(s) * .975f;
    }

    /// <summary>Outward normal of the dome glass at the glass point <paramref name="p"/>.</summary>
    public static Vector3 GlassNormalAt(Vector3 p) => new Vector3(p.X / (DomeWidth * DomeWidth), p.Y, p.Z).Normalized();

    /// <summary>
    /// A scripted glance: from the player's view (pulled back by <paramref name="pullBack"/> as in <see cref="PullBack"/>),
    /// turn toward <paramref name="target"/> by <paramref name="weight"/> (0 = the normal view). <see cref="RestoreCamera"/> ends it.
    /// </summary>
    public void Gaze(Vector3 target, float weight, float pullBack = 0)
    {
        _show = true;
        var from = _normalCamera.Translated(new Vector3(0, 3, 4) * pullBack);
        var look = from.LookingAt(target, Vector3.Up);
        SetCamera(from.InterpolateWith(look, Mathf.Clamp(weight, 0, 1)));
    }

    public Camera3D Camera { get; private set; } = null!;

    private ShaderMaterial _stone = null!, _soil = null!, _glass = null!, _beamMaterial = null!;
    private readonly List<(Vector3 A, Vector3 B)> _struts = new();

    public Vector2 BeamCenter { get; private set; }
    /// <summary>迭代 9: the main beam's long axis on the floor (unit vector).</summary>
    public Vector2 BeamAxis { get; private set; } = Vector2.Right;
    /// <summary>Centres of the auxiliary beams on the floor (for plant shadows).</summary>
    public IEnumerable<Vector2> AuxCenters => _auxCenters.Take(Math.Max(0, _auxCount));
    public Vector3 EntryPoint { get; private set; }

    public void Build(int gridSize)
    {
        GridSize = gridSize;
        // Stone and soil are computed in the shader (12-06), no textures.
        _stone = Material("res://shaders/chamber_floor.gdshader");
        _stone.SetShaderParameter("clip_radius", DomeRadius);
        _stone.SetShaderParameter("clip_xscale", DomeWidth);
        _soil = Material("res://shaders/chamber_floor.gdshader");
        _soil.SetShaderParameter("surface", 1f);
        _glass = Material("res://shaders/chamber_glass.gdshader");
        // 12-10 贴图地面 (interface.photoFloor): the painted soil and concrete; ApplyLook turns them on.
        foreach (var m in new[] { _stone, _soil })
        {
            if (Load("res://art/textures/floor/soil.png") is { } soilTexture) m.SetShaderParameter("soil_photo", soilTexture);
            if (Load("res://art/textures/floor/concrete.png") is { } concreteTexture) m.SetShaderParameter("concrete_photo", concreteTexture);
            if (Load("res://art/textures/floor/wood.png") is { } woodTexture) m.SetShaderParameter("wood_photo", woodTexture);
            if (Load("res://art/textures/floor/metal.png") is { } metalTexture) m.SetShaderParameter("metal_photo", metalTexture);
        }
        if (Load("res://art/textures/glass_droplets.png") is { } glassTexture)
            _glass.SetShaderParameter("droplets", glassTexture);
        _beamMaterial = Material("res://shaders/chamber_beam_volume.gdshader");
        _beamMaterial.RenderPriority = 10;
        _glassGlow = Material("res://shaders/chamber_glow.gdshader");
        _strutMaterial = Material("res://shaders/chamber_strut.gdshader");
        if (Load("res://art/textures/floor/metal.png") is { } strutMetal) _strutMaterial.SetShaderParameter("metal_photo", strutMetal);

        AddChild(new WorldEnvironment
        {
            Environment = _environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = new Color(.012f, .016f, .024f),
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(.42f, .48f, .6f),
                // 12-06 (lookdev): filmic tone and a bloom around the brightest light. 落雪: performance
                // on this development machine does not matter.
                TonemapMode = Godot.Environment.ToneMapper.Filmic,
                GlowEnabled = true,
                GlowIntensity = .9f,
                GlowStrength = 1.1f,
                GlowBloom = .12f,
                GlowHdrThreshold = 1.05f,
                GlowBlendMode = Godot.Environment.GlowBlendModeEnum.Screen,
            }
        });
        Camera = new Camera3D { Name = "Camera", Fov = 50, Near = .05f, Far = 60 };
        AddChild(Camera);
        SetCamera(_normalCamera);

        AddChild(new MeshInstance3D { Name = "Floor", Mesh = BuildFloor() });
        AddChild(new MeshInstance3D { Name = "Glass", Mesh = BuildDome(), MaterialOverride = _glass });
        AddChild(new MeshInstance3D
        {
            Name = "Struts", Mesh = BuildStruts(), MaterialOverride = _strutMaterial
        });
        AddChild(new MeshInstance3D
        {
            Name = "GlassGlow", Mesh = GetNode<MeshInstance3D>("Glass").Mesh, MaterialOverride = _glassGlow,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        AddChild(new MeshInstance3D
        {
            Name = "BaseRing",
            Mesh = new TorusMesh { InnerRadius = DomeRadius - .16f, OuterRadius = DomeRadius + .1f, Rings = 96 },
            Scale = new Vector3(DomeWidth, .45f, 1),
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                AlbedoColor = new Color(.07f, .075f, .085f)
            }
        });
        AddChild(new MeshInstance3D
        {
            Name = "BeamVolume", Mesh = new BoxMesh { Size = new Vector3(60, 60, 60), FlipFaces = false },
            MaterialOverride = _beamMaterial, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        FitEnclosure();
    }

    private void FitEnclosure()
    {
        foreach (string name in new[] { "Glass", "Struts", "GlassGlow" })
            GetNode<MeshInstance3D>(name).Scale = Vector3.One * RoomScale;
        foreach (var m in new[] { _glassGlow, _strutMaterial }) m.SetShaderParameter("room_scale", RoomScale);
        _beamMaterial.SetShaderParameter("dome_radius", RoomRadius);
        _beamMaterial.SetShaderParameter("dome_width", DomeWidth);
        _glass.SetShaderParameter("dome_height", RoomRadius);
        _glass.SetShaderParameter("strut_half", .05f * RoomScale);   // 12-09 钢笔素描: the ink line runs just outside the strut
        GetNode<MeshInstance3D>("BaseRing").Scale = new Vector3(DomeWidth, .45f, 1) * RoomScale;
        _stone.SetShaderParameter("clip_radius", RoomRadius);
        foreach (var material in new[] { _stone, _soil })
        {
            material.SetShaderParameter("grid_size", (float)GridSize);
        }
        _lightMap = null;
        _skyLandings.Clear();
        // 迭代 8: the sunlight shafts go with the landings (they stayed lit when a smaller field came back: the
        // title after day 9, day 1 again after the ending).
        for (int i = 3; i < MaxShafts; i++) SetShaft(i, null);
        BakeFloor();
    }

    // ---- 迭代 5: the floor's noise baked once per field size ------------------------------------
    // chamber_floor computed a dozen noise lookups for every pixel of the floor every frame (about 13 ms on the dev
    // machine's integrated graphics, day 12). The parts that never change (stone grain, moss, cracks, soil clumps)
    // are drawn once into textures here; the shader reads them and only computes light, fog and mist live.
    private int _bakeToken;
    private const float BakeTexelsPerUnit = 110;

    private async void BakeFloor()
    {
        int token = ++_bakeToken;
        foreach (var m in new[] { _stone, _soil }) m.SetShaderParameter("use_baked", false);
        var stoneExtent = new Vector2(RoomRadius * DomeWidth, RoomRadius) + Vector2.One * .05f;
        float soilExtent = GridSize * .5f + .05f;
        var stone = await BakeLayer(0, stoneExtent);
        var soil = await BakeLayer(1, new Vector2(soilExtent, soilExtent));
        if (token != _bakeToken || stone == null || soil == null || !IsInstanceValid(this)) return;
        _stone.SetShaderParameter("baked_stone", stone);
        _stone.SetShaderParameter("stone_extent", stoneExtent);
        _soil.SetShaderParameter("baked_soil", soil);
        _soil.SetShaderParameter("soil_extent", soilExtent);
        foreach (var m in new[] { _stone, _soil }) m.SetShaderParameter("use_baked", true);
        FloorBaked = true;
    }

    /// <summary>True once the floor's noise textures are in use (tests wait for it before measuring).</summary>
    public bool FloorBaked { get; private set; }

    private async Task<ImageTexture?> BakeLayer(int mode, Vector2 extent)
    {
        var size = new Vector2I(
            Math.Min(2048, Mathf.CeilToInt(extent.X * 2 * BakeTexelsPerUnit)),
            Math.Min(2048, Mathf.CeilToInt(extent.Y * 2 * BakeTexelsPerUnit)));
        var material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/chamber_floor_bake.gdshader") };
        material.SetShaderParameter("mode", mode);
        material.SetShaderParameter("extent", extent);
        material.SetShaderParameter("grid_size", (float)GridSize);
        var viewport = new SubViewport
        {
            Size = size, TransparentBg = true, Disable3D = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Once,
        };
        viewport.AddChild(new ColorRect { Size = size, Material = material });
        AddChild(viewport);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var image = viewport.GetTexture().GetImage();
        viewport.QueueFree();
        if (image == null || image.IsEmpty()) return null;
        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }

    public void ResizeField(int size)
    {
        if (GridSize == size) return;
        GridSize = size;
        _auxCount = -1;
        GetNode<MeshInstance3D>("Floor").Mesh = BuildFloor();
        FitEnclosure();
        // A bigger field: keep the player's angle, show all of the new field.
        RecenterCamera();
        _zoom = 1;
        _focus = Vector2.Zero;
        SetCamera(_normalCamera);
    }

    public Vector3 CellCenter(int slot, float y = 0) =>
        new(slot % GridSize - (GridSize - 1) * .5f, y, slot / GridSize - (GridSize - 1) * .5f);

    /// <summary>Screen position of a world point (viewport coordinates).</summary>
    public Vector2 Screen(Vector3 world)
    {
        // 迭代 4: projected in C# from a cached camera (Camera.UnprojectPosition is a call into the engine; the
        // bamboo rig alone made tens of thousands a frame). Same formula as Camera3D::unproject_position.
        if (_projDirty) CacheProjection();
        var local = _camInverse * world;
        var p = _projection * new Vector4(local.X, local.Y, local.Z, 1);
        if (Mathf.IsZeroApprox(p.W)) return new Vector2(float.NaN, float.NaN);
        return new Vector2((p.X / p.W * .5f + .5f) * _screenSize.X, (-p.Y / p.W * .5f + .5f) * _screenSize.Y);
    }

    /// <summary>Camera3D.IsPositionBehind from the cached camera (迭代 4).</summary>
    public bool Behind(Vector3 world)
    {
        if (_projDirty) CacheProjection();
        return _camForward.Dot(world - _camOrigin) < _camNear;
    }

    private bool _projDirty = true;
    private Transform3D _camInverse;
    private Projection _projection;
    private Vector2 _screenSize;
    private Vector3 _camForward, _camOrigin;
    private float _camNear;

    private Transform3D _cameraSet;

    /// <summary>Goes up whenever the camera actually moves (迭代 4: the bamboo rig redraws less often while it stands still).</summary>
    public int CameraVersion { get; private set; }

    private Godot.Environment _environment = null!;

    /// <summary>迭代 4: apply <see cref="GraphicsQuality.Current"/> (beam samples, bloom, dust).</summary>
    public void ApplyQuality()
    {
        _beamMaterial.SetShaderParameter("steps", GraphicsQuality.BeamSteps);
        _beamMaterial.SetShaderParameter("noise_texture", GraphicsQuality.Current != GraphicsQuality.Level.High);
        _beamMaterial.SetShaderParameter("beam_noise", BeamNoise);
        foreach (var dust in _dust)
            if (dust != null) SlowDust(dust);
        foreach (var m in new[] { _stone, _soil }) m.SetShaderParameter("detail", GraphicsQuality.FloorDetail);
        _environment.GlowEnabled = GraphicsQuality.Glow;
        _dustScale = GraphicsQuality.DustScale;
    }

    private float _dustScale = 1;

    /// <summary>
    /// 迭代 5: medium and low move the dust 12 times a second (it drifts a few centimetres a second, the steps do not
    /// show); every update sends all the particles to the graphics card again, about 4 ms a frame on day 12.
    /// </summary>
    private static void SlowDust(CpuParticles3D dust)
    {
        bool slow = GraphicsQuality.Current != GraphicsQuality.Level.High;
        if (dust.FixedFps != (slow ? 12 : 0)) dust.FixedFps = slow ? 12 : 0;
    }

    /// <summary>
    /// 迭代 5: the camera feed's grade (chamber_post: cool shadows, warm highlights; more colour in 破顶期) for the 3D
    /// through the environment's colour correction, when chamber_post does not read the screen (medium, low).
    /// </summary>
    public void SetFeedGrade(bool on, float live)
    {
        // 迭代 10: a 画面方案 other than default always grades the 3D with its own table.
        on |= ChamberLook.Current != ChamberLook.Kind.Default;
        _environment.AdjustmentEnabled = on;
        if (!on) return;
        _environment.AdjustmentColorCorrection = ChamberLook.Current == ChamberLook.Kind.Default ? FeedGradeLut : LookLut(ChamberLook.Current);
        _environment.AdjustmentSaturation = ChamberLook.Current == ChamberLook.Kind.Default ? 1 + .16f * live : 1;
    }

    /// <summary>
    /// 迭代 10: 画面方案 (ChamberLook) for the 3D: the environment, the floor's ambient, the dome's glass, struts and
    /// base ring. Default sets the values the scene was built with.
    /// </summary>
    public void ApplyLook()
    {
        _environment.BackgroundColor = ChamberLook.Background;
        _environment.AmbientLightColor = ChamberLook.Ambient;
        _environment.GlowIntensity = ChamberLook.GlowIntensity;
        // Default puts the shaders' own values back (a nil parameter is the shader's default), so nothing changes.
        bool own = ChamberLook.Current == ChamberLook.Kind.Default;
        Variant Pick(Variant value) => own ? new Variant() : value;
        foreach (var m in new[] { _stone, _soil }) m.SetShaderParameter("ambient", Pick(ChamberLook.FloorAmbient));
        _glass.SetShaderParameter("low_color", Pick(ChamberLook.GlassLow));
        _glass.SetShaderParameter("high_color", Pick(ChamberLook.GlassHigh));
        _glass.SetShaderParameter("warm_amount", Pick(ChamberLook.GlassWarm));
        _glass.SetShaderParameter("sun_amount", ChamberLook.Sunrise);
        _glass.SetShaderParameter("drops", ChamberLook.Drops);
        _glass.SetShaderParameter("glint", ChamberLook.Glint);
        foreach (var m in new[] { _stone, _soil }) m.SetShaderParameter("dawn", ChamberLook.Sunrise);
        _strutMaterial.SetShaderParameter("base_color", Pick(ChamberLook.Strut));
        if (GetNodeOrNull<MeshInstance3D>("BaseRing")?.MaterialOverride is StandardMaterial3D ring) ring.AlbedoColor = ChamberLook.Ring;
        // 12-09 钢笔素描 (interface.sketchFloor): the floor, the soil and the dome drawn in pen; 0 leaves them as they were.
        foreach (var m in new[] { _stone, _soil, _glass, _strutMaterial })
        {
            m.SetShaderParameter("sketch", ChamberLook.Sketch);
            m.SetShaderParameter("paper_color", ChamberLook.SketchPaper);
            m.SetShaderParameter("ink_color", ChamberLook.SketchInk);
        }
        foreach (var m in new[] { _stone, _soil }) m.SetShaderParameter("far_paper", ChamberLook.SketchFar);
        foreach (var m in new[] { _stone, _soil, _strutMaterial }) m.SetShaderParameter("photo", ChamberLook.PhotoOn ? 1f : 0f);   // 12-10 贴图地面
        foreach (var m in new[] { _stone, _soil }) m.SetShaderParameter("rim_metal", ChamberLook.MetalRim ? 1f : 0f);
        DawnVeil.Apply(this);   // 12-07: dawn's dark band and outlined top-bar words (nothing for the other looks)
    }

    private static readonly Dictionary<ChamberLook.Kind, ImageTexture3D> _lookLuts = new();

    /// <summary>迭代 10: ChamberLook.SceneGrade as a 32³ table, like <see cref="FeedGradeLut"/>.</summary>
    private static ImageTexture3D LookLut(ChamberLook.Kind kind)
    {
        if (_lookLuts.TryGetValue(kind, out var cached)) return cached;
        const int n = 32;
        var slices = new Godot.Collections.Array<Image>();
        for (int bz = 0; bz < n; bz++)
        {
            var data = new byte[n * n * 3];
            for (int gy = 0; gy < n; gy++)
            for (int rx = 0; rx < n; rx++)
            {
                var c = ChamberLook.SceneGrade(kind, new Vector3((rx + .5f) / n, (gy + .5f) / n, (bz + .5f) / n));
                int o = (gy * n + rx) * 3;
                data[o] = (byte)Mathf.Clamp(Mathf.RoundToInt(c.X * 255), 0, 255);
                data[o + 1] = (byte)Mathf.Clamp(Mathf.RoundToInt(c.Y * 255), 0, 255);
                data[o + 2] = (byte)Mathf.Clamp(Mathf.RoundToInt(c.Z * 255), 0, 255);
            }
            slices.Add(Image.CreateFromData(n, n, false, Image.Format.Rgb8, data));
        }
        var lut = new ImageTexture3D();
        lut.Create(Image.Format.Rgb8, n, n, n, false, slices);
        _lookLuts[kind] = lut;
        return lut;
    }

    private static ImageTexture3D? _feedGradeLut;

    /// <summary>chamber_post's grade as a 32³ table (texel i holds the grade of (i + 0.5) / 32).</summary>
    private static ImageTexture3D FeedGradeLut
    {
        get
        {
            if (_feedGradeLut != null) return _feedGradeLut;
            const int n = 32;
            static float Smooth(float a, float b, float x) { float t = Mathf.Clamp((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t); }
            var slices = new Godot.Collections.Array<Image>();
            for (int bz = 0; bz < n; bz++)
            {
                var data = new byte[n * n * 3];
                for (int gy = 0; gy < n; gy++)
                for (int rx = 0; rx < n; rx++)
                {
                    var c = new Vector3((rx + .5f) / n, (gy + .5f) / n, (bz + .5f) / n);
                    float lum = c.X * .3f + c.Y * .59f + c.Z * .11f;
                    c = c.Lerp(c * new Vector3(.95f, .99f, 1.06f), 1 - Smooth(0, .35f, lum));
                    c = c.Lerp(c * new Vector3(1.06f, 1, .9f), Smooth(.4f, .9f, lum));
                    int o = (gy * n + rx) * 3;
                    data[o] = (byte)Mathf.Clamp(Mathf.RoundToInt(c.X * 255), 0, 255);
                    data[o + 1] = (byte)Mathf.Clamp(Mathf.RoundToInt(c.Y * 255), 0, 255);
                    data[o + 2] = (byte)Mathf.Clamp(Mathf.RoundToInt(c.Z * 255), 0, 255);
                }
                slices.Add(Image.CreateFromData(n, n, false, Image.Format.Rgb8, data));
            }
            _feedGradeLut = new ImageTexture3D();
            _feedGradeLut.Create(Image.Format.Rgb8, n, n, n, false, slices);
            return _feedGradeLut;
        }
    }

    private static ImageTexture? _beamNoise;

    /// <summary>
    /// 迭代 5: chamber_beam_volume's value noise in a texture, repeating every 64 units (8 texels a unit), for
    /// medium and low quality: one lookup instead of four hashes per sample.
    /// </summary>
    private static ImageTexture BeamNoise
    {
        get
        {
            if (_beamNoise != null) return _beamNoise;
            const int period = 64, texels = 8, size = period * texels;
            static float Hash(float x, float y)
            {
                x = Mathf.PosMod(x, period); y = Mathf.PosMod(y, period);
                float px = x * 123.34f, py = y * 456.21f;
                px -= Mathf.Floor(px); py -= Mathf.Floor(py);
                float d = px * (px + 45.32f) + py * (py + 45.32f);
                px += d; py += d;
                float v = px * py;
                return v - Mathf.Floor(v);
            }
            var data = new byte[size * size];
            for (int ty = 0; ty < size; ty++)
            for (int tx = 0; tx < size; tx++)
            {
                float x = (tx + .5f) / texels, y = (ty + .5f) / texels;
                float ix = Mathf.Floor(x), iy = Mathf.Floor(y), fx = x - ix, fy = y - iy;
                fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
                float a = Mathf.Lerp(Hash(ix, iy), Hash(ix + 1, iy), fx);
                float b = Mathf.Lerp(Hash(ix, iy + 1), Hash(ix + 1, iy + 1), fx);
                data[ty * size + tx] = (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(a, b, fy) * 255), 0, 255);
            }
            return _beamNoise = ImageTexture.CreateFromImage(Image.CreateFromData(size, size, false, Image.Format.L8, data));
        }
    }

    private void SetCamera(Transform3D transform)
    {
        if (transform.IsEqualApprox(_cameraSet)) return;
        _cameraSet = transform;
        Camera.Transform = transform;
        _projDirty = true;
        CameraVersion++;
    }

    private void CacheProjection()
    {
        var t = Camera.GlobalTransform;
        _camInverse = t.AffineInverse();
        _projection = Camera.GetCameraProjection();
        _screenSize = Camera.GetViewport().GetVisibleRect().Size;
        _camForward = -t.Basis.Z;
        _camOrigin = t.Origin;
        _camNear = Camera.Near;
        _projDirty = false;
    }

    /// <summary>The four corners of a pit opening on the plate, back-left first, clockwise.</summary>
    public Vector2[] PitOutline(int slot, float grow = 0)
    {
        var c = CellCenter(slot);
        float h = .5f - PitInset + grow;
        return new[]
        {
            Screen(c + new Vector3(-h, 0, -h)), Screen(c + new Vector3(h, 0, -h)),
            Screen(c + new Vector3(h, 0, h)), Screen(c + new Vector3(-h, 0, h))
        };
    }

    /// <summary>Width in pixels of one cell at the soil of the given slot.</summary>
    public float CellPixels(int slot)
    {
        var c = CellCenter(slot, -PitDepth);
        // Measured across the picture (the camera's own sideways direction), so a turned camera does not
        // make the upright plant pictures narrower than the cells they stand in.
        var right = Camera.GlobalTransform.Basis.X * .5f;
        return Screen(c + right).DistanceTo(Screen(c - right));
    }

    public int SlotAt(Vector2 screen)
    {
        Vector3 origin = Camera.ProjectRayOrigin(screen);
        Vector3 dir = Camera.ProjectRayNormal(screen);
        if (Mathf.Abs(dir.Y) < 1e-5f) return -1;
        float t = -origin.Y / dir.Y;
        if (t <= 0) return -1;
        Vector3 hit = origin + dir * t;
        int col = Mathf.FloorToInt(hit.X + GridSize * .5f);
        int row = Mathf.FloorToInt(hit.Z + GridSize * .5f);
        return col >= 0 && col < GridSize && row >= 0 && row < GridSize ? row * GridSize + col : -1;
    }

    /// <summary>
    /// Place the beam: center of its footprint on the plate (world x, z), the angle of its long
    /// axis around the vertical, and the half extents of the footprint along / across that axis.
    /// </summary>
    public void SetBeam(Vector2 center, float angle, Vector2 half)
    {
        BeamCenter = center;
        BeamHalf = half;
        var axis = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        BeamAxis = axis;
        // The lamp hangs slightly behind the field, so the shaft leans a little toward the camera.
        var lamp = new Vector3(center.X * .45f, LampHeight * RoomScale, center.Y * .45f - 1.4f * RoomScale);
        var floorCenter = new Vector3(center.X, 0, center.Y);
        EntryPoint = DomeEntry(floorCenter, lamp);
        LampPosition = lamp;

        var segments = ShadowSegments(lamp, center);
        foreach (var m in new[] { _stone, _soil })
        {
            m.SetShaderParameter("beam_center", center);
            m.SetShaderParameter("beam_axis", axis);
            m.SetShaderParameter("beam_half", half);
            m.SetShaderParameter("lamp_position", lamp);
            m.SetShaderParameter("shadow_segments", segments);
            m.SetShaderParameter("shadow_count", segments.Length);
        }
        _glass.SetShaderParameter("entry_point", EntryPoint);
        SetShaft(0, new Shaft(center, half + new Vector2(.04f, .04f), axis, lamp.Y, LeanTo(lamp, center), 0, LampColor * 1.75f));
        UpdateEntries();
    }

    public void SetAuxiliaryBeams(IReadOnlyList<OneBeam.Levels.Domain.AuxiliaryLamp> lamps)
    {
        bool changed = _auxCount != lamps.Count;
        for (int i = 0; i < lamps.Count; i++)
        {
            var p = lamps[i].Position;
            float origin = (GridSize - 1) * .5f;
            var center = new Vector2(p.X - origin, p.Y - origin);
            if (_auxCount == lamps.Count && _auxCenters[i] == center) continue;
            changed = true;
            _auxCenters[i] = center;
            var floor = new Vector3(center.X, 0, center.Y);
            var lamp = new Vector3(floor.X * .45f, LampHeight * RoomScale, floor.Z * .45f - 1.4f * RoomScale);
            _auxEntries[i] = DomeEntry(floor, lamp);
            SetShaft(1 + i, new Shaft(center, Vector2.One * .56f, Vector2.Right, lamp.Y, LeanTo(lamp, center), 0, AuxTint[i] * 1.5f));
        }
        if (!changed) return;
        _auxCount = lamps.Count;
        for (int i = lamps.Count; i < 2; i++) SetShaft(1 + i, null);
        foreach (var material in new[] { _stone, _soil })
        {
            material.SetShaderParameter("aux_count", lamps.Count);
            material.SetShaderParameter("aux_centers", _auxCenters);
        }
        UpdateEntries();
    }

    /// <summary>
    /// Which beam the keys move (0 main, 1.. auxiliary), or -1 when none should be marked
    /// (one beam only, or the lamps are fixed). It gets a gold outline on its shaft and pool.
    /// </summary>
    public void SetSelectedBeam(int beam)
    {
        if (_selectedBeam == beam) return;
        _selectedBeam = beam;
        foreach (var m in new[] { _stone, _soil }) m.SetShaderParameter("selected_beam", beam);
        PushShafts();
    }

    /// <summary>
    /// The light on every cell as the rules give it, one texel per cell: R tier (0..1), G under a
    /// broken pane, B lantern light, A fern light. The floor draws all its pools from this.
    /// </summary>
    public void SetLightMap(byte[] rgba)
    {
        var image = Image.CreateFromData(GridSize, GridSize, false, Image.Format.Rgba8, rgba);
        if (_lightMap == null || _lightMap.GetWidth() != GridSize)
        {
            _lightMap = ImageTexture.CreateFromImage(image);
            foreach (var m in new[] { _stone, _soil }) m.SetShaderParameter("light_map", _lightMap);
        }
        else _lightMap.Update(image);
    }

    /// <summary>
    /// Sunlight through broken panes: a crisp white shaft slanting down onto each landing cell.
    /// 12-09（Xingtong 4：新的光不从破损处射入）：each shaft now starts at its own pane's hole — the glass straight above
    /// the column that broke it (<paramref name="landings"/>' Hole, floor x / z) — and runs to its landing, slanted as
    /// the two happen to lie; it used to come in from one fixed sun direction (upper left), wherever the hole was.
    /// A landing without a hole (none given) keeps the old sun direction.
    /// </summary>
    public void SetSkyLight(IReadOnlyList<(Vector2 Landing, Vector2? Hole)> landings)
    {
        var key = landings.SelectMany(l => new[] { l.Landing, l.Hole ?? new Vector2(float.NaN, 0) }).ToList();
        if (key.SequenceEqual(_skyLandings)) return;
        _skyLandings.Clear();
        _skyLandings.AddRange(key);
        _skyEntries.Clear();
        for (int i = 0; i < landings.Count; i++)
        {
            var (landing, hole) = landings[i];
            var floor = new Vector3(landing.X, 0, landing.Y);
            Vector3 entry;
            Vector2 tilt;
            if (hole is { } h)
            {
                entry = new Vector3(h.X, 0, h.Y);
                entry.Y = GlassHeightAt(entry);
                tilt = (new Vector2(entry.X, entry.Z) - landing) / Mathf.Max(entry.Y, .5f);
            }
            else
            {
                entry = DomeEntry(floor, floor + SunDirection * 40 * RoomScale);
                tilt = new Vector2(SunDirection.X, SunDirection.Z) / SunDirection.Y;
            }
            _skyEntries.Add(entry);
            if (3 + i < MaxShafts)
                SetShaft(3 + i, new Shaft(landing, Vector2.One * .41f, Vector2.Right, 0, tilt, 1, SkyColor * 2.6f));
        }
        for (int i = 3 + landings.Count; i < MaxShafts; i++) SetShaft(i, null);
        UpdateEntries();
    }

    /// <summary>Tests: where each sunlight shaft starts on the glass (x, y, z), in landing order.</summary>
    public Vector3[] SkyEntriesForTest() => _skyEntries.ToArray();

    /// <summary>迷雾 areas on the floor: x, z of the centre, radius, amount (announced ≈ 0.35, covering 1).</summary>
    public void SetFog(IReadOnlyList<Vector4> areas)
    {
        var data = new Vector4[4];
        for (int i = 0; i < Math.Min(4, areas.Count); i++) data[i] = areas[i];
        foreach (var m in new[] { _stone, _soil })
        {
            m.SetShaderParameter("fog_areas", data);
            m.SetShaderParameter("fog_count", Math.Min(4, areas.Count));
        }
    }

    /// <summary>黄形挡雾: the cells (floor x, z) of yellow pansies whose cross of five cells keeps the fog out.</summary>
    public void SetFogShields(IReadOnlyList<Vector2> centres)
    {
        var data = new Vector2[8];
        for (int i = 0; i < Math.Min(8, centres.Count); i++) data[i] = centres[i];
        foreach (var m in new[] { _stone, _soil })
        {
            m.SetShaderParameter("shields", data);
            m.SetShaderParameter("shield_count", Math.Min(8, centres.Count));
        }
    }

    private void UpdateEntries()
    {
        var points = new List<Vector3> { EntryPoint };
        var colors = new List<Color> { LampColor with { A = 1.6f } };
        for (int i = 0; i < Math.Max(0, _auxCount); i++)
        {
            points.Add(_auxEntries[i]);
            colors.Add(LampColor with { A = 1.2f });
        }
        foreach (var e in _skyEntries)
        {
            points.Add(e);
            colors.Add(SkyColor with { A = 2.2f });
        }
        int count = Math.Min(points.Count, 6);
        var entries = new Vector3[6];
        var panels = new Vector3[6];
        var tints = new Color[6];
        for (int i = 0; i < count; i++)
        {
            entries[i] = points[i];
            tints[i] = colors[i];
            var local = points[i] / RoomScale;
            panels[i] = _panelCenters.OrderBy(c => c.DistanceSquaredTo(local)).FirstOrDefault();
        }
        foreach (var m in new[] { _glassGlow, _strutMaterial })
        {
            m.SetShaderParameter("entries", entries);
            m.SetShaderParameter("entry_colors", tints);
            m.SetShaderParameter("entry_count", count);
        }
        _glassGlow.SetShaderParameter("entry_panels", panels);
    }

    /// <summary>How far the shaft's centre moves per unit of height toward its lamp.</summary>
    private static Vector2 LeanTo(Vector3 lamp, Vector2 floor) => (new Vector2(lamp.X, lamp.Z) - floor) / lamp.Y;

    // 12-07 (落雪: 不同光束做一些很细小的区分). One kind of lamp light at a glance, told apart on a closer look:
    // the first auxiliary is a touch paler with finer streaks, the second a touch deeper amber with broader
    // ones; the main light is as it was. Lamps that no longer move (day 7 on) stand still: their streaks stop
    // drifting and their dust hangs almost motionless.
    private static readonly Color[] AuxTint = { new(1f, .845f, .6f), new(1f, .755f, .42f) };
    private static readonly float[] StreakGrain = { 1f, 1.45f, .72f };
    private bool _lampsFixed;

    /// <summary>The lamps stay where they are (the player no longer moves them): their light stops drifting.</summary>
    public bool LampsFixed
    {
        get => _lampsFixed;
        set { if (_lampsFixed == value) return; _lampsFixed = value; PushShafts(); }
    }

    /// <summary>Tests: which light shafts are on (0 the lamp, 1–2 auxiliary, 3… sunlight).</summary>
    public string ShaftsForTest() => string.Join(",", System.Linq.Enumerable.Range(0, MaxShafts).Where(i => _shafts[i] != null));

    private void SetShaft(int slot, Shaft? shaft)
    {
        if (_shafts[slot] == shaft) return;
        _shafts[slot] = shaft;
        PushShafts();
    }

    private void PushShafts()
    {
        var beams = new Vector4[MaxShafts];
        var shapes = new Vector4[MaxShafts];
        var tilts = new Vector4[MaxShafts];
        var colors = new Vector4[MaxShafts];
        int count = 0;
        for (int slot = 0; slot < MaxShafts; slot++)
        {
            if (_shafts[slot] is not { } s)
            {
                if (_dust[slot] is { } idle) idle.Emitting = idle.Visible = false;
                continue;
            }
            // Volume brightness: wider shafts spread the same light thinner.
            // Lamp shafts a little thinner than lookdev: this camera sees them all the way up to the glass.
            // Sunlight bright but see-through: its long slant crosses much of the picture.
            float f = .42f * (s.Hard > .5f ? .4f : .85f) / Mathf.Sqrt(s.Half.X * s.Half.Y / .3f);
            beams[count] = new Vector4(s.Center.X, s.Center.Y, s.Half.X, s.Half.Y);
            shapes[count] = new Vector4(s.Axis.X, s.Axis.Y, s.LampY, slot == _selectedBeam && slot < 3 ? 1 : 0);
            bool lampLight = slot < 3;
            tilts[count] = new Vector4(s.Tilt.X, s.Tilt.Y, s.Hard, lampLight ? StreakGrain[slot] : 1);
            // In the air lamp light is deeper amber than on the floor, or the added layers wash out to beige.
            var air = s.Hard > .5f ? s.Color : new Color(s.Color.R, s.Color.G * .88f, s.Color.B * .68f);
            colors[count] = new Vector4(air.R * f, air.G * f, air.B * f, lampLight && _lampsFixed ? 0 : 1);
            count++;
            var dust = _dust[slot] ??= Dust();
            SlowDust(dust);
            dust.Visible = dust.Emitting = true;
            dust.EmissionBoxExtents = new Vector3(s.Half.X * .8f, 1.6f, s.Half.Y * .8f);
            dust.Position = new Vector3(s.Center.X + s.Tilt.X * 1.6f, 1.6f, s.Center.Y + s.Tilt.Y * 1.6f);
            // 迭代 4: only when it changes (setting Amount restarts the particles and reallocates them).
            int amount = Mathf.Max(8, (int)(160 * s.Half.X * s.Half.Y / .3f * _dustScale));
            if (dust.Amount != amount) dust.Amount = amount;
            dust.SpeedScale = lampLight && _lampsFixed ? .25f : 1;
            if (dust.MaterialOverride is StandardMaterial3D m) m.AlbedoColor = new Color(s.Color.R, s.Color.G, s.Color.B) * (s.Hard > .5f ? .7f : 1f);
        }
        _beamMaterial.SetShaderParameter("beam_count", count);
        _beamMaterial.SetShaderParameter("beams", beams);
        _beamMaterial.SetShaderParameter("beam_shape", shapes);
        _beamMaterial.SetShaderParameter("beam_tilt", tilts);
        _beamMaterial.SetShaderParameter("beam_color", colors);
    }

    /// <summary>Dust motes floating in a shaft (lookdev): tiny soft dots, drifting down slowly.</summary>
    private CpuParticles3D Dust()
    {
        var dot = new GradientTexture2D
        {
            Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(.5f, .5f), FillTo = new Vector2(.5f, 0),
            Width = 32, Height = 32,
            Gradient = new Gradient { Colors = new[] { Colors.White, new Color(1, 1, 1, 0) } }
        };
        var material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles,
            VertexColorUseAsAlbedo = true,
            AlbedoTexture = dot,
        };
        var ramp = new Gradient
        {
            Offsets = new[] { 0f, .25f, .7f, 1f },
            Colors = new[] { new Color(1, 1, 1, 0), Colors.White, new Color(1, 1, 1, .8f), new Color(1, 1, 1, 0) }
        };
        var dust = new CpuParticles3D
        {
            Lifetime = 9, Preprocess = 9, EmissionShape = CpuParticles3D.EmissionShapeEnum.Box,
            Gravity = new Vector3(0, -.01f, 0), Direction = new Vector3(.3f, -1, .1f), Spread = 180,
            InitialVelocityMin = .01f, InitialVelocityMax = .05f, ScaleAmountMin = .5f, ScaleAmountMax = 1.6f,
            ColorRamp = ramp, Mesh = new QuadMesh { Size = Vector2.One * .034f * RoomScale },
            MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(dust);
        return dust;
    }

    private Vector3 DomeEntry(Vector3 floorPoint, Vector3 lamp)
    {
        // Solve in the space where the dome is a sphere; t is the same in both spaces.
        var squash = new Vector3(1 / DomeWidth, 1, 1);
        Vector3 p = floorPoint * squash, d = (lamp - floorPoint) * squash;
        float a = d.LengthSquared();
        float b = 2 * p.Dot(d);
        float c = p.LengthSquared() - RoomRadius * RoomRadius;
        float t = (-b + Mathf.Sqrt(Mathf.Max(0, b * b - 4 * a * c))) / (2 * a);
        return floorPoint + (lamp - floorPoint) * t;
    }

    private Vector4[] ShadowSegments(Vector3 lamp, Vector2 center)
    {
        Vector2 OnFloor(Vector3 p)
        {
            float s = lamp.Y / (lamp.Y - p.Y);
            var q = lamp + (p - lamp) * s;
            return new Vector2(q.X, q.Z);
        }
        return _struts
            .Where(s => s.A.Y > .01f || s.B.Y > .01f)
            .Select(s => (A: OnFloor(s.A * RoomScale), B: OnFloor(s.B * RoomScale)))
            .OrderBy(s => Geometry2D.GetClosestPointToSegment(center, s.A, s.B).DistanceTo(center))
            .Take(MaxShadowSegments)
            .Select(s => new Vector4(s.A.X, s.A.Y, s.B.X, s.B.Y))
            .ToArray();
    }

    private ArrayMesh BuildFloor()
    {
        int n = GridSize;
        float half = n * .5f;
        var xs = new List<float> { -RoomRadius, RoomRadius };
        for (int i = 0; i < n; i++)
        {
            xs.Add(i - half + PitInset);
            xs.Add(i + 1 - half - PitInset);
        }
        xs.Sort();
        var stone = new SurfaceTool();
        var soil = new SurfaceTool();
        stone.Begin(Mesh.PrimitiveType.Triangles);
        soil.Begin(Mesh.PrimitiveType.Triangles);

        bool InPit(float x, float z)
        {
            float fx = x + half, fz = z + half;
            if (fx <= 0 || fz <= 0 || fx >= n || fz >= n) return false;
            float lx = fx - Mathf.Floor(fx), lz = fz - Mathf.Floor(fz);
            return lx > PitInset && lx < 1 - PitInset && lz > PitInset && lz < 1 - PitInset;
        }

        for (int i = 0; i + 1 < xs.Count; i++)
        for (int j = 0; j + 1 < xs.Count; j++)
        {
            float x0 = xs[i], x1 = xs[i + 1], z0 = xs[j], z1 = xs[j + 1];
            if (x1 - x0 < 1e-4f || z1 - z0 < 1e-4f || InPit((x0 + x1) * .5f, (z0 + z1) * .5f)) continue;
            Quad(stone, new(x0, 0, z0), new(x1, 0, z0), new(x1, 0, z1), new(x0, 0, z1), Vector3.Up);
        }

        float d = -PitDepth;
        for (int slot = 0; slot < n * n; slot++)
        {
            var c = CellCenter(slot);
            float h = .5f - PitInset;
            float l = c.X - h, r = c.X + h, b = c.Z - h, f = c.Z + h;
            Quad(soil, new(l, d, b), new(r, d, b), new(r, d, f), new(l, d, f), Vector3.Up);
            Quad(stone, new(l, 0, b), new(l, 0, f), new(l, d, f), new(l, d, b), Vector3.Right);
            Quad(stone, new(r, 0, f), new(r, 0, b), new(r, d, b), new(r, d, f), Vector3.Left);
            Quad(stone, new(r, 0, b), new(l, 0, b), new(l, d, b), new(r, d, b), Vector3.Back);
            Quad(stone, new(l, 0, f), new(r, 0, f), new(r, d, f), new(l, d, f), Vector3.Forward);
        }

        var mesh = stone.Commit();
        soil.Commit(mesh);
        mesh.SurfaceSetMaterial(0, _stone);
        mesh.SurfaceSetMaterial(1, _soil);
        return mesh;
    }

    private static void Quad(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal)
    {
        foreach (var v in new[] { a, b, c, a, c, d })
        {
            st.SetNormal(normal);
            st.SetUV(new Vector2(v.X, v.Z));
            st.AddVertex(v);
        }
    }

    private ArrayMesh BuildDome()
    {
        var rings = RingElevations.Select((elevation, k) => Enumerable.Range(0, PanelsPerRing + 1).Select(i =>
        {
            float theta = Mathf.Tau * i / PanelsPerRing + k * Mathf.Pi / PanelsPerRing;
            float phi = Mathf.DegToRad(elevation);
            return new Vector3(DomeWidth * DomeRadius * Mathf.Cos(phi) * Mathf.Cos(theta), DomeRadius * Mathf.Sin(phi),
                DomeRadius * Mathf.Cos(phi) * Mathf.Sin(theta));
        }).ToArray()).ToArray();
        var apex = new Vector3(0, DomeRadius, 0);

        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        var edges = new HashSet<(Vector3I, Vector3I)>();
        void Panel(Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 mid = (a + b + c) / 3;
            Vector3 normal = new Vector3(mid.X / (DomeWidth * DomeWidth), mid.Y, mid.Z).Normalized();
            Vector3 e1 = (b - a).Normalized();
            Vector3 e2 = normal.Cross(e1).Normalized();
            _panelCenters.Add(mid);
            // The panel's centre, for chamber_glow to light the whole panel a beam crosses.
            var code = mid / DomeRadius * .5f + Vector3.One * .5f;
            // 12-09 钢笔素描: UV2 is the corner's barycentric weight, so chamber_glass can ink the panel's edges.
            var corners = new[] { new Vector2(1, 0), new Vector2(0, 1), Vector2.Zero };
            int corner = 0;
            foreach (var v in new[] { a, b, c })
            {
                st.SetUV2(corners[corner++]);
                st.SetColor(new Color(code.X, code.Y, code.Z));
                st.SetNormal(normal);
                st.SetUV(new Vector2((v - a).Dot(e1), (v - a).Dot(e2)) * .55f);
                st.AddVertex(v);
            }
            Edge(a, b); Edge(b, c); Edge(c, a);
        }
        void Edge(Vector3 a, Vector3 b)
        {
            Vector3I ka = (Vector3I)(a * 1000).Round(), kb = (Vector3I)(b * 1000).Round();
            var key = ka < kb ? (ka, kb) : (kb, ka);
            if (edges.Add(key)) _struts.Add((a, b));
        }

        for (int k = 0; k + 1 < rings.Length; k++)
        for (int i = 0; i < PanelsPerRing; i++)
        {
            Panel(rings[k][i], rings[k][i + 1], rings[k + 1][i]);
            Panel(rings[k][i + 1], rings[k + 1][i + 1], rings[k + 1][i]);
        }
        var last = rings[^1];
        for (int i = 0; i < PanelsPerRing; i++)
            Panel(last[i], last[i + 1], apex);
        return st.Commit();
    }

    private ArrayMesh BuildStruts()
    {
        const float width = .05f;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        foreach (var (a, b) in _struts)
        {
            Vector3 along = (b - a).Normalized();
            Vector3 m = (a + b) * .5f;
            Vector3 outward = new Vector3(m.X / (DomeWidth * DomeWidth), m.Y, m.Z).Normalized();
            Vector3 side = along.Cross(outward).Normalized() * width;
            Vector3 lift = outward * width;
            var corners = new[] { side + lift, -side + lift, -side - lift, side - lift };
            for (int i = 0; i < 4; i++)
            {
                Vector3 p = corners[i], q = corners[(i + 1) % 4];
                Quad(st, a + p, b + p, b + q, a + q, (p + q).Normalized());
            }
        }
        return st.Commit();
    }

    private static ShaderMaterial Material(string shader) => new() { Shader = GD.Load<Shader>(shader) };

    private static Texture2D? Load(string path) =>
        ResourceLoader.Exists(path) ? GD.Load<Texture2D>(path) : null;
}
