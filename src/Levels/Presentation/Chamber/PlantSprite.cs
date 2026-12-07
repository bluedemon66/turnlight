using System;
using Godot;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>
/// One plant of any species, drawn as thin horizontal strips of its picture that are bent and
/// stretched along six landmarks (ground, foliage, 62 %, 76 %, 88 % height, top).
/// Ported from 植物动画制作/lantern-grass-motion.html: breathing and stage motions (emerge from
/// the seed, grow, wilt), plus the reverse of wilting for recovery, a short sink into the soil on
/// death and a crossfade from the wilted picture to the remains.
/// The pictures, landmarks and scale come from <see cref="PlantCatalog"/> (art/plants).
/// Breathing runs at normal speed; stage motions run three times faster, as approved.
/// The node's origin is the point where the stem meets the soil; roots are not drawn.
/// </summary>
public partial class PlantSprite : Node2D
{
    public const int Seed = 0, Seedling = 1, Normal = 2, Mother = 3, Wilted = 4, Remains = 5;

    /// <summary>Seeds of every species show at this fraction of a cell width tall (the pictures differ a lot in size).</summary>
    public const float SeedCellFraction = .3f;

    private const float MotionRate = 3;
    private const float EmergeMs = 1520 / MotionRate, GrowMs = 1340 / MotionRate, WiltMs = 2240 / MotionRate;
    private const float DeathMs = 520, SettleMs = 600;
    private const float BreathPeriod = 3.8f, SwayPeriod = 5.1f;
    private const int RowStep = 6;

    // How strongly each picture breathes: seed still, mother a little less, wilted barely, remains not at all.
    private static readonly float[] Breathing = { 0, 1, 1, .88f, .3f, 0 };

    private enum Motion { None, Emerge, Grow, Wilt, Recover, Die, Settle, Frames }

    /// <summary>A drawn frame sequence (sprouting, blooming into the mother, a pansy turning) plays this long.</summary>
    private const float FramesMs = 700, TurnMs = 500, CloseMs = 150, CalmMs = 600;
    private PlantFrames? _frames;
    private double _calmStart = -1e9;

    private PlantSpecies _species = PlantCatalog.Get(PlantCatalog.Default);
    private Vector3[][] Profiles => _species.Profiles;

    /// <summary>Species id from art/plants/plants.json (lantern, sunbloom, …).</summary>
    public string Species
    {
        get => _species.Id;
        set
        {
            var from = _species;
            _species = PlantCatalog.Get(value);
            // A pansy mother turning to its next form plays the drawn frames of that turn.
            if (from.Folder != _species.Folder || from.Id == _species.Id || Index != Mother || _motion == Motion.Die) return;
            if (!from.Id.Contains('_') || !_species.Id.Contains('_')) return;
            string segment = $"turn_{from.Id[(from.Id.IndexOf('_') + 1)..][0]}{_species.Id[(_species.Id.IndexOf('_') + 1)..][0]}";
            if (PlantCatalog.Frames(_species.Folder, segment) is not { } frames) return;
            _frames = frames;
            _motion = Motion.Frames;
            _motionStart = Now;
        }
    }

    public PlantSpecies Kind => _species;

    /// <summary>Screen pixels per source pixel of the pictures.</summary>
    public float PixelScale { get; set; } = .2f;
    /// <summary>Screen height of the seed picture; 0 keeps the old lantern scale (half the plant scale).</summary>
    public float SeedHeight { get; set; }
    /// <summary>Seconds added to the breathing clock so neighbours do not move in step.</summary>
    public float Phase { get; set; }
    /// <summary>A wilted seed has no picture of its own; it just darkens.</summary>
    public bool DarkSeed { get; set; }

    /// <summary>Vertical stretch of the plant picture (a bamboo or vine taller by its nodes).</summary>
    public float Stretch { get; set; } = 1;

    /// <summary>No breathing or sway (remains).</summary>
    public bool Still { get; set; }

    public int Index { get; private set; } = -1;
    public bool Finished { get; private set; }

    private int _previous;
    private Motion _motion;
    private double _motionStart;

    /// <summary>Scale to a cell <paramref name="cellWidth"/> screen pixels wide: plant by the species' cell_px, seed by a fixed share of the cell.</summary>
    public int Nodes { get; set; }
    public int Buds { get; set; }
    public bool AerialRoots { get; set; }

    /// <summary>
    /// 窜天竹 / 菩提藤 (12-07): from the normal stage on, a <see cref="BambooRig"/> child draws the plant from code;
    /// this sprite then only keeps the seed and seedling pictures, the remains, the light and the motions' clock.
    /// </summary>
    public bool Rigged { get; set; }
    /// <summary>Height for the status bar while <see cref="Rigged"/> (set by the rig).</summary>
    public float RiggedHeight { get; set; }
    private bool RigDraws => Rigged && Index >= Normal && Index != Remains;
    public bool RigDrawsBody => RigDraws;
    /// <summary>迭代 3: height of the drawn bamboo above its foot in world units (0 for the vine); for its shadow.</summary>
    public float RigTop { get; set; }
    public float StarveNow => Mathf.Max(_starve, 0);
    public float FogNow => Mathf.Max(_fog, 0);
    /// <summary>0 while alive; 0–1 while sinking into the soil.</summary>
    public float DyingProgress => _motion == Motion.Die ? Progress : 0;

    public void Fit(float cellWidth)
    {
        // cell_px already covers the plant's span (阳光花 is measured over two cells), so no × span here.
        PixelScale = cellWidth * 1.05f / _species.CellPx;
        SeedHeight = cellWidth * SeedCellFraction;
    }

    private Texture2D Art(int index) => _species.Art[index];

    private float SeedScale => SeedHeight > 0
        ? SeedHeight / Art(Seed).GetHeight()
        : PixelScale * .5f * 265f / Art(Seed).GetHeight();

    /// <summary>Height above the soil of the picture at <paramref name="index"/>, in screen pixels.</summary>
    private float BodyHeight(int index) =>
        index == Seed ? _species.SeedOrigin.Y * SeedScale : Profiles[index][0].Y * PixelScale * Stretch;

    public float VisibleHeight(int index)
    {
        if (Rigged && index >= Normal && index != Remains && RiggedHeight > 0) return RiggedHeight;
        float body = BodyHeight(index);
        if (Nodes <= 0 || index < Normal || index == Remains || Species is not ("bamboo" or "bodhi")) return body;
        float stacked = (Species == "bamboo" ? .18f : 0) + Nodes * .13f * .9f + .20f;
        return Mathf.Max(body, body * .65f + SeedHeight / SeedCellFraction * stacked);
    }

    /// <summary>Show a picture; animate the change unless this is the first state or <paramref name="animate"/> is false.</summary>
    public void Show(int index, bool animate)
    {
        if (index == Index && _motion != Motion.Die) return;
        int from = Index;
        Index = index;
        _previous = from;
        if (!animate || from < 0)
        {
            _motion = Motion.None;
            return;
        }
        _frames = from == Seed && index == Seedling ? PlantCatalog.Frames(_species.Folder, "sprout")
            : from == Normal && index == Mother && (_species.Folder == _species.Id || _species.Id.EndsWith("_cyan"))
                ? PlantCatalog.Frames(_species.Folder, "bloom")
            : null;
        _motion = _frames != null ? Motion.Frames
            : index == Remains || from == Remains ? Motion.Settle
            : from == Wilted && index != Seed ? Motion.Recover
            // 迭代 9: a seed has no joints to bend (its profile is empty), so a seed that wilts comes up wilted instead.
            : index == Wilted && from != Seed ? Motion.Wilt
            : from == Seed || index == Seed ? Motion.Emerge
            : Motion.Grow;
        _motionStart = Now;
    }

    public void Die()
    {
        if (_motion == Motion.Die) return;
        _motion = Motion.Die;
        _motionStart = Now;
    }

    // PLANT_SLOW (tests only, tests/capture_final_scenes.gd): the sprite's clock runs at this rate, so the 0.15 s close
    // before a pansy turns can be photographed frame by frame. Unset = 1.
    private static readonly double ClockRate = double.TryParse(OS.GetEnvironment("PLANT_SLOW"), System.Globalization.NumberStyles.Float,
        System.Globalization.CultureInfo.InvariantCulture, out double rate) && rate > 0 ? rate : 1;
    private static double Now => Time.GetTicksMsec() * ClockRate;

    private float Progress => Clamp((float)((Now - _motionStart) / (_motion switch
    {
        Motion.Emerge => EmergeMs,
        Motion.Grow => GrowMs,
        Motion.Die => DeathMs,
        Motion.Settle => SettleMs,
        Motion.Frames => _frames is { First: > 0 } ? CloseMs + TurnMs : FramesMs,
        _ => WiltMs
    })));

    // ---- Light (12-06 画面提升) -------------------------------------------------------

    private static Shader? _litShader;
    private ShaderMaterial? _lit;
    private float _light = -1, _sky, _starve, _fog, _starveTarget, _fogTarget;

    /// <summary>Light on the plant: 0 dark, 0.32 weak, 0.62 normal, 1 strong; <paramref name="sky"/> under a broken pane.
    /// The picture eases to it over about a quarter second (plant_lit.gdshader).</summary>
    public void SetLight(float light, bool sky, float starve = 0, float fog = 0)
    {
        _starveTarget = starve;
        _fogTarget = fog;
        LightTarget = light;
        SkyTarget = sky ? 1 : 0;
        if (_lit != null) return;
        _litShader ??= GD.Load<Shader>("res://shaders/plant_lit.gdshader");
        _lit = new ShaderMaterial { Shader = _litShader };
        Material = _lit;
    }

    private float _turn;
    private string? _turnNext;

    /// <summary>
    /// 三色堇 mother: how far it is toward its next form (0–1) and that form's species id (pansy_yellow …).
    /// The petals take the next form's colour one by one (plant_lit.gdshader, PlantCatalog.PetalOrder).
    /// </summary>
    public void SetTurn(float progress, string? next)
    {
        _turn = next == null ? 0 : Mathf.Clamp(progress, 0, 1);
        _turnNext = next;
    }

    public float LightTarget { get; private set; }
    public float SkyTarget { get; private set; }
    /// <summary>The light the picture shows now (eased toward <see cref="LightTarget"/>).</summary>
    public float LightNow => Mathf.Max(_light, 0);

    private void EaseLight(double delta)
    {
        if (_lit == null) return;
        float k = _light < 0 ? 1 : 1 - Mathf.Exp(-9 * (float)delta);
        _light = _light < 0 ? LightTarget : Lerp(_light, LightTarget, k);
        _sky = Lerp(_sky, SkyTarget, k);
        _lit.SetShaderParameter("lit", _light);
        _lit.SetShaderParameter("sky", _sky);
        _starve = Lerp(_starve, _starveTarget, k);
        _fog = Lerp(_fog, _fogTarget, 1 - Mathf.Exp(-3 * (float)delta));
        _lit.SetShaderParameter("starve", _starve);
        _lit.SetShaderParameter("fog", _fog);
        // 窜天竹's picture is a brighter, more saturated green than the rest of the set.
        _lit.SetShaderParameter("saturation", Species == "bamboo" ? .55f : 1f);
        // Only the mother picture at rest: frames, seeds and the other stages have other shapes.
        bool turning = _turn > .001f && _turnNext != null && Index == Mother && _motion == Motion.None && PlantCatalog.Has(_turnNext);
        _lit.SetShaderParameter("turn_progress", turning ? _turn : 0f);
        if (turning)
        {
            _lit.SetShaderParameter("turn_next", PlantCatalog.Get(_turnNext).Art[Mother]);
            _lit.SetShaderParameter("turn_order", PlantCatalog.PetalOrder);
        }
    }

    private (int, int, int, bool, float, float, bool, bool) _drawnLook;
    private static int _plantCount;
    private readonly int _breathStagger = _plantCount++;

    public override void _Process(double delta)
    {
        long __probe = PerfProbe.Start();
        try {
        EaseLight(delta);
        if (_motion != Motion.None && Progress >= 1)
        {
            if (_motion == Motion.Die)
            {
                Finished = true;
                Visible = false;
            }
            if (_motion == Motion.Frames) _calmStart = Now;
            _motion = Motion.None;
        }
        // 迭代 5 (medium, low): a plant that is only breathing (period 3.8 s, a pixel or two) is redrawn every other
        // frame, the plants taking turns; any change of picture, size or stage motion still redraws at once.
        bool body = BodyMoving;
        _droopNow = Mathf.MoveToward(Lerp(_droopNow, Droop, 1 - Mathf.Exp(-3.5f * (float)delta)), Droop, .05f * (float)delta);
        var look = (Index, Buds, Nodes, AerialRoots, PixelScale, Stretch, Still, RigDraws);
        int every = GraphicsQuality.PlantBreathInterval;
        if (_motion != Motion.None || body || every <= 1 || look != _drawnLook || (Engine.GetProcessFrames() + (ulong)_breathStagger) % (ulong)every == 0)
        {
            _drawnLook = look;
            QueueRedraw();
        }
            } finally { PerfProbe.Stop("植物 _Process", __probe); }
    }

    public override void _Draw()
    {
        long __probe = PerfProbe.Start();
        try {
        if (RigDraws) return;   // BambooRig draws it
        DrawBody();
        if (Finished || Index < Normal || Index == Remains || _motion == Motion.Die) return;
        float stem = BodyHeight(Index);
        float unit = SeedHeight / SeedCellFraction;
        float sway = Still ? 0 : Mathf.Sin((float)(Now / 1000.0) + Phase)*unit*.016f;
        Vector2 tip = new(sway,-stem*.65f);
        if (Nodes > 0 && Species is "bamboo" or "bodhi")
        {
            bool bamboo = Species == "bamboo";
            if (bamboo) tip.Y -= DrawPart("part_bamboo_base", tip, unit*.18f);
            if (!bamboo && AerialRoots) DrawPart("part_bodhi_aerial_root",tip + new Vector2(unit*.09f,unit*.22f),unit*.22f);
            for (int i = 0; i < Nodes; i++) tip.Y -= DrawPart(bamboo ? "part_bamboo_segment" : "part_bodhi_segment",tip,unit*.13f)*.9f;
            DrawPart(bamboo ? "part_bamboo_top" : "part_bodhi_tip",tip,unit*.20f);
        }
        for (int i=0; i<Buds; i++) DrawPart("part_sunbloom_bud", new Vector2(sway+(i-1)*unit*.16f,-stem*.62f),unit*.18f);
            } finally { PerfProbe.Stop("植物 _Draw", __probe); }
    }

    /// <summary>The middle of every bud this plant carries, in canvas (screen) pixels, and the height of a bud.</summary>
    public (Vector2[] Places, float Height) BudPlaces()
    {
        float stem = BodyHeight(Index), unit = SeedHeight / SeedCellFraction;
        var places = new Vector2[Buds];
        for (int i = 0; i < Buds; i++)
            places[i] = GetGlobalTransformWithCanvas() * new Vector2((i - 1) * unit * .16f, -stem * .62f - unit * .09f);
        return (places, unit * .18f);
    }

    // ---- 追加版 拟人化: body language (driven by PlantFace; all of it small, on top of the breathing) ----------
    private float _droopNow, _mournSide;
    private double _hopAt = -1e9, _unfurlAt = -1e9, _nodUntil = -1e9, _mournAt = -1e9;
    private const float HopMs = 300, UnfurlMs = 650, MournMs = 2600;

    /// <summary>In the dark: the head hangs a little and draws in (0–1, eased).</summary>
    public float Droop { get; set; }
    /// <summary>A small spring upward and back (a bud received): 0.3 s.</summary>
    public void Hop() => _hopAt = Now;
    /// <summary>The moment light reaches it: it opens out for a moment.</summary>
    public void Unfurl() => _unfurlAt = Now;
    /// <summary>It nods along while it talks.</summary>
    public void Nod(float seconds) => _nodUntil = Now + seconds * 1000;
    /// <summary>A neighbour died on that side (-1 left, 1 right): the head turns that way, then hangs.</summary>
    public void Mourn(float side) { _mournSide = side; _mournAt = Now; }

    public bool BodyMoving => Mathf.Abs(_droopNow - Droop) > .004f || Now - _hopAt < HopMs || Now - _unfurlAt < UnfurlMs
        || Now < _nodUntil || Now - _mournAt < MournMs;

    /// <summary>How the body language changes a row: taller / wider factors and a sideways lean in source pixels,
    /// all growing toward the top (<paramref name="bend"/> 0 at the root, 1 at the top).</summary>
    private (float Tall, float Wide, float Lean) Body(float bend)
    {
        if (Index < Normal || Index > Mother) return (1, 1, 0);
        float top = bend * bend, tall = 1, wide = 1, lean = 0;
        float droop = _droopNow;
        float mourn = (float)((Now - _mournAt) / MournMs);
        if (mourn is >= 0 and < 1)
        {
            float turn = Smooth(mourn / .18f) * (1 - Smooth((mourn - .45f) / .4f));
            lean += _mournSide * turn * 30 * top;
            droop = Mathf.Max(droop, Smooth((mourn - .2f) / .25f) * (1 - Smooth((mourn - .75f) / .25f)));
        }
        tall *= 1 - .075f * droop * bend;
        wide *= 1 - .05f * droop * top;
        float hop = (float)((Now - _hopAt) / HopMs);
        if (hop is >= 0 and < 1)
        {
            float c = Mathf.Sin(hop * Mathf.Pi);
            tall *= 1 + .085f * c;
            wide *= 1 - .03f * c;
        }
        float unfurl = (float)((Now - _unfurlAt) / UnfurlMs);
        if (unfurl is >= 0 and < 1)
        {
            float c = Mathf.Sin(unfurl * Mathf.Pi) * (1 - unfurl * .5f);
            tall *= 1 + .05f * c * bend;
            wide *= 1 + .06f * c * top;
        }
        if (Now < _nodUntil) tall *= 1 - .04f * (.5f + .5f * Mathf.Sin((float)(Now / 1000.0) * Mathf.Tau * 2.3f)) * top;
        return (tall, wide, lean);
    }

    /// <summary>
    /// 追加版 (PlantFaces): where a point of the resting picture (pixels of the stage's own image) sits now, in this
    /// node's coordinates, with the breathing and the sway on it, and the size of one source pixel. False while the
    /// plant is in a stage motion, is a seed, seedling or remains, or is drawn by a rig — then it has no face.
    /// </summary>
    public bool SourcePoint(Vector2 source, out Vector2 at, out float unit)
    {
        at = default;
        unit = 0;
        if (RigDraws || Finished || !Visible || Index < Normal || Index > Wilted || (_motion != Motion.None && Progress < 1)) return false;
        var joints = Profiles[Index];
        if (joints.Length == 0) return false;
        float seconds = (float)(Now / 1000.0) + Phase, rootY = joints[0].Y;
        var (cx, rise, rowScale) = SampleRow(joints, SpriteRows(Index, null), source.Y);
        float sourceX = SampleRow(joints, SourceRows(Index), source.Y).X;
        float response = Still ? 0 : Breathing[Index] * Smooth((float)((Now - _calmStart) / CalmMs));
        float breath = Mathf.Sin(seconds * Mathf.Tau / BreathPeriod), sway = Mathf.Sin(seconds * Mathf.Tau / SwayPeriod - .72f);
        float bend = Clamp(rise / rootY), wind = bend * bend * response;
        float wobble = wind * (sway * 10 + Mathf.Sin(seconds * 2 - rise / rootY * 2) * 2.1f);
        var body = Body(bend);
        float widen = rowScale * (1 + breath * .012f * wind) * body.Wide;
        unit = PixelScale * widen;
        at = new Vector2((cx + wobble + body.Lean + (source.X - sourceX) * widen) * PixelScale, -rise * (1 + .025f * breath * bend * response) * body.Tall * PixelScale * Stretch);
        return true;
    }

    private float DrawPart(string name, Vector2 foot, float height)
    {
        var texture = PlantCatalog.Piece(name);
        var size = texture.GetSize() * (height / texture.GetHeight());
        DrawTextureRect(texture,new Rect2(foot-new Vector2(size.X*.5f,size.Y),size),false);
        return size.Y;
    }

    private void DrawBody()
    {
        if (Index < 0 || Finished) return;
        float seconds = (float)(Now / 1000.0) + Phase;
        float p = Progress;
        if (_motion == Motion.None || p >= 1)
        {
            Paint(Index, seconds);
            return;
        }
        switch (_motion)
        {
            case Motion.Emerge: PaintEmergence(seconds, p); break;
            case Motion.Grow: PaintGrowth(seconds, p); break;
            case Motion.Wilt: PaintWilt(seconds, _previous, p); break;
            case Motion.Recover: PaintWilt(seconds, Index, 1 - p); break;
            case Motion.Die: PaintDeath(seconds, p); break;
            case Motion.Settle: PaintSettle(seconds, p); break;
            case Motion.Frames: PaintFrames(p); break;
        }
    }

    // ---- Stage motions -------------------------------------------------------------

    private void PaintEmergence(float seconds, float progress)
    {
        float t = _previous == Seed ? progress : 1 - progress;
        int growing = _previous == Seed ? Index : _previous;
        if (t < .42f) DrawSeed(PhaseOf(t, .04f, .42f), Colors.White);
        else Paint(growing, seconds, EmergePose(growing, t), PhaseOf(t, .76f, 1));
    }

    private void PaintGrowth(float seconds, float progress)
    {
        var pose = MorphPose(_previous, Index, progress, false);
        float motion = 1 - .45f * PhaseOf(progress, 0, .22f) * (1 - PhaseOf(progress, .75f, 1));
        float unfolding = (1 - PhaseOf(progress, .20f, .87f)) * .56f;
        if (progress >= .51f) Paint(Index, seconds, pose, motion, unfolding);
        else Paint(_previous, seconds, pose, motion);
    }

    /// <summary>Wilting from <paramref name="healthy"/>; recovery plays it backwards.</summary>
    private void PaintWilt(float seconds, int healthy, float progress)
    {
        var pose = MorphPose(healthy, Wilted, progress, true);
        float motion = 1 - .8f * PhaseOf(progress, 0, .45f);
        if (progress >= .67f)
        {
            Paint(Wilted, seconds, pose, Lerp(motion, 1, PhaseOf(progress, .86f, 1)));
            return;
        }
        float recession = PhaseOf(progress, .08f, .76f) * .64f;
        float dryness = PhaseOf(progress, .10f, .67f);
        Paint(healthy, seconds, pose, motion, recession, Dry(dryness));
    }

    private void PaintDeath(float seconds, float progress)
    {
        int index = Index == Seed ? Seed : Index;
        var tint = Dry(1) * new Color(.75f, .75f, .75f, 1 - PhaseOf(progress, .55f, 1));
        if (index == Seed)
        {
            DrawSeed(PhaseOf(progress, 0, 1), tint);
            return;
        }
        Paint(index, seconds, EmergePose(index, 1 - .85f * PhaseOf(progress, 0, 1)), 0, 0, tint);
    }

    /// <summary>
    /// Drawn frames: the first is the picture the plant had, the last the picture it gets. Each frame holds,
    /// then the next comes in over it and the old one leaves, so the body never turns see-through.
    /// </summary>
    private void PaintFrames(float progress)
    {
        var images = _frames!.Images;
        int first = _frames.First;
        if (first > 0)
        {
            // A pansy turning (植物设计 4.2): the flowers close for 0.15 s (lower, narrower), then the drawn opening.
            float close = CloseMs / (CloseMs + TurnMs);
            if (progress < close)
            {
                float u = PhaseOf(progress / close, 0, 1);
                Frame(images[^1], 1 - PhaseOf(u, .75f, 1), 1 - .14f * u, 1 - .06f * u);
                Frame(images[first], PhaseOf(u, .5f, 1), 1 - .14f * u * (1 - u), 1);
                return;
            }
            progress = (progress - close) / (1 - close);
        }
        float at = first + progress * (images.Length - 1 - first);
        int i = Mathf.Min((int)at, images.Length - 2);
        float t = at - i;
        Frame(images[i], 1 - PhaseOf(t, .55f, 1));
        Frame(images[i + 1], PhaseOf(t, .15f, .7f));
    }

    private void Frame(Texture2D image, float alpha, float wide = 1, float tall = 1)
    {
        if (alpha <= .004f) return;
        float s = PixelScale;
        DrawTextureRect(image, new Rect2(-_frames!.Origin.X * s * wide, -_frames.Origin.Y * s * Stretch * tall,
            image.GetWidth() * s * wide, image.GetHeight() * s * Stretch * tall), false, Colors.White with { A = alpha });
    }

    /// <summary>The wilted picture (or the earlier state) fades out while the remains fade in.</summary>
    private void PaintSettle(float seconds, float progress)
    {
        float t = PhaseOf(progress, 0, 1);
        if (_previous >= 0) Paint(_previous, seconds, null, 1 - t, 0, Colors.White with { A = 1 - t });
        Paint(Index, seconds, null, 1, 0, Colors.White with { A = t });
    }

    private static Color Dry(float dryness) =>
        (Colors.White.Lerp(new Color(.86f, .76f, .6f), dryness * .6f) * (1 - dryness * .23f)) with { A = 1 };

    // ---- Poses --------------------------------------------------------------------

    private Vector3[] MorphPose(int from, int to, float t, bool wilting)
    {
        var first = Profiles[from];
        var last = Profiles[to];
        Vector2[] timing = wilting
            ? new Vector2[] { new(0, 1), new(.20f, .94f), new(.12f, .81f), new(.05f, .72f), new(.02f, .68f), new(0, .65f) }
            : new Vector2[] { new(0, 1), new(.02f, .72f), new(.10f, .82f), new(.17f, .88f), new(.21f, .92f), new(.25f, .96f) };
        float arc = wilting ? PhaseOf(t, .03f, .53f) * (1 - PhaseOf(t, .65f, 1)) : 0;
        float[] lean = { 0, -4, -22, -28, -24, -37 };
        float[] sag = { 0, 2, 10, 9, 3, 3 };
        float[] pinch = { 0, .10f, .20f, .28f, .14f, .08f };
        float unfold = wilting ? 0 : PhaseOf(t, .47f, .77f) * (1 - PhaseOf(t, .77f, 1));
        float rise = 0;
        var pose = new Vector3[first.Length];
        for (int i = 0; i < first.Length; i++)
        {
            float progress = PhaseOf(t, timing[i].X, timing[i].Y);
            if (i > 0)
            {
                float span = Lerp(first[i - 1].Y - first[i].Y, last[i - 1].Y - last[i].Y, progress);
                rise += Mathf.Max(3, span - sag[i] * arc);
            }
            float center = Lerp(first[i].X - first[0].X, last[i].X - last[0].X, progress) + lean[i] * arc;
            float width = Lerp(first[i].Z, last[i].Z, progress) *
                (1 - pinch[i] * arc + (i == 1 ? .05f * unfold : 0));
            pose[i] = new Vector3(center, rise, width);
        }
        return pose;
    }

    private Vector3[] EmergePose(int index, float t)
    {
        var joints = Profiles[index];
        float rootX = joints[0].X;
        float rise = 0;
        var pose = new Vector3[joints.Length];
        float flare = PhaseOf(t, .49f, .79f) * (1 - PhaseOf(t, .79f, 1));
        for (int i = 0; i < joints.Length; i++)
        {
            float delay = i * .075f;
            float open = PhaseOf(t, .10f + delay, .58f + delay);
            if (i > 0) rise += (joints[i - 1].Y - joints[i].Y) * Lerp(.18f, 1, open);
            pose[i] = new Vector3((joints[i].X - rootX) * Lerp(.15f, 1, open) + Mathf.Sin(i) * flare * 4, rise,
                joints[i].Z * Lerp(.35f, 1, open) * (1 + (i == 1 ? .06f * flare : 0)));
        }
        return pose;
    }

    // ---- Drawing ------------------------------------------------------------------

    private void DrawSeed(float amount, Color tint)
    {
        var image = Art(Seed);
        float s = SeedScale;
        var origin = _species.SeedOrigin;
        float sink = .16f * image.GetHeight() * amount, widen = 1 + .08f * amount, shorten = 1 - .26f * amount;
        float w = image.GetWidth() * s * widen, h = image.GetHeight() * s * shorten;
        float x = -origin.X * s * widen, top = (sink - origin.Y * shorten) * s;
        float visible = Mathf.Min(h, -top);   // only the part above the soil line
        if (visible <= 0) return;
        if (DarkSeed) tint *= new Color(.55f, .55f, .6f);
        DrawTextureRectRegion(image, new Rect2(x, top, w, visible),
            new Rect2(0, 0, image.GetWidth(), image.GetHeight() * visible / h), tint);
    }

    private void Paint(int index, float seconds) => Paint(index, seconds, null, 1);

    private void Paint(int index, float seconds, Vector3[]? pose, float motion, float branchFold = 0, Color? tint = null)
    {
        var color = tint ?? Colors.White;
        if (index == Seed)
        {
            DrawSeed(0, color);
            return;
        }
        var image = Art(index);
        var joints = Profiles[index];
        var mapped = SpriteRows(index, pose);
        var source = SourceRows(index);
        float rootY = joints[0].Y;
        float width = image.GetWidth(), height = image.GetHeight();
        // After drawn frames the breathing eases back in, so the still picture does not jump.
        float response = Still ? 0 : Breathing[index] * motion * Smooth((float)((Now - _calmStart) / CalmMs));
        float breath = Mathf.Sin(seconds * Mathf.Tau / BreathPeriod);
        float sway = Mathf.Sin(seconds * Mathf.Tau / SwayPeriod - .72f);
        float s = PixelScale;

        // Screen geometry of one source row: left edge, width of one source pixel, y.
        (float Left, float Unit, float Y, float Fold) Row(float row)
        {
            var (cx, rise, rowScale) = SampleRow(joints, mapped, row);
            float sourceX = SampleRow(joints, source, row).X;
            float bend = Clamp(rise / rootY);
            float wind = bend * bend * response;
            float wobble = wind * (sway * 10 + Mathf.Sin(seconds * 2 - rise / rootY * 2) * 2.1f);
            var body = pose == null ? Body(bend) : (Tall: 1f, Wide: 1f, Lean: 0f);   // 追加版 拟人化: only the resting picture
            float widen = rowScale * (1 + breath * .012f * wind) * body.Wide;
            float y = -rise * (1 + .025f * breath * bend * response) * body.Tall * s * Stretch;
            float fold = index == Mother && _species.SideFold ? branchFold * Smooth((rootY - row) / 145) : 0;
            return ((cx + wobble + body.Lean - sourceX * widen) * s, s * widen, y, fold);
        }

        const float outer = 160;   // the mother's side lanterns live in the outer 160 columns
        var top = Row(0);
        // 迭代 4: at medium / low quality a strip is about GraphicsQuality.PlantStripPixels screen pixels tall instead of
        // 6 source rows (often under one screen pixel); every strip is one command for the renderer to go through.
        int step = RowStep;
        if (GraphicsQuality.PlantStripPixels > 0 && s * Stretch > 1e-4f)
            step = Mathf.Clamp(Mathf.RoundToInt(GraphicsQuality.PlantStripPixels / (s * Stretch)), RowStep, 48);
        for (int r = 0; r < rootY; r += step)
        {
            float end = Mathf.Min(r + step, rootY);
            var bottom = Row(end);
            float v0 = r / height, v1 = end / height;
            if (index == Mother && _species.SideFold && (top.Fold > .005f || bottom.Fold > .005f))
            {
                // Side lanterns draw inward towards the main stem.
                float[] Columns((float Left, float Unit, float Y, float Fold) g)
                {
                    float inner = outer * g.Unit, outerW = inner * (1 - g.Fold);
                    float right = g.Left + (width - outer) * g.Unit;
                    return new[] { g.Left + inner - outerW, g.Left + inner, right, right + outerW };
                }
                var a = Columns(top);
                var b = Columns(bottom);
                float[] u = { 0, outer / width, (width - outer) / width, 1 };
                for (int k = 0; k < 3; k++)
                    Strip(image, a[k], a[k + 1], top.Y, b[k], b[k + 1], bottom.Y, u[k], u[k + 1], v0, v1, color);
            }
            else
            {
                Strip(image, top.Left, top.Left + width * top.Unit, top.Y,
                    bottom.Left, bottom.Left + width * bottom.Unit, bottom.Y, 0, 1, v0, v1, color);
            }
            top = bottom;
        }
    }

    private void Strip(Texture2D image, float topLeft, float topRight, float topY,
        float bottomLeft, float bottomRight, float bottomY, float u0, float u1, float v0, float v1, Color color)
    {
        if (bottomY - topY < .01f && topY - bottomY < .01f) return;
        DrawPrimitive(
            new[] { new Vector2(topLeft, topY), new Vector2(topRight, topY), new Vector2(bottomRight, bottomY), new Vector2(bottomLeft, bottomY) },
            new[] { color, color, color, color },
            new[] { new Vector2(u0, v0), new Vector2(u1, v0), new Vector2(u1, v1), new Vector2(u0, v1) },
            image);
    }

    private Vector3[] SpriteRows(int index, Vector3[]? pose)
    {
        var joints = Profiles[index];
        float rootX = joints[0].X, rootY = joints[0].Y;
        var rows = new Vector3[joints.Length];
        for (int i = 0; i < joints.Length; i++)
            rows[i] = pose == null
                ? new Vector3(joints[i].X - rootX, rootY - joints[i].Y, 1)
                : new Vector3(pose[i].X, pose[i].Y, i == 0 ? 1 : Mathf.Clamp(pose[i].Z / joints[i].Z, .26f, 3));
        return rows;
    }

    private Vector3[] SourceRows(int index)
    {
        var joints = Profiles[index];
        float rootY = joints[0].Y;
        var rows = new Vector3[joints.Length];
        for (int i = 0; i < joints.Length; i++) rows[i] = new Vector3(joints[i].X, rootY - joints[i].Y, 1);
        return rows;
    }

    /// <summary>Center x, height above ground and width scale at a source row.</summary>
    private static (float X, float Rise, float Width) SampleRow(Vector3[] joints, Vector3[] mapped, float row)
    {
        int last = mapped.Length - 1;
        if (row >= joints[0].Y) return (mapped[0].X, joints[0].Y - row, 1);
        if (row <= joints[last].Y)
            return (mapped[last].X, mapped[last].Y + (joints[last].Y - row) * Mathf.Min(mapped[last].Z, 1), mapped[last].Z);
        int i = 1;
        while (row < joints[i].Y) i++;
        float weight = (joints[i - 1].Y - row) / (joints[i - 1].Y - joints[i].Y);
        return (Lerp(mapped[i - 1].X, mapped[i].X, weight), Lerp(mapped[i - 1].Y, mapped[i].Y, weight),
            Lerp(mapped[i - 1].Z, mapped[i].Z, weight));
    }

    private static float Clamp(float t) => Mathf.Clamp(t, 0, 1);
    private static float Smooth(float t) { t = Clamp(t); return t * t * (3 - 2 * t); }
    private static float PhaseOf(float t, float from, float to) => Smooth((t - from) / (to - from));
    private static float Lerp(float a, float b, float t) => a + (b - a) * t;
}
