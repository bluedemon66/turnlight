using System;
using System.Collections.Generic;
using Godot;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>
/// 窜天竹 and the 菩提藤 on it, drawn from code (12-07 重做). The plant is built in the chamber's 3D space
/// (a vertical stalk standing on its cell, up to the dome glass) and projected onto the screen every frame,
/// so it follows the player's camera, reaches the real glass and may run out of the picture.
///
/// Bamboo: one internode per node of the rules. A bamboo under a pane grows nodes as long as glass height / the
/// pane's nodes, so the node that breaks the pane is the one that touches the glass; elsewhere (实验期) nodes are
/// glass height / <see cref="ExperimentNodes"/>. Each new node shoots up with an overshoot, the stalk whips, the
/// node below opens its fan of leaves and every leaf shakes. Between nodes the sheathed tip swells with the growth.
/// In the last node under a pane the glass cracks; when the pane breaks the tip punches through, the glass bursts
/// into shards, a ragged hole stays, and the camera glances up (not for the last pane: the story looks up then).
/// The column keeps its hole, a crown above the glass, ringed nodes, leaves and lit / shaded sides.
///
/// Vine: a helix winding up the stalk, its length continuous with the climb (nodes + growth toward the next),
/// thick and woody behind, thin and searching at the tip, leaves (菩提叶: heart with a drip tip) unfolding as the
/// tip passes, tendrils curling. Past the top of the column it climbs the crown, then reaches through the air for
/// the lamp and coils round it. <see cref="EndingGaze"/> and <see cref="EndingPull"/> drive the ending shots.
///
/// The rig is a child of the bamboo's <see cref="PlantSprite"/>; the sprite keeps the seed / seedling pictures,
/// the remains, the light and the death motion, and stops drawing its body while the rig draws.
/// </summary>
public partial class BambooRig : Node2D
{
    /// <summary>Bamboo not under a pane: a node is this share of the glass height (so 4 nodes stay in the picture).</summary>
    public const float ExperimentNodes = 14f;
    private const float StalkRadius = .085f, ColumnRadius = .115f;
    private const float JointSeconds = .62f, UnfurlSeconds = .95f, EmergeSeconds = .55f, BreakSeconds = 3.6f;
    private const float VineWidth = .06f, VineTurnsPerNode = 1.1f;
    /// <summary>迭代 3: the vine's stem is at least this many pixels across, its leaves at least <see cref="VineLeafMinPixels"/> long.</summary>
    private const float VineMinPixels = 3.2f, VineLeafMinPixels = 16f;
    /// <summary>迭代 3: how far above the glass (along its light) the lamp hangs.</summary>
    private const float LampAboveGlass = 1.15f;
    /// <summary>迭代 3: the camera this near the culm (horizontally, world units) starts / ends thinning it out.</summary>
    private const float NearFadeFrom = 1.3f, NearFadeTo = .45f;
    private float _nearFade = 1;

    public ChamberView View = null!;
    public PlantSprite Host = null!;

    // ---- Rules, every sync ------------------------------------------------------------------
    private Vector3 _foot;
    private int _nodes, _paneNodes;
    private float _fill, _phase;
    private bool _column, _wilted, _lastPane, _ready;

    // ---- Motion -------------------------------------------------------------------------------
    private float _jointFrom, _jointTo;
    private double _jointAt = -1e9, _shakeAt = -1e9, _bornAt = -1e9, _breakAt = -1e9;
    private readonly double[] _nodeBorn = new double[32];
    private int _lastIndex = -1;
    private float _wiltNow, _strainNow;
    private bool _glancing;
    private int _glanceRestores;
    private Vector3 _breakPoint;

    private struct Shard { public Vector3 P, V; public float Angle, Spin, Size; }
    private readonly List<Shard> _shards = new();

    // ---- Vine ---------------------------------------------------------------------------------
    private PlantSprite? _vine;
    private float _climb, _climbShown, _vineAlpha;
    private int _vineCap;
    private bool _vineWilted, _vineGone;
    private double _reachedAt = -1e9;
    private float _endingGaze = -1, _endingPull;

    /// <summary>The break show is playing (the day's result waits for it). Not for the last pane: its story holds the result itself.</summary>
    public bool Busy => !_lastPane && Now - _breakAt < BreakSeconds;
    public bool HasVine => _vine != null && !_vineGone;
    public bool VineReached { get; private set; }

    private static double Now => Time.GetTicksMsec() / 1000.0;

    public BambooRig()
    {
        Array.Fill(_nodeBorn, -1e9);
        ZAsRelative = true;
        // 迭代 3: the painted surfaces come from one atlas (BambooPaint.Atlas), sampled smoothly.
        TextureFilter = TextureFilterEnum.Linear;
    }

    /// <summary>
    /// The bamboo as the rules have it: <paramref name="fill"/> 0–1 toward the next node; <paramref name="paneNodes"/>
    /// the nodes that reach the glass (0 when not under a pane); <paramref name="lastPane"/> when every pane is broken.
    /// </summary>
    public void Sync(Vector3 foot, int nodes, float fill, int paneNodes, bool column, bool wilted, bool lastPane, float phase, bool fresh)
    {
        double now = Now;
        _foot = foot;
        _fill = fill;
        _paneNodes = paneNodes;
        _wilted = wilted;
        _lastPane = lastPane;
        _phase = phase;
        if (fresh || !_ready || nodes < _nodes)
        {
            _ready = true;
            _nodes = nodes;
            _jointTo = _jointFrom = nodes;
            _jointAt = -1e9;
            _column = column;
            _wiltNow = wilted ? 1 : 0;
            return;
        }
        if (nodes > _nodes)
        {
            _jointFrom = ShownNodes(now);
            _jointTo = nodes;
            _jointAt = now;
            for (int k = _nodes; k <= nodes && k < _nodeBorn.Length; k++) _nodeBorn[k] = now;
            _shakeAt = now;
            _nodes = nodes;
        }
        if (column && !_column) StartBreak(now);
        _column = column;
    }

    /// <summary>The vine on this bamboo: <paramref name="climb"/> in nodes (whole nodes + growth toward the next), up to <paramref name="cap"/>.</summary>
    public void SetVine(PlantSprite vine, float climb, int cap, bool wilted, bool reached, bool fresh)
    {
        bool first = _vine != vine || _vineGone;
        _vine = vine;
        _vineGone = false;
        _climb = Mathf.Clamp(climb, 0, cap);
        _vineCap = Math.Max(cap, 1);
        _vineWilted = wilted;
        if (first && (fresh || _climbShown <= 0)) { _climbShown = fresh ? _climb : 0; _vineAlpha = 1; }
        if (reached && !VineReached) _reachedAt = Now;
        VineReached = reached;
    }

    public void ClearVine()
    {
        if (_vine == null) return;
        _vineGone = true;
        VineReached = false;
    }

    // ---- 追加版 拟人化: where the faces sit (PlantFace reads these; nothing here draws) -------------
    private Vector2 _faceStalk, _faceVine;
    private float _faceStalkWidth, _faceVineWidth;
    private bool _faceStalkOk, _faceVineOk;

    public bool IsColumn => _column;
    public bool IsWilted => _wilted;
    public bool VineIsWilted => _vineWilted;
    /// <summary>A pane is breaking right now (every plant looks up).</summary>
    public bool Breaking => Now - _breakAt < BreakSeconds;

    /// <summary>The middle of the face in the host's drawing space and the width it may take: on the stalk (the second
    /// internode from the ground) or on the vine's searching tip. False when that part is not drawn.</summary>
    public bool FaceAnchor(bool vine, out Vector2 at, out float width)
    {
        at = vine ? _faceVine : _faceStalk;
        width = vine ? _faceVineWidth : _faceStalkWidth;
        if (!(vine ? _faceVineOk && HasVine : _faceStalkOk) || !Ok(at) || !float.IsFinite(width)) return false;
        if (ShaderSway && float.IsFinite(_topPixelsPerUnit))
        {
            // The same sideways move bamboo_rig.gdshader gives the vertices at this height.
            float k = Mathf.Clamp((_footScreenY - at.Y) / Mathf.Max(_footScreenY - _topScreenY, 1), 0, 1.3f);
            at.X += SwayAt(Now) * _topPixelsPerUnit * Mathf.Pow(k, 1.6f);
        }
        return true;
    }

    // ---- 追加版: the ending where the lamp really comes down (ChamberGame.Ending.cs) ----------------
    private float _endingDrop = -1, _endingSwing;

    /// <summary>The lamp on its way down: <paramref name="drop"/> 0 = where it hangs above the glass, 0.45 = at the
    /// column's crown, 1 = hanging inside the chamber beside the column; <paramref name="swing"/> tilts it (radians).
    /// A negative drop gives the lamp back to the rules' picture.</summary>
    public void EndingLamp(float drop, float swing)
    {
        _endingDrop = drop;
        _endingSwing = drop < 0 ? 0 : swing;
        _endingPull = drop < 0 ? 0 : Mathf.Max(drop, .001f);   // keeps the rig redrawing every frame
        QueueRedraw();
    }

    public Vector3 LampWorld => LampPoint();
    public Vector3 CrownWorld => Axis(ColumnTop(Height()) + .2f);
    public Vector3 FootWorld => _foot;

    // ---- Ending shots ---------------------------------------------------------------------------

    /// <summary>藤缠住了灯: the camera follows the vine up to the lamp (t 0–1 over the story step).</summary>
    public void EndingGaze(float t)
    {
        _endingGaze = t;
        View.Gaze(GazeTarget(), Smooth(Mathf.Clamp(t / .4f, 0, 1)));
    }

    /// <summary>灯被拉了下来: the vine pulls the lamp down toward the broken pane while the camera eases back and pulls away.</summary>
    public void EndingPull(float t)
    {
        _endingPull = Smooth(Mathf.Clamp(t / .8f, 0, 1));
        View.Gaze(GazeTarget(), 1 - Smooth(t), t * .5f);
    }

    public string DebugText => $"target {GazeTarget()} lamp {LampPoint()} entry {View.EntryPoint} lampPos {View.LampPosition} foot {_foot} top {_topY} gaze {_endingGaze} climb {_climbShown}/{_vineCap}";

    private Vector3 GazeTarget()
    {
        var crown = Axis(ColumnTop(Height()) + .2f);
        return crown.Lerp(LampPoint(), .55f);
    }

    // ---- Shape helpers ------------------------------------------------------------------------

    private float ShownNodes(double now)
    {
        float t = (float)((now - _jointAt) / JointSeconds);
        return t >= 1 ? _jointTo : _jointFrom + (_jointTo - _jointFrom) * EaseOutBack(Mathf.Clamp(t, 0, 1), 2.2f);
    }

    private float GlassY => View.GlassHeightAt(_foot);
    private float Height() => Mathf.Max(.5f, GlassY - _foot.Y);
    private float NodeLength(float g) => g / (_column ? Math.Max(1, _nodes) : _paneNodes > 0 ? _paneNodes : ExperimentNodes);
    private float ColumnTop(float g) => g;
    private float Radius(float y, float g) =>
        (_column ? ColumnRadius : StalkRadius) * (1 - .24f * Mathf.Clamp(y / g, 0, 1.2f)) * (1 + .3f * Mathf.Exp(-y / .1f));

    private Vector3 _right = Vector3.Right, _toward = Vector3.Back;
    private float _sway, _jolt, _lean, _emerge = 1, _sink;
    private float _topY;

    private Vector3 Axis(float y)
    {
        float k = _topY > 0 ? Mathf.Clamp(y / _topY, 0, 1.3f) : 0;
        float bend = _sway * Mathf.Pow(k, 1.6f) + _jolt * k * k + _lean * k * k;
        return _foot + Vector3.Up * (y * _emerge * (1 - _sink)) + _right * bend;
    }

    /// <summary>
    /// World → this node's drawing space. 迭代 3: a point behind the camera comes back as NaN and every shape using it
    /// is skipped (with the camera pushed in among the plants, a leaf behind it used to unproject mirrored and huge
    /// and cover the whole picture in flat green: the 「竹柱像一块平板」 of 12-07).
    /// </summary>
    private Vector2 S(Vector3 world) =>
        View.Behind(world) ? new Vector2(float.NaN, float.NaN) : View.Screen(world) - _hostPos;

    // 迭代 4: the host's position read once a frame, not per projected point (Host.Position calls into the engine).
    private Vector2 _hostPos;

    private static bool Ok(Vector2 a) => float.IsFinite(a.X) && float.IsFinite(a.Y);

    // 迭代 3: lines are drawn as strips of quads with a one-pixel feathered fringe instead of DrawPolyline / DrawLine.
    // Measured on the dev machine (day 12, a column with the vine at the lamp): an antialiased DrawPolyline cost about
    // 0.27 ms a call and the rig made ~1500 of them a frame; DrawPrimitive quads cost about 2 µs.
    private void Poly(Vector2[] points, Color color, float width, bool antialiased) => Strip(points, color, width, width);

    private void Line(Vector2 a, Vector2 b, Color color, float width, bool antialiased) => Strip(new[] { a, b }, color, width, width);

    /// <summary>A line from <paramref name="points"/>, <paramref name="w0"/> wide at the start to <paramref name="w1"/> at the end, soft-edged.</summary>
    private void Strip(Vector2[] points, Color color, float w0, float w1)
    {
        int n = points.Length;
        if (n < 2) return;
        foreach (var p in points) if (!Ok(p)) return;
        // 迭代 5: four vertices per point shared by the neighbouring quads (fringe, core, core, fringe) instead of
        // twelve per segment; the same triangles, a third of the vertices to hand to the renderer.
        var clear = color with { A = 0 };
        var white = BambooPaint.WhiteUv;
        int b = _bp.Count;
        for (int i = 0; i < n; i++)
        {
            var dir = points[Math.Min(i + 1, n - 1)] - points[Math.Max(i - 1, 0)];
            if (dir.LengthSquared() < 1e-6f) dir = Vector2.Down;
            var nrm = new Vector2(-dir.Y, dir.X).Normalized();
            // Thin lines keep their core at least half a pixel wide and let the fringe carry the rest.
            float w = Mathf.Max(Mathf.Lerp(w0, w1, i / (n - 1f)) - 1, .5f) * .5f;
            var left = points[i] + nrm * w;
            var right = points[i] - nrm * w;
            Vert(left + nrm, clear, white); Vert(left, color, white); Vert(right, color, white); Vert(right - nrm, clear, white);
        }
        for (int i = 0; i + 1 < n; i++)
        {
            int a = b + i * 4, c = a + 4;
            Indices(a + 1, c + 1, c + 2, a + 2);   // core
            Indices(a, c, c + 1, a + 1);           // left fringe
            Indices(a + 2, c + 2, c + 3, a + 3);   // right fringe
        }
    }

    private void Indices(int a, int b, int c, int d)
    {
        _bi.Add(a); _bi.Add(b); _bi.Add(c); _bi.Add(a); _bi.Add(c); _bi.Add(d);
    }

    private void Circle(Vector2 c, float radius, Color color)
    {
        if (!Ok(c) || !float.IsFinite(radius) || radius <= 0) return;
        int n = Mathf.Clamp((int)(radius * .8f) + 8, 8, 32);
        var prev = c + new Vector2(radius, 0);
        for (int k = 1; k <= n; k++)
        {
            float a = Mathf.Tau * k / n;
            var next = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius;
            Tri(c, prev, next, color, color, color);
            prev = next;
        }
    }

    private float PixelsPerUnit(Vector3 at) => S(at + _right * .5f).DistanceTo(S(at - _right * .5f));

    private Vector3 LampPoint()
    {
        var entry = View.EntryPoint;
        var dir = (View.LampPosition - entry).Normalized();
        // 迭代 3: the lamp hangs just above the glass where its light comes in, so the vine can creep to it over the pane.
        var lamp = entry + dir * (BambooPaint.On ? LampAboveGlass : 2.4f * Height() / 7.5f + 1.2f);
        var crown = Axis(ColumnTop(Height()) + NodeLength(Height()) * .4f);
        if (_endingDrop >= 0)
        {
            // 追加版: down to the crown, then through the broken pane to hang inside, beside the column.
            var top = crown + Vector3.Up * .45f;
            var hang = _foot + Vector3.Up * (Height() * .56f) + new Vector3(.5f, 0, .32f);
            return _endingDrop < .45f ? lamp.Lerp(top, _endingDrop / .45f) : top.Lerp(hang, (_endingDrop - .45f) / .55f);
        }
        return lamp.Lerp(crown + Vector3.Up * .5f, _endingPull * .85f);
    }

    // ---- Frame --------------------------------------------------------------------------------

    public override void _Process(double delta)
    {
        long __probe = PerfProbe.Start();
        try {
        _hostPos = Host.Position;
        double now = Now;
        float dt = (float)delta;
        _wiltNow = Mathf.Lerp(_wiltNow, _wilted ? 1 : 0, 1 - Mathf.Exp(-3 * dt));
        _climbShown = Mathf.Lerp(_climbShown, _climb, 1 - Mathf.Exp(-4 * dt));
        if (Mathf.Abs(_climbShown - _climb) < .002f) _climbShown = _climb;
        _vineAlpha = Mathf.MoveToward(_vineAlpha, _vineGone ? 0 : 1, dt * 2);
        if (_vineGone && _vineAlpha <= 0) _vine = null;
        if (_vine != null && !IsInstanceValid(_vine)) _vine = null;

        int index = Host.Index;
        bool draws = index >= PlantSprite.Normal && index != PlantSprite.Remains;
        if (draws && _lastIndex is PlantSprite.Seed or PlantSprite.Seedling) _bornAt = now;
        _lastIndex = index;

        // The break show: shards fall, the camera glances up and back.
        for (int i = _shards.Count - 1; i >= 0; i--)
        {
            var s = _shards[i];
            s.V += Vector3.Down * 7.5f * dt;
            s.P += s.V * dt;
            s.Angle += s.Spin * dt;
            _shards[i] = s;
            if (s.P.Y < -.1f || now - _breakAt > 3) _shards.RemoveAt(i);
        }
        // Someone else took the camera (a story shot, a new day, a restart): give way without restoring.
        if (_glancing && (View.Restores != _glanceRestores || Engine.GetProcessFrames() - View.LastStoryShot < 3)) _glancing = false;
        if (_glancing)
        {
            float t = (float)(now - _breakAt);
            float w = t < .75f ? Smooth(t / .75f) : t < 2.5f ? 1 : 1 - Smooth((t - 2.5f) / (BreakSeconds - 2.6f));
            if (t >= BreakSeconds - .05f) { _glancing = false; View.RestoreCamera(); }
            else View.Gaze(_breakPoint + Vector3.Down * .9f, w * .92f);
        }
        if (NeedsRedraw(now, index)) QueueRedraw();
        UpdateSwayShader(now);
            } finally { PerfProbe.Stop("竹藤 _Process", __probe); }
    }

    // 迭代 4: while nothing moves but the slow sway (camera still, no growth, break, climb or fade under way), the shapes
    // are rebuilt only every GraphicsQuality.RigInterval frames, the rigs taking turns; the canvas keeps the last drawing.
    private static int _rigCount;
    private readonly int _stagger = _rigCount++;
    private int _drawnCamera = -1, _drawnIndex = -1;
    private Vector2 _drawnHost = new(float.NaN, float.NaN);
    private float _drawnLight = -1;

    private float SwayAt(double now)
    {
        float t = (float)now + _phase * 3.1f;
        return Mathf.Sin(t * .83f) * .022f * (_column ? .35f : 1) + Mathf.Sin(t * 1.9f + 1.3f) * .006f;
    }

    /// <summary>迭代 5: medium and low sway the rig in bamboo_rig.gdshader instead of rebuilding its shapes.</summary>
    private static bool ShaderSway => GraphicsQuality.RigInterval > 1;
    private float _footScreenY, _topScreenY = -100, _topPixelsPerUnit;
    private ShaderMaterial? _rigMaterial;

    private void UpdateSwayShader(double now)
    {
        if (_rigMaterial == null)
        {
            _rigShader ??= GD.Load<Shader>("res://shaders/bamboo_rig.gdshader");
            Material = _rigMaterial = new ShaderMaterial { Shader = _rigShader };
        }
        _rigMaterial.SetShaderParameter("foot_y", _footScreenY);
        _rigMaterial.SetShaderParameter("top_y", _topScreenY);
        _rigMaterial.SetShaderParameter("sway_px", ShaderSway && float.IsFinite(_topPixelsPerUnit) ? SwayAt(now) * _topPixelsPerUnit : 0f);
    }

    private static Shader? _rigShader;

    private bool NeedsRedraw(double now, int index)
    {
        int interval = GraphicsQuality.RigInterval;
        if (interval <= 1) return true;
        bool still = View.CameraVersion == _drawnCamera && index == _drawnIndex && _hostPos == _drawnHost
            && Mathf.Abs(Host.LightNow - _drawnLight) < .02f
            && now - _jointAt > 2.2 && now - _bornAt > EmergeSeconds + .2 && now - _breakAt > BreakSeconds + .3
            && _shards.Count == 0 && !_glancing && _climbShown == _climb
            && (_vineAlpha <= 0 || _vineAlpha >= 1) && Mathf.Abs(_wiltNow - (_wilted ? 1 : 0)) < .01f
            && Host.DyingProgress <= 0 && _endingPull <= 0;
        ulong frame = Engine.GetProcessFrames() + (ulong)_stagger;
        if (!ShaderSway) return !still || frame % (ulong)interval == 0;
        // 迭代 5: the sway is in the shader now; standing still, only the leaves' slight flutter needs a rebuild.
        if (still) return frame % (ulong)GraphicsQuality.RigStillInterval == 0;
        // The slow changes (the vine creeping up, wilting, the vine fading) every RigSlowInterval frames; a moving camera
        // and the quick shows (a new node, the break, sprouting, dying, the ending) every frame.
        bool slowOnly = View.CameraVersion == _drawnCamera && index == _drawnIndex && _hostPos == _drawnHost
            && now - _jointAt > 2.2 && now - _bornAt > EmergeSeconds + .2 && now - _breakAt > BreakSeconds + .3
            && _shards.Count == 0 && !_glancing && Host.DyingProgress <= 0 && _endingPull <= 0;
        return !slowOnly || frame % (ulong)GraphicsQuality.RigSlowInterval == 0;
    }

    private void StartBreak(double now)
    {
        _breakAt = now;
        float g = Height();
        _breakPoint = new Vector3(_foot.X, GlassY, _foot.Z);
        var n = ChamberView.GlassNormalAt(_breakPoint);
        var (t1, t2) = Tangents(n);
        var random = new Random((int)(_foot.X * 1000 + _foot.Z * 37));
        for (int i = 0; i < 46; i++)
        {
            float a = (float)(random.NextDouble() * Mathf.Tau), r = (float)random.NextDouble() * .55f;
            var offset = (t1 * Mathf.Cos(a) + t2 * Mathf.Sin(a)) * r;
            bool inward = random.NextDouble() < .6;
            var v = (inward ? -n * (float)(.4 + random.NextDouble() * 1.4) : n * (float)(1 + random.NextDouble() * 2.6))
                + (t1 * Mathf.Cos(a) + t2 * Mathf.Sin(a)) * (float)(.6 + random.NextDouble() * 1.8);
            _shards.Add(new Shard
            {
                P = _breakPoint + offset, V = v, Angle = (float)(random.NextDouble() * Mathf.Tau),
                Spin = (float)(random.NextDouble() * 14 - 7), Size = (float)(.04 + random.NextDouble() * .11) * (g / 8f + .4f)
            });
        }
        _glancing = !_lastPane && View.CameraFree;
        _glanceRestores = View.Restores;
    }

    private static (Vector3, Vector3) Tangents(Vector3 n)
    {
        var t1 = n.Cross(Mathf.Abs(n.Y) > .9f ? Vector3.Right : Vector3.Up).Normalized();
        return (t1, n.Cross(t1).Normalized());
    }

    // ---- Drawing ------------------------------------------------------------------------------

    private readonly List<(float Facing, Action Draw)> _back = new(), _front = new();

    public override void _Draw()
    {
        long __probe = PerfProbe.Start();
        try {
        _hostPos = Host.Position;
        int index = Host.Index;
        _drawnCamera = View.CameraVersion;
        _drawnIndex = index;
        _drawnLight = Host.LightNow;
        _drawnHost = _hostPos;
        if (index < PlantSprite.Normal || index == PlantSprite.Remains || !Host.Visible) return;
        double now = Now;
        var cam = View.Camera.GlobalTransform.Basis;
        _right = new Vector3(cam.X.X, 0, cam.X.Z).Normalized();
        _toward = new Vector3(cam.Z.X, 0, cam.Z.Z).Normalized();
        if (_right.LengthSquared() < .5f) _right = Vector3.Right;
        if (_toward.LengthSquared() < .5f) _toward = Vector3.Back;

        float g = Height(), node = NodeLength(g);
        float shown = ShownNodes(now);
        float since = (float)(now - _jointAt);
        _emerge = EaseOutBack(Mathf.Clamp((float)((now - _bornAt) / EmergeSeconds), 0, 1), 1.6f);
        _sink = Host.DyingProgress;
        float fade = 1 - _sink;
        bool lastNode = !_column && _paneNodes > 0 && _nodes == _paneNodes - 1;
        float tip = _column ? 0 : lastNode ? node * Mathf.Lerp(.3f, .97f, _fill) : node * .5f * (.55f + .45f * _fill);
        _topY = _column ? ColumnTop(g) + node * .95f : shown * node + tip;
        float t = (float)now + _phase * 3.1f;
        // 迭代 5: with the shader sway (medium, low) the shapes are built upright and bamboo_rig.gdshader moves them.
        _sway = ShaderSway ? 0 : SwayAt(now);
        _jolt = since < 1.6f ? .07f * Mathf.Exp(-since * 3.2f) * Mathf.Sin(since * 17) : 0;
        _lean = _wiltNow * .22f * Mathf.Min(1, _topY / 2f);
        // Cracks in the last node under a pane (玻璃开始吃力).
        float strain = lastNode ? Smooth(Mathf.Clamp((_fill - .35f) / .65f, 0, 1)) : 0;
        _strainNow = Mathf.Lerp(_strainNow, strain, .08f);

        // 迭代 3: with the camera pushed in right beside the culm it would fill the picture as a flat board; like the
        // foliage near the lens in most 3D games, the plant thins out instead (NearFadeFrom … NearFadeTo units).
        _nearFade = 1;
        if (BambooPaint.On)
        {
            var eye = View.Camera.GlobalPosition;
            float dx = eye.X - _foot.X, dz = eye.Z - _foot.Z;
            float d = Mathf.Sqrt(dx * dx + dz * dz);
            if (eye.Y > _foot.Y - .5f && eye.Y < _foot.Y + _topY + 1)
                _nearFade = Mathf.Lerp(.18f, 1, Smooth((d - NearFadeTo) / (NearFadeFrom - NearFadeTo)));
        }
        fade *= _nearFade;
        var env = new Env(Host, fade);
        Host.RigTop = _topY;
        Host.RiggedHeight = Mathf.Min(S(Axis(_topY)).DistanceTo(Vector2.Zero) + 6, Host.SeedHeight / PlantSprite.SeedCellFraction * 1.3f);
        _footScreenY = S(Axis(0)).Y;
        _topScreenY = S(Axis(_topY)).Y;
        _topPixelsPerUnit = PixelsPerUnit(Axis(_topY));

        // Glass: cracks (straining), the hole (broken), the burst.
        _noSway = true;
        if (_column) DrawHole(g, now);
        else if (_strainNow > .01f) DrawCracks(new Vector3(_foot.X, GlassY, _foot.Z), _strainNow, 1.15f);
        _noSway = false;

        // 追加版 拟人化: the stalk's face sits in the middle of the second internode from the ground.
        {
            float fy = Mathf.Min(Mathf.Min(node * 1.5f, g * .24f), _topY * .7f);
            var fp = Axis(fy);
            _faceStalk = S(fp);
            _faceStalkWidth = Radius(fy, g) * 2 * PixelsPerUnit(fp);
            _faceStalkOk = _topY > node * .9f && _nearFade > .6f && _sink < .05f;
            _faceVineOk = false;
        }
        _back.Clear();
        _front.Clear();
        long q = PerfProbe.Start();
        CollectLeaves(g, node, shown, now, env);
        CollectVine(g, node, now);
        PerfProbe.Stop("  竹:collect", q); q = PerfProbe.Start();

        _back.Sort((a, b) => a.Facing.CompareTo(b.Facing));
        foreach (var (_, draw) in _back) draw();
        PerfProbe.Stop("  竹:back", q); q = PerfProbe.Start();
        DrawStalk(g, node, shown, tip, env);
        PerfProbe.Stop("  竹:stalk", q); q = PerfProbe.Start();
        _front.Sort((a, b) => a.Facing.CompareTo(b.Facing));
        foreach (var (_, draw) in _front) draw();
        PerfProbe.Stop("  竹:front", q); PerfProbe.Count("竹藤 _Draw 次数x100", 100); q = PerfProbe.Start();

        _noSway = true;
        if (HasVine || _vineAlpha > 0) DrawLamp(g, now);
        DrawBurst(now);
        _noSway = false;
        PerfProbe.Stop("  竹:lamp+burst", q); q = PerfProbe.Start();
        Flush();
        UpdateSwayShader(now);
        PerfProbe.Stop("  竹:flush", q);
            } finally { PerfProbe.Stop("竹藤 _Draw", __probe); }
    }

    /// <summary>The light on a part of the plant: the host's light, the sky, wilting, fog (as plant_lit does for pictures).</summary>
    private readonly struct Env
    {
        public readonly float Lit, Sky, Starve, Fog, Alpha;
        public Env(PlantSprite host, float alpha)
        {
            Lit = host.LightNow; Sky = host.SkyTarget; Starve = host.StarveNow; Fog = host.FogNow; Alpha = alpha * host.Modulate.A;
        }
        public Env(PlantSprite host, float alpha, float starve) : this(host, alpha) => Starve = starve;

        public Color Apply(Color c, float height = 0)
        {
            // 12-07 观感把关: out of the light the stalk was nearly the colour of the dark floor (.62); a little
            // brighter and a breath of the room's blue, so its outline still reads.
            float bright = Mathf.Lerp(.76f, 1.02f, Lit) + .12f * height * Lit;
            c = new Color(c.R * bright + .012f * (1 - Lit), c.G * bright + .018f * (1 - Lit), c.B * bright + .03f * (1 - Lit));
            float cool = (1 - Lit) * .35f;
            c = c.Lerp(new Color(c.R * .78f, c.G * .9f, c.B * 1.25f + .02f), cool);
            if (Lit > 0) c = c.Lerp(new Color(c.R * 1.12f + .02f, c.G * 1.02f, c.B * .82f), Lit * .35f);   // the lamp is warm
            float luma = c.R * .3f + c.G * .55f + c.B * .15f;
            c = c.Lerp(new Color(luma * 1.15f, luma, luma * .62f), Starve * .75f).Darkened(Starve * .22f);
            c = c.Lerp(new Color(.52f, .5f, .6f), Fog * .32f);
            c = c.Lerp(new Color(c.R * 1.1f + .06f, c.G * 1.1f + .06f, c.B * 1.1f + .07f), Sky * .35f);
            return new Color(c.R, c.G, c.B, Alpha);
        }
    }

    // Palette (muted, to sit with the dark stone and the pictures through plant_lit).
    private static readonly Color StalkShade = new(.04f, .10f, .08f), StalkMid = new(.18f, .38f, .26f), StalkLit = new(.52f, .72f, .42f);
    private static readonly Color ColumnShade = new(.09f, .11f, .06f), ColumnMid = new(.38f, .45f, .22f), ColumnLit = new(.88f, .82f, .50f);
    private static readonly Color Ink = new(.03f, .05f, .05f);
    private static readonly Color SheathShade = new(.22f, .16f, .10f), SheathMid = new(.52f, .43f, .28f), SheathLit = new(.82f, .70f, .48f);
    private static readonly Color LeafShade = new(.06f, .15f, .09f), LeafMid = new(.20f, .42f, .22f), LeafLit = new(.55f, .74f, .36f);
    private static readonly Color VineShade = new(.14f, .06f, .04f), VineMid = new(.46f, .22f, .13f), VineLit = new(.86f, .52f, .30f);
    private static readonly Color VineLeafShade = new(.05f, .17f, .07f), VineLeafMid = new(.22f, .50f, .18f), VineLeafLit = new(.60f, .86f, .32f);

    private static Color Cylinder(Color shade, Color mid, Color lit, float u)
    {
        // Light from the upper left toward the camera; u −1 left edge … 1 right edge.
        float nz = Mathf.Sqrt(Mathf.Max(0, 1 - u * u));
        float d = Mathf.Clamp(-.62f * u + .78f * nz, 0, 1);
        var c = d < .5f ? shade.Lerp(mid, d * 2) : mid.Lerp(lit, (d - .5f) * 2);
        if (u > .82f) c = c.Darkened((u - .82f) * 1.6f);
        return c;
    }

    private static readonly float[] Across = { -1f, -.9f, -.72f, -.5f, -.26f, 0f, .26f, .5f, .72f, .9f, 1f };
    private static readonly float[] AcrossLean = { -1f, -.72f, -.26f, .26f, .72f, 1f };
    private static readonly Vector2[] NoUv = new Vector2[4];

    // 迭代 3: every shape of the rig goes into one triangle array, handed to the renderer once per frame (Flush).
    // Drawn one by one (DrawPrimitive / DrawPolyline) a column with the vine cost ~0.5 s a frame on the dev machine's
    // integrated graphics; as one array it is a few milliseconds. Order is kept, so the painter's order still holds.
    private readonly List<Vector2> _bp = new(4096), _bt = new(4096);
    private readonly List<Color> _bc = new(4096);
    private readonly List<int> _bi = new(8192);

    private void Vert(Vector2 p, Color c, Vector2 uv) { _bp.Add(p); _bc.Add(c); _bt.Add(_noSway ? uv + new Vector2(2, 0) : uv); }

    /// <summary>迭代 5: while true, what is drawn does not sway with the stalk (bamboo_rig.gdshader leaves UV.x > 1.5 alone).</summary>
    private bool _noSway;

    private void Flush()
    {
        PerfProbe.Count("  竹:顶点数", _bp.Count);
        if (_bi.Count > 0)
            RenderingServer.CanvasItemAddTriangleArray(GetCanvasItem(), _bi.ToArray(), _bp.ToArray(), _bc.ToArray(), _bt.ToArray(),
                texture: BambooPaint.Atlas.GetRid());
        _bp.Clear(); _bc.Clear(); _bt.Clear(); _bi.Clear();
    }

    private void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color ca, Color cb, Color cc, Color cd)
    {
        if (!Ok(a) || !Ok(b) || !Ok(c) || !Ok(d)) return;
        var w = BambooPaint.WhiteUv;
        int i = _bp.Count;
        Vert(a, ca, w); Vert(b, cb, w); Vert(c, cc, w); Vert(d, cd, w);
        _bi.Add(i); _bi.Add(i + 1); _bi.Add(i + 2); _bi.Add(i); _bi.Add(i + 2); _bi.Add(i + 3);
    }

    private void Tri(Vector2 a, Vector2 b, Vector2 c, Color ca, Color cb, Color cc)
    {
        if (!Ok(a) || !Ok(b) || !Ok(c)) return;
        var w = BambooPaint.WhiteUv;
        int i = _bp.Count;
        Vert(a, ca, w); Vert(b, cb, w); Vert(c, cc, w);
        _bi.Add(i); _bi.Add(i + 1); _bi.Add(i + 2);
    }

    /// <summary>A quad with a painted surface (迭代 3); plain when <see cref="BambooPaint.On"/> is off.</summary>
    private void QuadT(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color ca, Color cb, Color cc, Color cd,
        Vector2 ta, Vector2 tb, Vector2 tc, Vector2 td, Rect2 region)
    {
        if (!BambooPaint.On) { Quad(a, b, c, d, ca, cb, cc, cd); return; }
        if (!Ok(a) || !Ok(b) || !Ok(c) || !Ok(d)) return;
        // The pictures are a little darker than white on average: lift the colours to keep the old brightness.
        const float lift = 1.1f;
        // Into the picture's place in the atlas, half a texel in from its edges.
        Vector2 A(Vector2 t) => new Vector2(
            region.Position.X + .5f + Mathf.Clamp(t.X, 0, 1) * (region.Size.X - 1),
            region.Position.Y + .5f + Mathf.Clamp(t.Y, 0, region == BambooPaint.BarkRegion ? 1.99f : 1) * (region == BambooPaint.BarkRegion ? region.Size.Y * .5f : region.Size.Y - 1))
            / BambooPaint.AtlasSize;
        int i = _bp.Count;
        Vert(a, Lift(ca, lift), A(ta)); Vert(b, Lift(cb, lift), A(tb)); Vert(c, Lift(cc, lift), A(tc)); Vert(d, Lift(cd, lift), A(td));
        _bi.Add(i); _bi.Add(i + 1); _bi.Add(i + 2); _bi.Add(i); _bi.Add(i + 2); _bi.Add(i + 3);
    }

    private static Color Lift(Color c, float k) => new(c.R * k, c.G * k, c.B * k, c.A);

    private static bool AllOk(Vector2[] points)
    {
        foreach (var p in points) if (!Ok(p)) return false;
        return true;
    }

    /// <summary>迭代 5: one vertex of a painted surface, as <see cref="QuadT"/> makes them (only with <see cref="BambooPaint.On"/>).</summary>
    private void VertT(Vector2 p, Color c, Vector2 t, Rect2 region)
    {
        var uv = new Vector2(
            region.Position.X + .5f + Mathf.Clamp(t.X, 0, 1) * (region.Size.X - 1),
            region.Position.Y + .5f + Mathf.Clamp(t.Y, 0, region == BambooPaint.BarkRegion ? 1.99f : 1) * (region == BambooPaint.BarkRegion ? region.Size.Y * .5f : region.Size.Y - 1))
            / BambooPaint.AtlasSize;
        Vert(p, Lift(c, 1.1f), uv);
    }

    /// <summary>Across the culm by angle, so the grain crowds toward the edges as on a round stalk.</summary>
    private static float CulmU(float u) => Mathf.Asin(Mathf.Clamp(u, -1, 1)) / Mathf.Pi + .5f;

    /// <summary>An ink line whose width runs from <paramref name="w0"/> to <paramref name="w1"/> along it (brush pressure).</summary>
    private void InkLine(Vector2[] points, Color color, float w0, float w1)
    {
        if (!BambooPaint.On) { Strip(points, color, (w0 + w1) * .5f, (w0 + w1) * .5f); return; }
        Strip(points, color, w0, w1);
    }

    /// <summary>A point on the front of the stalk: u −1 (left edge) … 1 (right edge), on the side facing the camera.</summary>
    private Vector3 Surface(float y, float u, float r) =>
        Axis(y) + _right * (u * r) + _toward * (Mathf.Sqrt(Mathf.Max(0, 1 - u * u)) * r);

    private void DrawStalk(float g, float node, float shown, float tip, Env env)
    {
        bool column = _column;
        // A new column ripens from green to the old gold over a few seconds.
        float ripe = column ? Smooth(Mathf.Clamp((float)(Now - _breakAt - .8f) / 3f, 0, 1)) : 0;
        Color shade = StalkShade.Lerp(ColumnShade, ripe), mid = StalkMid.Lerp(ColumnMid, ripe), lit = StalkLit.Lerp(ColumnLit, ripe);
        float body = column ? _topY - node * .05f : shown * node;
        // Rows: the nodes themselves and a few in between, so the sway bends smoothly.
        // 迭代 5 (medium, low): a culm under 26 pixels across on screen gets 6 columns and 2 rows per internode
        // instead of 11 and 4 (each column was under 2.5 pixels wide); the same outline and shading, a third of the work.
        float basePx = S(Surface(0, -1, Radius(0, g))).DistanceTo(S(Surface(0, 1, Radius(0, g))));
        bool lean = ShaderSway && float.IsFinite(basePx) && basePx < 26;
        var across = lean ? AcrossLean : Across;
        int perNode = lean ? 2 : 4;
        var rows = new List<float> { 0 };
        int segments = Mathf.CeilToInt(body / node - .001f);
        for (int k = 0; k < segments; k++)
        {
            float y0 = k * node, y1 = Mathf.Min((k + 1) * node, body);
            for (int r = 1; r <= perNode; r++) rows.Add(Mathf.Lerp(y0, y1, r / (float)perNode));
        }
        if (body <= 0) rows.Add(.001f);
        int m = across.Length;
        var grid = new Vector2[rows.Count, m];
        for (int i = 0; i < rows.Count; i++)
        {
            float r = Radius(rows[i], g);
            for (int j = 0; j < m; j++) grid[i, j] = S(Surface(rows[i], across[j], r));
        }
        for (int i = 0; i + 1 < rows.Count; i++)
        {
            float h0 = rows[i] / g, h1 = rows[i + 1] / g;
            // Each internode is a little darker toward its lower node, lighter just under the next (as real culms read).
            float f0 = InternodeShade(rows[i], node), f1 = InternodeShade(rows[i + 1], node);
            // 迭代 3: the painted culm, one picture per internode; each internode turned a little so they differ.
            int seg = Mathf.FloorToInt((rows[i] + rows[i + 1]) * .5f / node);
            float v0 = (rows[i] - seg * node) / node, v1 = (rows[i + 1] - seg * node) / node;
            float turn = Hash(seg * 17 + (int)(_phase * 100)) * .5f;
            for (int j = 0; j + 1 < m; j++)
            {
                float u0 = across[j], u1 = across[j + 1];
                float x0 = CulmU(u0) * .5f + turn, x1 = CulmU(u1) * .5f + turn;
                QuadT(grid[i, j], grid[i, j + 1], grid[i + 1, j + 1], grid[i + 1, j],
                    env.Apply(Cylinder(shade, mid, lit, u0).Darkened(f0), h0), env.Apply(Cylinder(shade, mid, lit, u1).Darkened(f0), h0),
                    env.Apply(Cylinder(shade, mid, lit, u1).Darkened(f1), h1), env.Apply(Cylinder(shade, mid, lit, u0).Darkened(f1), h1),
                    new Vector2(x0, v0), new Vector2(x1, v0), new Vector2(x1, v1), new Vector2(x0, v1), BambooPaint.CulmRegion);
            }
        }
        // A glossy highlight down the lit side, and fine fibres.
        var gloss = env.Apply(lit.Lightened(.35f), .5f) with { A = .55f * env.Alpha };
        var fibre = env.Apply(shade) with { A = .35f * env.Alpha };
        if (BambooPaint.On)
        {
            // 迭代 3: a soft sheen band instead of hard lines (the grain is in the picture now), and a faint
            // reflected light just inside the shaded edge so the culm turns away instead of ending flat.
            foreach (var (uc, half, alpha, color) in new[] { (-.48f, .16f, .32f, lit.Lightened(.45f)), (.9f, .06f, .14f, mid.Lightened(.2f)) })
                for (int i = 0; i + 1 < rows.Count; i++)
                {
                    float r0 = Radius(rows[i], g), r1 = Radius(rows[i + 1], g);
                    var core = env.Apply(color, .5f) with { A = alpha * env.Alpha };
                    var clear = core with { A = 0 };
                    var a0 = S(Surface(rows[i], uc - half, r0)); var b0 = S(Surface(rows[i], uc, r0)); var c0 = S(Surface(rows[i], uc + half, r0));
                    var a1 = S(Surface(rows[i + 1], uc - half, r1)); var b1 = S(Surface(rows[i + 1], uc, r1)); var c1 = S(Surface(rows[i + 1], uc + half, r1));
                    Quad(a0, b0, b1, a1, clear, core, core, clear);
                    Quad(b0, c0, c1, b1, core, clear, clear, core);
                }
        }
        else foreach (var (u, color, width) in new[] { (-.5f, gloss, 1.6f), (-.15f, fibre, 1f), (.3f, fibre, 1f) })
        {
            var line = new Vector2[rows.Count];
            for (int i = 0; i < rows.Count; i++) line[i] = S(Surface(rows[i], u, Radius(rows[i], g)));
            if (line.Length > 1) Poly(line, color, width, true);
        }
        // Ink edges.
        var ink = Ink with { A = .6f * env.Alpha };
        var left = new Vector2[rows.Count];
        var right = new Vector2[rows.Count];
        for (int i = 0; i < rows.Count; i++) { left[i] = grid[i, 0]; right[i] = grid[i, m - 1]; }
        if (rows.Count > 1)
        {
            // 迭代 3: the ink grows with the culm on screen (a hairline on a culm filling the picture read as a flat board),
            // heavier on the shaded side, lighter toward the top.
            float widthPx = grid[0, 0].DistanceTo(grid[0, m - 1]);
            float topPx = grid[rows.Count - 1, 0].DistanceTo(grid[rows.Count - 1, m - 1]);
            float k0 = BambooPaint.On ? Mathf.Clamp(widthPx * .045f, 1.2f, 7) : 1.2f, k1 = BambooPaint.On ? Mathf.Clamp(topPx * .045f, 1, 7) : 1.2f;
            InkLine(left, ink with { A = ink.A * .75f }, k0 * .7f, k1 * .6f);
            InkLine(right, ink, k0 * 1.2f, k1);
        }

        // Nodes: a raised ring (light ridge over a dark groove), a bloom of white powder under it.
        int rings = column ? Mathf.FloorToInt(body / node + .01f) : Mathf.FloorToInt(shown + .001f);
        for (int k = 1; k <= rings; k++)
        {
            float y = k * node;
            if (y > body + .001f) break;
            DrawRing(y, g, env, shade, mid, lit, column);
        }
        DrawBase(g, node, env);
        if (!column)
        {
            // The newest internode still wears its sheath; the tip is a sheathed point.
            int newest = Mathf.Max(0, Mathf.FloorToInt(shown - .001f));
            if (shown > .05f) DrawSheath(newest * node, newest * node + Mathf.Min(node * .55f, body - newest * node), g, env, 1.1f, 1);
            DrawTip(body, tip, g, env);
        }
        else DrawCrownTip(_topY, g, env);
    }

    private static float InternodeShade(float y, float node)
    {
        float k = y / node - Mathf.Floor(y / node);   // 0 at a node … 1 just under the next
        return .18f * (1 - k) * (1 - k);
    }

    private void DrawRing(float y, float g, Env env, Color shade, Color mid, Color lit, bool column)
    {
        float r = Radius(y, g);
        float band = Mathf.Clamp(r * .32f, .012f, .035f);
        int m = Across.Length;
        float bulge = BambooPaint.On ? 1.055f : 1.1f, bulgeTop = BambooPaint.On ? 1.035f : 1.06f;
        // The ridge: a short band a little wider than the culm, lit on top.
        for (int j = 0; j + 1 < m; j++)
        {
            float u0 = Across[j], u1 = Across[j + 1];
            var a0 = S(Surface(y - band * .2f, u0, r * bulge)); var a1 = S(Surface(y - band * .2f, u1, r * bulge));
            var b0 = S(Surface(y + band, u0, r * bulgeTop)); var b1 = S(Surface(y + band, u1, r * bulgeTop));
            var top0 = env.Apply(Cylinder(mid, lit, lit.Lightened(.3f), u0), .6f);
            var top1 = env.Apply(Cylinder(mid, lit, lit.Lightened(.3f), u1), .6f);
            var low0 = env.Apply(Cylinder(shade, mid, lit, u0));
            var low1 = env.Apply(Cylinder(shade, mid, lit, u1));
            Quad(a0, a1, b1, b0, low0, low1, top1, top0);
        }
        // The groove under it, and the ridge's edge.
        var groove = new Vector2[m];
        var edge = new Vector2[m];
        for (int j = 0; j < m; j++)
        {
            groove[j] = S(Surface(y - band * .45f, Across[j], r * 1.02f));
            edge[j] = S(Surface(y + band, Across[j], r * bulgeTop));
        }
        float px = PixelsPerUnit(Axis(y));
        if (BambooPaint.On)
        {
            // 迭代 3: the groove heavy in the shade, thin on the lit side; the ridge's highlight only on the lit half
            // (a full lit arc read as a crescent pasted on the culm).
            float w = Mathf.Clamp(px * .022f, 1, 6);
            var half = m / 2 + 1;
            InkLine(groove, Ink with { A = .7f * env.Alpha }, w * .45f, w * 1.25f);
            var litEdge = new Vector2[half];
            Array.Copy(edge, litEdge, half);
            InkLine(litEdge, env.Apply(lit.Lightened(.4f), 1) with { A = .6f * env.Alpha }, Mathf.Clamp(px * .014f, .8f, 4), .5f);
        }
        else
        {
            Poly(groove, Ink with { A = .75f * env.Alpha }, Mathf.Clamp(px * .02f, 1, 3), true);
            Poly(edge, env.Apply(lit.Lightened(.4f), 1) with { A = .7f * env.Alpha }, Mathf.Clamp(px * .012f, .8f, 2), true);
        }
        // 竹粉: a pale band just under the node.
        float drop = Mathf.Min(.14f, r * 1.6f);
        var powder = new Color(.86f, .9f, .86f, (column ? .16f : .1f) * env.Alpha);
        var clear = powder with { A = 0 };
        for (int j = 0; j + 1 < m; j++)
            Quad(S(Surface(y - band * .6f, Across[j], r * .99f)), S(Surface(y - band * .6f, Across[j + 1], r * .99f)),
                S(Surface(y - drop, Across[j + 1], r * .99f)), S(Surface(y - drop, Across[j], r * .99f)), powder, powder, clear, clear);
    }

    /// <summary>Where the culm leaves the soil: a low mound and a few dry sheath scales.</summary>
    private void DrawBase(float g, float node, Env env)
    {
        float r = Radius(0, g);
        var soil = new Color(.07f, .05f, .04f, env.Alpha);
        var mound = new Vector2[11];
        for (int i = 0; i < mound.Length; i++)
        {
            float a = Mathf.Pi * i / (mound.Length - 1);
            mound[i] = S(Axis(-.01f) + _right * Mathf.Cos(a) * r * 2.1f + _toward * Mathf.Sin(a) * r * 1.4f);
        }
        var top = S(Axis(r * .5f));
        for (int i = 0; i + 1 < mound.Length; i++) Tri(top, mound[i], mound[i + 1], soil.Lightened(.08f), soil, soil);
        float h = Mathf.Min(node * .34f, _topY * .5f);
        for (int s = 0; s < 4; s++)
        {
            float a = _phase * 2 + s * 1.7f;
            var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            float facing = dir.Dot(_toward);
            if (facing < -.3f) continue;
            var foot = Axis(0) + dir * r * .9f;
            var peak = Axis(h * (.6f + .4f * Hash(s + 9))) + dir * r * 1.2f;
            var side = dir.Cross(Vector3.Up).Normalized() * r * .5f;
            var col = SheathMid.Lerp(SheathShade, .65f + .3f * Hash(s));
            Tri(S(foot - side), S(foot + side), S(peak), env.Apply(col), env.Apply(col.Darkened(.3f)), env.Apply(SheathLit.Lerp(col, .5f)));
            Poly(new[] { S(foot - side), S(peak), S(foot + side) }, Ink with { A = .45f * env.Alpha }, 1, true);
        }
    }

    private void DrawSheath(float y0, float y1, float g, Env env, float widen, float freshness)
    {
        if (y1 - y0 < .01f) return;
        var shade = SheathShade.Lerp(StalkShade, .3f * (1 - freshness));
        var mid = SheathMid.Lerp(StalkMid, .25f);
        var lit = SheathLit;
        const int rows = 3;
        for (int i = 0; i < rows; i++)
        {
            float ya = Mathf.Lerp(y0, y1, i / (float)rows), yb = Mathf.Lerp(y0, y1, (i + 1) / (float)rows);
            var ca = S(Axis(ya)); var cb = S(Axis(yb));
            float wa = Radius(ya, g) * widen * (1 - .25f * i / rows), wb = Radius(yb, g) * widen * (1 - .25f * (i + 1) / rows);
            var ha = S(Axis(ya) + _right * wa) - ca;
            var hb = S(Axis(yb) + _right * wb) - cb;
            for (int j = 0; j + 1 < Across.Length; j++)
            {
                float u0 = Across[j], u1 = Across[j + 1];
                Quad(ca + ha * u0, ca + ha * u1, cb + hb * u1, cb + hb * u0,
                    env.Apply(Cylinder(shade, mid, lit, u0)), env.Apply(Cylinder(shade, mid, lit, u1)),
                    env.Apply(Cylinder(shade, mid, lit, u1)), env.Apply(Cylinder(shade, mid, lit, u0)));
            }
        }
        // The sheath's free edge: a slanted point on one side, with an ink line.
        var top = S(Axis(y1)); var th = S(Axis(y1) + _right * Radius(y1, g) * widen * .75f) - top;
        var peak = S(Axis(y1 + (y1 - y0) * .45f) + _right * Radius(y1, g) * .35f);
        Tri(top - th, top + th, peak, env.Apply(mid), env.Apply(lit), env.Apply(Cylinder(shade, mid, lit, .2f)));
        Poly(new[] { top - th, peak, top + th }, Ink with { A = .5f * env.Alpha }, 1, true);
        // Dark speckles on a fresh sheath.
        if (freshness > .5f)
            for (int i = 0; i < 4; i++)
            {
                float fy = Mathf.Lerp(y0, y1, .2f + .18f * i), fu = (i % 2 == 0 ? -.3f : .25f);
                var p = S(Axis(fy) + _right * Radius(fy, g) * widen * fu);
                Circle(p, Mathf.Max(.8f, PixelsPerUnit(Axis(fy)) * .008f), SheathShade with { A = .6f * env.Alpha });
            }
    }

    private void DrawTip(float y0, float tip, float g, Env env)
    {
        if (tip <= .001f) return;
        float r = Radius(y0, g) * 1.06f;
        // Three overlapping sheath scales narrowing to a point; the top one greener.
        for (int layer = 0; layer < 3; layer++)
        {
            float a = y0 + tip * layer * .26f, b = y0 + tip * (.55f + layer * .22f);
            float wa = r * (1 - layer * .22f), wb = r * .18f * (2 - layer) * .5f;
            var ca = S(Axis(a)); var cb = S(Axis(b));
            var ha = S(Axis(a) + _right * wa) - ca;
            var hb = S(Axis(b) + _right * wb) - cb;
            var shade = SheathShade.Lerp(StalkShade, layer * .35f);
            var mid = SheathMid.Lerp(StalkMid, layer * .4f);
            var lit = SheathLit.Lerp(StalkLit, layer * .4f);
            Quad(ca - ha, ca + ha, cb + hb, cb - hb,
                env.Apply(Cylinder(shade, mid, lit, -1)), env.Apply(Cylinder(shade, mid, lit, 1)),
                env.Apply(Cylinder(shade, mid, lit, 1)), env.Apply(Cylinder(shade, mid, lit, -1)));
            Quad(ca - ha * .1f, ca + ha * .1f, cb + hb * .1f, cb - hb * .1f,
                env.Apply(lit), env.Apply(lit), env.Apply(lit), env.Apply(lit));
            Poly(new[] { ca - ha, cb - hb, cb + hb, ca + ha }, Ink with { A = .45f * env.Alpha }, 1, true);
        }
        var point = S(Axis(y0 + tip));
        var baseC = S(Axis(y0 + tip * .72f));
        var baseH = S(Axis(y0 + tip * .72f) + _right * r * .22f) - baseC;
        Tri(baseC - baseH, baseC + baseH, point, env.Apply(StalkMid), env.Apply(StalkLit), env.Apply(StalkLit.Lightened(.1f)));
        // Two blades peeling from the tip.
        float since = (float)(Now - _jointAt);
        float open = .55f + .45f * _fill;
        if (since < UnfurlSeconds) open *= .4f + .6f * EaseOutBack(since / UnfurlSeconds, 1.4f);
        foreach (int side in new[] { -1, 1 })
        {
            var basePoint = Axis(y0 + tip * .62f);
            var dir = (Vector3.Up * 1.6f + _right * side * open + _toward * .25f).Normalized();
            LeafAt(basePoint, dir, tip * .55f, tip * .07f, .1f * open, env, LeafShade, LeafMid, LeafLit, false, side * .2f);
        }
    }

    private void DrawCrownTip(float y, float g, Env env)
    {
        var c = S(Axis(y)); var below = S(Axis(y - .25f));
        var h = S(Axis(y - .25f) + _right * Radius(y, g) * .8f) - below;
        Tri(below - h, below + h, c, env.Apply(ColumnMid), env.Apply(ColumnLit), env.Apply(ColumnLit));
    }

    // ---- Leaves ------------------------------------------------------------------------------

    private void CollectLeaves(float g, float node, float shown, double now, Env env)
    {
        float shake = (float)(now - _shakeAt);
        float shakeAmp = shake < 1.8f ? .32f * Mathf.Exp(-shake * 3.4f) * Mathf.Sin(shake * 24) : 0;
        // A column: a fan at every node and a crown of fans above the glass.
        int highest = _column ? _nodes + 1 : Mathf.FloorToInt(shown + .001f) - 1;
        float wilt = _wiltNow;
        for (int loop = 1; loop <= highest; loop++)
        {
            int k = loop;
            bool aboveGlass = _column && k > _nodes;
            float y = aboveGlass ? g + node * .55f : k * node;
            if (!_column && y > _topY - node * .15f) break;
            float born = k < _nodeBorn.Length ? (float)(now - _nodeBorn[k]) : 99;
            // The fan at node k opens when the node above it is made (that is when _nodeBorn[k] was set).
            float open = Mathf.Clamp(born / UnfurlSeconds, 0, 1);
            open = open >= 1 ? 1 : EaseOutBack(open, 1.7f);
            float phi = _phase * 5.3f + k * 2.39996f;
            int fans = aboveGlass ? 3 : _column ? 2 : 1;
            for (int f = 0; f < fans; f++)
            {
                float az = phi + f * Mathf.Pi * .9f;
                var horizontal = new Vector3(Mathf.Cos(az), 0, Mathf.Sin(az));
                float facing = horizontal.Dot(_toward);
                float sizeK = (aboveGlass ? 1.25f : 1) * (_column ? 1.08f : 1) * (.85f + .3f * Hash(k * 7 + f));
                var start = Axis(y + .01f) + horizontal * Radius(y, g) * .8f;
                var branchDir = (horizontal + Vector3.Up * (.75f - .4f * wilt)).Normalized();
                float branchLength = (.13f + .09f * Hash(k * 3 + f)) * sizeK * open;
                var end = start + branchDir * branchLength;
                int leaves = aboveGlass ? 7 : 6;
                float hashK = Hash(k * 13 + f);
                var shade = aboveGlass ? LeafShade.Lightened(.05f) : LeafShade;
                (facing >= 0 ? _front : _back).Add((facing, () =>
                {
                    Poly(new[] { S(start), S(end) }, env.Apply(StalkMid.Darkened(.2f)), Mathf.Max(1, PixelsPerUnit(start) * .014f), true);
                    for (int i = 0; i < leaves; i++)
                    {
                        float spread = (i - (leaves - 1) * .5f) / Mathf.Max(1, leaves - 1);
                        float yaw = az + spread * 1.5f * open + shakeAmp * (i % 2 == 0 ? 1 : -.8f) + Mathf.Sin((float)now * 1.3f + k + i) * .05f;
                        float pitch = Mathf.Lerp(.85f, -.05f - .3f * Mathf.Abs(spread), open) - wilt * .7f;
                        var dir = new Vector3(Mathf.Cos(yaw) * Mathf.Cos(pitch), Mathf.Sin(pitch), Mathf.Sin(yaw) * Mathf.Cos(pitch));
                        float length = (.3f + .1f * Hash(k * 31 + i)) * sizeK * (.35f + .65f * open);
                        LeafAt(end, dir, length, length * .13f, .3f + .35f * Mathf.Abs(spread) + wilt * .6f, env, shade, LeafMid, LeafLit, false, hashK - .5f, k * 31 + f * 7 + i);
                    }
                }));
            }
        }
    }

    /// <summary>
    /// One leaf from <paramref name="root"/> along <paramref name="dir"/>: a bamboo blade, or a 菩提 heart with a drip tip
    /// (<paramref name="heart"/>). <paramref name="droop"/> bends it down toward the tip; <paramref name="twist"/> turns the face.
    /// </summary>
    private void LeafAt(Vector3 root, Vector3 dir, float length, float width, float droop, Env env, Color shade, Color mid, Color lit, bool heart, float twist, int seed = 0)
    {
        if (BambooPaint.On)
        {
            // 迭代 3: no two leaves the same: a little lighter or darker, yellower or bluer, and all a touch
            // less saturated, closer to the painted plants' greens.
            float h1 = Hash(seed * 7 + 1), h2 = Hash(seed * 7 + 2);
            Color Vary(Color c)
            {
                float luma = c.R * .3f + c.G * .55f + c.B * .15f;
                c = c.Lerp(new Color(luma, luma, luma), .18f);
                c = c.Lerp(new Color(c.R * 1.12f, c.G * 1.04f, c.B * .7f), Mathf.Max(0, h1 - .5f) * .9f);
                c = c.Lerp(new Color(c.R * .85f, c.G * .97f, c.B * 1.1f), Mathf.Max(0, .5f - h1) * .7f);
                return (c * (.86f + .26f * h2)) with { A = c.A };
            }
            shade = Vary(shade); mid = Vary(mid); lit = Vary(lit);
        }
        if (length < .005f) return;
        var side = dir.Cross(Vector3.Up);
        if (side.LengthSquared() < 1e-4f) side = _right;
        side = side.Normalized();
        var faceUp = side.Cross(dir).Normalized();
        side = (side + faceUp * twist).Normalized();
        float[] ts = heart ? HeartT : BladeT;
        float[] ws = heart ? HeartW : BladeW;
        int n = ts.Length;
        var mids = new Vector2[n];
        var lefts = new Vector2[n];
        var rights = new Vector2[n];
        for (int i = 0; i < n; i++)
        {
            float t = ts[i];
            var p = root + dir * length * t + Vector3.Down * droop * length * t * t;
            mids[i] = S(heart && i == 0 ? p + dir * length * .07f : p);
            lefts[i] = S(p - side * width * ws[i]);
            rights[i] = S(p + side * width * ws[i]);
        }
        // Which half faces the light (upper left in the picture): that one lighter.
        bool leftLit = (lefts[n / 2] - rights[n / 2]).X < 0;
        float upness = Mathf.Clamp(faceUp.Dot(Vector3.Up) * .5f + .5f, 0, 1);
        var a = env.Apply(mid.Lerp(lit, .35f + .45f * upness));
        var b = env.Apply(shade.Lerp(mid, .55f + .3f * upness));
        var la = leftLit ? a : b;
        var ra = leftLit ? b : a;
        var edgeL = env.Apply(leftLit ? lit : mid);
        var edgeR = env.Apply(leftLit ? mid : shade);
        if (BambooPaint.On)
        {
            // 迭代 3: the painted blade (veins, pale midrib, darker margin, a dry tip); the shaded half of a 菩提 leaf
            // toward the tip darker still, as the pictures of the other plants are shaded.
            var tex = heart ? BambooPaint.HeartRegion : BambooPaint.BladeRegion;
            if (AllOk(mids) && AllOk(lefts) && AllOk(rights))
            {
                // 迭代 5: the same quads with their vertices shared along the blade (4 per point instead of 8 per segment).
                int vb = _bp.Count;
                for (int i = 0; i < n; i++)
                {
                    float u = Mathf.Min(ts[i], 1);
                    float k = .86f + .2f * Mathf.Sin(Mathf.Pi * Mathf.Min(u * 1.15f, 1));
                    VertT(mids[i], Lift(la, k), new Vector2(u, .5f), tex);
                    VertT(lefts[i], Lift(edgeL, k), new Vector2(u, 0), tex);
                    VertT(mids[i], Lift(ra, k), new Vector2(u, .5f), tex);
                    VertT(rights[i], Lift(edgeR, k), new Vector2(u, 1), tex);
                }
                for (int i = 0; i + 1 < n; i++)
                {
                    int va = vb + i * 4, vc = va + 4;
                    Indices(va, vc, vc + 1, va + 1);       // mids[i], mids[i+1], lefts[i+1], lefts[i]
                    Indices(va + 2, va + 3, vc + 3, vc + 2); // mids[i], rights[i], rights[i+1], mids[i+1]
                }
            }
            else for (int i = 0; i + 1 < n; i++)
            {
                float u0 = Mathf.Min(ts[i], 1), u1 = Mathf.Min(ts[i + 1], 1);
                // Darker toward the stalk, lighter toward the middle of the blade (the light catches the curve).
                float k0 = .86f + .2f * Mathf.Sin(Mathf.Pi * Mathf.Min(u0 * 1.15f, 1)), k1 = .86f + .2f * Mathf.Sin(Mathf.Pi * Mathf.Min(u1 * 1.15f, 1));
                QuadT(mids[i], mids[i + 1], lefts[i + 1], lefts[i], Lift(la, k0), Lift(la, k1), Lift(edgeL, k1), Lift(edgeL, k0),
                    new Vector2(u0, .5f), new Vector2(u1, .5f), new Vector2(u1, 0), new Vector2(u0, 0), tex);
                QuadT(mids[i], rights[i], rights[i + 1], mids[i + 1], Lift(ra, k0), Lift(edgeR, k0), Lift(edgeR, k1), Lift(ra, k1),
                    new Vector2(u0, .5f), new Vector2(u0, 1), new Vector2(u1, 1), new Vector2(u1, .5f), tex);
            }
            // Ink: heavier on the shaded edge and at the stalk end, tapering off at the tip.
            float span = lefts[n / 2].DistanceTo(rights[n / 2]);
            float w = Mathf.Clamp(span * .09f, .7f, 3.2f);
            var ink = Ink with { A = .55f * env.Alpha };
            InkLine(leftLit ? lefts : rights, ink with { A = ink.A * .6f }, w * .7f, .35f);
            InkLine(leftLit ? rights : lefts, ink, w * 1.25f, .4f);
            if (span > 6) InkLine(mids, env.Apply(lit.Lightened(.25f)) with { A = .4f * env.Alpha }, Mathf.Clamp(span * .05f, .6f, 2), .3f);
        }
        else
        {
            for (int i = 0; i + 1 < n; i++)
            {
                Quad(mids[i], mids[i + 1], lefts[i + 1], lefts[i], la, la, edgeL, edgeL);
                Quad(mids[i], rights[i], rights[i + 1], mids[i + 1], ra, edgeR, edgeR, ra);
            }
            var ink = Ink with { A = .42f * env.Alpha };
            var outline = new Vector2[n * 2];
            for (int i = 0; i < n; i++) { outline[i] = lefts[i]; outline[n * 2 - 1 - i] = rights[i]; }
            Poly(outline, ink, 1f, true);
            Poly(mids, env.Apply(lit.Lightened(.2f)) with { A = .55f * env.Alpha }, 1f, true);
        }
    }

    private static readonly float[] BladeT = { 0, .1f, .28f, .5f, .72f, .9f, 1 };
    private static readonly float[] BladeW = { .15f, .7f, 1f, .92f, .62f, .25f, 0 };
    private static readonly float[] HeartT = { 0, .06f, .2f, .38f, .56f, .72f, .84f, .93f, 1.06f };
    private static readonly float[] HeartW = { .62f, .95f, 1f, .9f, .68f, .42f, .2f, .07f, 0 };

    // ---- Glass --------------------------------------------------------------------------------

    private void DrawCracks(Vector3 center, float amount, float radius)
    {
        var n = ChamberView.GlassNormalAt(center);
        var (t1, t2) = Tangents(n);
        var random = new Random((int)(center.X * 911 + center.Z * 127));
        float alpha = Mathf.Clamp(amount, 0, 1);
        var color = new Color(.9f, .96f, 1f, .85f * alpha);
        int rays = 9;
        var ends = new List<Vector3>();
        for (int i = 0; i < rays; i++)
        {
            float a = Mathf.Tau * i / rays + (float)random.NextDouble() * .5f;
            float length = radius * (.45f + .55f * (float)random.NextDouble()) * alpha;
            var points = new Vector2[5];
            var p = center;
            for (int s = 0; s < 5; s++)
            {
                float r = length * s / 4f;
                float wobble = ((float)random.NextDouble() - .5f) * .25f;
                p = center + (t1 * Mathf.Cos(a + wobble) + t2 * Mathf.Sin(a + wobble)) * r;
                points[s] = S(p);
            }
            ends.Add(p);
            Poly(points, color, 2f, true);
        }
        // A ring of cross cracks once it is close to giving way.
        if (alpha > .55f)
        {
            float ring = radius * .38f;
            var arc = new Vector2[rays + 1];
            for (int i = 0; i <= rays; i++)
            {
                float a = Mathf.Tau * i / rays;
                arc[i] = S(center + (t1 * Mathf.Cos(a) + t2 * Mathf.Sin(a)) * ring * (.85f + .3f * Hash(i)));
            }
            Poly(arc, color with { A = color.A * (alpha - .55f) / .45f }, 1, true);
        }
        Circle(S(center), Mathf.Max(2, PixelsPerUnit(center) * .05f), new Color(1, 1, 1, .35f * alpha));
    }

    private void DrawHole(float g, double now)
    {
        var center = new Vector3(_foot.X, GlassY, _foot.Z);
        if (View.Behind(center)) return;
        var n = ChamberView.GlassNormalAt(center);
        var (t1, t2) = Tangents(n);
        float since = (float)(now - _breakAt);
        float open = since < .35f ? Smooth(since / .35f) : 1;
        float radius = (.5f + .06f * Height() / 8f) * open;
        if (BambooPaint.On) { DrawHolePainted(center, n, t1, t2, radius, open); return; }
        const int points = 14;
        var rim = new Vector2[points + 1];
        var c = S(center);
        for (int i = 0; i <= points; i++)
        {
            float a = Mathf.Tau * i / points;
            float r = radius * (.62f + .38f * Hash(i % points + 3) + (i % 2) * .18f);
            rim[i] = S(center + (t1 * Mathf.Cos(a) + t2 * Mathf.Sin(a)) * r);
        }
        // Brighter than white: the sky outside, through the post look and the bloom.
        var inner = new Color(1.8f, 1.8f, 1.7f, 1f);
        var outer = new Color(.75f, .85f, 1f, .3f);
        for (int i = 0; i < points; i++) Tri(c, rim[i], rim[i + 1], inner, outer, outer);
        Poly(rim, new Color(1, 1, 1, .55f), 1.1f, true);
        if (open > .5f) DrawCracks(center, .55f, radius * 2.1f);
        // A soft halo of the sky outside.
        Halo(c, PixelsPerUnit(center) * radius * 2.6f, new Color(.9f, .95f, 1f, .22f));
    }

    /// <summary>
    /// 迭代 3: the hole as broken glass, not a white patch (《INSIDE》: the light through a break is cold and soft, the
    /// break itself is read from its edge). Through the hole: the night outside, cold blue at the rim and paler in
    /// the middle; teeth of glass still in the frame point into it, each with a glint on the edge facing the light;
    /// round it the pane is crazed with cracks that run out and a few that ring round.
    /// </summary>
    private void DrawHolePainted(Vector3 center, Vector3 n, Vector3 t1, Vector3 t2, float radius, float open)
    {
        const int points = 20;
        var c = S(center);
        var rimW = new Vector3[points];
        var rim = new Vector2[points + 1];
        for (int i = 0; i < points; i++)
        {
            float a = Mathf.Tau * i / points + (Hash(i + 40) - .5f) * .2f;
            float r = radius * (.78f + .3f * Hash(i + 3));
            rimW[i] = center + (t1 * Mathf.Cos(a) + t2 * Mathf.Sin(a)) * r;
            rim[i] = S(rimW[i]);
        }
        rim[points] = rim[0];
        float px = PixelsPerUnit(center);
        // A faint frosting of the crazed pane round the hole.
        Halo(c, px * radius * 1.9f, new Color(.75f, .85f, 1f, .1f));
        // The outside through the hole: the same night as through the rest of the glass, only clearer (no pane in
        // the way), so just a faint cold lift; the break is read from its teeth and cracks.
        var skyMid = new Color(.85f, .92f, 1f, .2f * open);
        var skyRim = new Color(.6f, .72f, .9f, .06f * open);
        for (int i = 0; i < points; i++) Tri(c, rim[i], rim[i + 1], skyMid, skyRim, skyRim);
        // Teeth of glass left in the frame.
        for (int i = 0; i < points; i++)
        {
            if (Hash(i + 77) < .3f) continue;
            var a = rimW[i]; var b = rimW[(i + 1) % points];
            float t = .3f + .4f * Hash(i + 91);
            var baseMid = a.Lerp(b, t);
            float reach = .3f + .45f * Hash(i + 120);
            var tip = baseMid.Lerp(center, reach);
            var sa = S(a); var sb = S(b); var st = S(tip);
            var glass = new Color(.72f, .84f, .98f, .42f * open);
            Tri(sa, sb, st, glass, glass, glass with { A = glass.A * .55f });
            // The edge facing up-left catches the light; the other is a thin dark line.
            bool firstLit = (sa - st).Normalized().Dot(new Vector2(-.6f, -.8f)) > (sb - st).Normalized().Dot(new Vector2(-.6f, -.8f));
            var glint = new Color(1.3f, 1.3f, 1.25f, .85f * open);
            var dull = new Color(.12f, .16f, .22f, .55f * open);
            Line(firstLit ? sa : sb, st, glint, 1.3f, true);
            Line(firstLit ? sb : sa, st, dull, 1, true);
        }
        Poly(rim, new Color(.1f, .13f, .18f, .5f * open), 1.4f, true);
        if (open < .5f) return;
        // Cracks: jagged rays out from the rim, fading and thinning; a few short arcs between them.
        var random = new Random((int)(center.X * 911 + center.Z * 127));
        int rays = 11;
        var reachOut = new float[rays];
        for (int i = 0; i < rays; i++)
        {
            float a = Mathf.Tau * i / rays + (float)random.NextDouble() * .4f;
            float length = radius * (.5f + .8f * (float)random.NextDouble());
            reachOut[i] = length;
            var pts = new Vector2[6];
            for (int s = 0; s < 6; s++)
            {
                float r = radius * .9f + length * s / 5f;
                float wob = ((float)random.NextDouble() - .5f) * .22f;
                pts[s] = S(center + (t1 * Mathf.Cos(a + wob) + t2 * Mathf.Sin(a + wob)) * r);
            }
            InkLine(pts, new Color(.85f, .92f, 1f, .42f), Mathf.Clamp(px * .008f, .8f, 1.8f), .3f);
        }
        for (int ring = 0; ring < 2; ring++)
        {
            float rr = radius * (1.25f + ring * .35f);
            for (int i = 0; i < rays; i++)
            {
                if (random.NextDouble() < .45f) continue;
                float a0 = Mathf.Tau * i / rays, a1 = a0 + Mathf.Tau / rays * (.6f + .3f * (float)random.NextDouble());
                var arc = new Vector2[4];
                for (int s = 0; s < 4; s++)
                {
                    float a = Mathf.Lerp(a0, a1, s / 3f);
                    arc[s] = S(center + (t1 * Mathf.Cos(a) + t2 * Mathf.Sin(a)) * rr * (.95f + .1f * (float)random.NextDouble()));
                }
                Poly(arc, new Color(.85f, .92f, 1f, .26f - ring * .1f), 1, true);
            }
        }
    }

    private void DrawBurst(double now)
    {
        float since = (float)(now - _breakAt);
        if (since > 3) return;
        if (since < .7f && !View.Behind(_breakPoint))
        {
            float k = since / .7f;
            float px = PixelsPerUnit(_breakPoint) * (.5f + 2.2f * k);
            Halo(S(_breakPoint), px, new Color(1, .98f, .92f, .75f * (1 - k)));
        }
        foreach (var s in _shards)
        {
            if (View.Behind(s.P)) continue;
            float life = Mathf.Clamp(1 - since / 3f, 0, 1);
            var c = S(s.P);
            float px = PixelsPerUnit(s.P) * s.Size;
            var a = c + new Vector2(Mathf.Cos(s.Angle), Mathf.Sin(s.Angle)) * px;
            var b = c + new Vector2(Mathf.Cos(s.Angle + 2.3f), Mathf.Sin(s.Angle + 2.3f)) * px * .7f;
            var d = c + new Vector2(Mathf.Cos(s.Angle + 4.1f), Mathf.Sin(s.Angle + 4.1f)) * px * .55f;
            float glint = .5f + .5f * Mathf.Sin(s.Angle * 2.3f);
            var fill = new Color(.78f + .2f * glint, .86f + .12f * glint, .95f, .65f * life);
            Tri(a, b, d, fill, fill with { A = fill.A * .6f }, fill with { A = fill.A * .4f });
            Poly(new[] { a, b, d, a }, new Color(1, 1, 1, .7f * life), 1, true);
        }
    }

    // ---- Vine ---------------------------------------------------------------------------------

    private struct PathPoint { public Vector3 P, Out, C; public float Arc; public bool Helix; }
    private readonly List<PathPoint> _path = new();

    /// <summary>The whole way the vine will go: round the stalk to the crown, through the air to the lamp, round the lamp.</summary>
    private void BuildPath(float g, float node, out float columnArc, out float crownArc)
    {
        _path.Clear();
        float top = _column ? _topY - node * .1f : _topY;
        float pitch = node / VineTurnsPerNode;
        float theta0 = _phase * 4.1f;
        float arc = 0;
        Vector3 last = Vector3.Zero;
        columnArc = crownArc = 0;
        float columnY = _column ? g : _topY;
        for (float y = .03f; ; y += pitch / 18f)
        {
            bool end = y >= top;
            if (end) y = top;
            float theta = theta0 + y / pitch * Mathf.Tau;
            var o = new Vector3(Mathf.Cos(theta), 0, Mathf.Sin(theta));
            float wobble = 1 + .12f * Mathf.Sin(y * 3.1f + theta0);
            var p = Axis(y) + o * (Radius(y, g) + VineWidth * .55f) * wobble;
            if (_path.Count > 0) arc += p.DistanceTo(last);
            if (y <= columnY) columnArc = arc;
            _path.Add(new PathPoint { P = p, Out = o, C = Axis(y), Arc = arc, Helix = true });
            last = p;
            if (end) break;
        }
        crownArc = arc;
        if (!_column) return;
        var lamp = LampPoint();
        var p3 = lamp + Vector3.Down * .45f + _right * .5f;
        void Curve(Vector3 a, Vector3 b, Vector3 c, Vector3 d, int steps, Func<Vector3, Vector3>? outward = null)
        {
            for (int i = 1; i <= steps; i++)
            {
                var p = Bezier(a, b, c, d, i / (float)steps);
                arc += p.DistanceTo(last);
                var o = outward?.Invoke(p) ?? (p - last).Normalized().Cross(Vector3.Up);
                _path.Add(new PathPoint { P = p, Out = o.LengthSquared() > 1e-4f ? o.Normalized() : _right, Arc = arc });
                last = p;
            }
        }
        if (BambooPaint.On)
        {
            // 迭代 3 (《Ori》's vines: growth hugs a surface and only leaps a short gap): from the crown the vine bends
            // down onto the outside of the glass, creeps over the pane toward the lamp with a slow side-to-side wave,
            // and only the last stretch reaches up through the air to the shade.
            var hole = new Vector3(_foot.X, GlassY, _foot.Z);
            Vector3 OnGlass(Vector3 q, float lift) { q.Y = View.GlassHeightAt(q); return q + ChamberView.GlassNormalAt(q) * lift; }
            var flat = new Vector3(lamp.X - hole.X, 0, lamp.Z - hole.Z);
            float dist = flat.Length();
            var fdir = dist > 1e-3f ? flat / dist : _right;
            var side = fdir.Cross(Vector3.Up).Normalized();
            var land = OnGlass(hole + fdir * Mathf.Min(.8f, dist * .45f), .05f);
            Curve(last, last + Vector3.Up * .3f + fdir * .3f, land + ChamberView.GlassNormalAt(land) * .45f, land, 12);
            var from = new Vector3(land.X, 0, land.Z);
            var to = new Vector3(lamp.X, 0, lamp.Z) - fdir * .25f;
            float span = from.DistanceTo(to);
            int steps = Math.Max(6, (int)(span * 12));
            for (int i = 1; i <= steps; i++)
            {
                float t = i / (float)steps;
                var q = from.Lerp(to, t) + side * Mathf.Sin(t * Mathf.Pi * Mathf.Max(1, span * .9f)) * .14f;
                var p = OnGlass(q, .05f);
                arc += p.DistanceTo(last);
                _path.Add(new PathPoint { P = p, Out = ChamberView.GlassNormalAt(p), Arc = arc });
                last = p;
            }
            var lift = ChamberView.GlassNormalAt(last);
            Curve(last, last + lift * .4f, p3 + Vector3.Down * .3f + _right * .1f, p3, 14);
        }
        else
        {
            // Through the air to the lamp: a lazy S, then three turns round the lamp's shade from below.
            var p0 = last;
            var p1 = p0 + Vector3.Up * 1.4f + (lamp - p0).Normalized() * .4f;
            var p2 = lamp + Vector3.Down * 1.3f + _right * .6f;
            Curve(p0, p1, p2, p3, 26);
        }
        for (int i = 1; i <= 54; i++)
        {
            float t = i / 54f;
            float a = Mathf.Atan2(.35f, 0) + t * Mathf.Tau * 3f;
            float r = .5f + .06f * Mathf.Sin(t * 9) - .12f * t;
            var o = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            // _right was the start offset (cos 0); turn the ring so it starts where the bezier ended.
            var ring = _right * Mathf.Sin(a) + _toward * Mathf.Cos(a);
            var p = lamp + Vector3.Down * (.45f - t * .95f) + ring * r;
            arc += p.DistanceTo(last);
            _path.Add(new PathPoint { P = p, Out = ring, Arc = arc, Helix = true });
            last = p;
        }
    }

    private static Vector3 Bezier(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t)
    {
        float u = 1 - t;
        return a * (u * u * u) + b * (3 * u * u * t) + c * (3 * u * t * t) + d * (t * t * t);
    }

    private void CollectVine(float g, float node, double now)
    {
        if (_vine == null || _vineAlpha <= 0) return;
        if (_vine.Index < PlantSprite.Normal || _vine.Index == PlantSprite.Remains) return;
        BuildPath(g, node, out float columnArc, out float crownArc);
        if (_path.Count < 2) return;
        int bambooNodes = Math.Max(1, _column ? _nodes : Mathf.FloorToInt(_topY / node));
        int extra = Math.Max(1, _vineCap - bambooNodes);
        float c = _climbShown;
        float total = _path[^1].Arc;
        // Whole climb → arc: one vine node per bamboo node on the stalk; the extra nodes: a third to the crown, the rest to the lamp.
        float tipArc;
        if (c <= bambooNodes) tipArc = FindArcAtHeight(Mathf.Min(c * node, _column ? g : _topY));
        else
        {
            float e = Mathf.Clamp((c - bambooNodes) / extra, 0, 1);
            tipArc = e < .34f ? Mathf.Lerp(columnArc, crownArc, e / .34f) : Mathf.Lerp(crownArc, total, (e - .34f) / .66f);
        }
        if (VineReached) tipArc = total;
        if (tipArc <= .01f) tipArc = .01f;
        var env = new Env(_vine, _vineAlpha * (1 - _sink) * _nearFade);
        float reached = VineReached ? (float)(now - _reachedAt) : -1;

        // Stem segments, split front / back of the stalk, thick behind the tip, thin at the tip.
        int count = 0;
        while (count < _path.Count && _path[count].Arc <= tipArc) count++;
        var pts = new List<PathPoint>(_path.GetRange(0, Math.Min(count, _path.Count)));
        if (count < _path.Count && count > 0)
        {
            var a = _path[count - 1]; var b = _path[count];
            float k = (tipArc - a.Arc) / Mathf.Max(1e-4f, b.Arc - a.Arc);
            pts.Add(new PathPoint { P = a.P.Lerp(b.P, k), Out = a.Out, Arc = tipArc, Helix = a.Helix });
        }
        if (pts.Count < 2) return;
        // The tip searches: a slow circle.
        var last = pts[^1];
        float nut = (float)now * 2.4f + _phase;
        last.P += (_right * Mathf.Cos(nut) + Vector3.Up * Mathf.Sin(nut) * .5f) * .035f;
        pts[^1] = last;

        float wilt = _vineWilted ? 1 : 0;
        for (int i = 0; i + 1 < pts.Count; i++)
        {
            var a = pts[i]; var b = pts[i + 1];
            float facing = a.Helix ? a.Out.Dot(_toward) : .5f;
            float ageA = Mathf.Clamp((tipArc - a.Arc) / (node * 1.2f), 0, 1), ageB = Mathf.Clamp((tipArc - b.Arc) / (node * 1.2f), 0, 1);
            float wa = VineWidth * (.35f + .65f * ageA), wb = VineWidth * (.35f + .65f * ageB);
            var pa = a.P; var pb = b.P; var outA = a.Out;
            float glow = reached >= 0 ? Pulse(a.Arc, total, reached) : 0;
            float arcA = a.Arc, arcB = b.Arc;
            (facing >= -.05f ? _front : _back).Add((facing - .02f, () => VineSegment(pa, pb, wa, wb, outA, env, facing, glow, arcA, arcB)));
        }

        // A second, thinner strand twisting round the first (the double helix of the old picture), a node behind.
        float lag = node * .9f;
        for (int i = 0; i + 1 < pts.Count; i++)
        {
            var a = pts[i]; var b = pts[i + 1];
            if (!a.Helix || !b.Helix || b.Arc > Mathf.Min(crownArc, tipArc - lag)) break;
            var oa = Turn(a.Out, 2.5f); var ob = Turn(b.Out, 2.5f);
            var pa = a.C + oa * a.P.DistanceTo(a.C) * 1.04f;
            var pb = b.C + ob * b.P.DistanceTo(b.C) * 1.04f;
            float facing = oa.Dot(_toward);
            float wa = VineWidth * .55f * Mathf.Clamp((tipArc - lag - a.Arc) / node, .35f, 1);
            float wb = VineWidth * .55f * Mathf.Clamp((tipArc - lag - b.Arc) / node, .35f, 1);
            float arcA = a.Arc + .37f, arcB = b.Arc + .37f;
            (facing >= -.05f ? _front : _back).Add((facing - .03f, () => VineSegment(pa, pb, wa, wb, oa, env, facing, 0, arcA, arcB)));
        }

        // Leaves: alternate sides, every so often along the stem; each unfolds as the tip goes past.
        float spacing = Mathf.Max(.13f, node * .2f);
        int leafIndex = 0;
        for (float at = spacing * .6f; at < tipArc - .04f; at += Sample(at).Helix ? spacing : spacing * (BambooPaint.On ? 1.5f : 2.6f), leafIndex++)
        {
            var p = Sample(at);
            float grow = Smooth(Mathf.Clamp((tipArc - at) / (node * .55f), 0, 1));
            if (grow < .02f) continue;
            float side = leafIndex % 2 == 0 ? 1 : -1;
            var o = p.Out;
            var along = (Sample(at + .05f).P - p.P).Normalized();
            var lateral = along.Cross(o).Normalized() * side;
            var dir = (o * .9f + Vector3.Up * (.25f - wilt * .6f) + lateral * .45f).Normalized();
            float facing = p.Helix ? (o + lateral * .3f).Dot(_toward) : .6f;
            float size = (.22f + .07f * Hash(leafIndex * 5 + 1)) * (.5f + .5f * grow);
            float sway = Mathf.Sin((float)now * 1.1f + leafIndex * .7f) * .04f;
            float burst = reached >= 0 ? Mathf.Max(0, Mathf.Sin(Mathf.Clamp(reached * 2 - at / Mathf.Max(.1f, total) * 2, 0, Mathf.Pi))) * .25f : 0;
            var root = p.P + o * VineWidth * .4f;
            var petioleEnd = root + dir * size * .25f * grow;
            var leafEnv = new Env(_vine, env.Alpha);
            float twist = side * .25f + sway;
            float sizeNow = size * grow * (1 + burst);
            // 迭代 3: far away (a back-row column at the default camera) the leaves keep a readable size.
            if (BambooPaint.On)
            {
                float px = PixelsPerUnit(root) * sizeNow;
                if (px > .5f && px < VineLeafMinPixels * grow) sizeNow *= Mathf.Min(1.7f, VineLeafMinPixels * grow / px);
            }
            (facing >= 0 ? _front : _back).Add((facing, () =>
            {
                Poly(new[] { S(root), S(petioleEnd) }, leafEnv.Apply(VineMid), Mathf.Max(1, PixelsPerUnit(root) * .01f), true);
                LeafAt(petioleEnd, dir, sizeNow, sizeNow * .5f, .35f + wilt * .5f, leafEnv, VineLeafShade, VineLeafMid, VineLeafLit, true, twist, 500 + leafIndex);
            }));
        }
        // Tendrils: small curls off the stem.
        for (float at = node * .8f; at < tipArc - .1f; at += node * .9f)
        {
            var p = Sample(at);
            float facing = p.Helix ? p.Out.Dot(_toward) : .5f;
            float grow = Mathf.Clamp((tipArc - at) / (node * .4f), 0, 1);
            var root = p.P;
            var o = p.Out;
            (facing >= 0 ? _front : _back).Add((facing - .01f, () => Tendril(root, o, grow, env)));
        }
        // The searching tip: a hooked curl.
        var tipPoint = pts[^1].P;
        var tipOut = pts[^1].Out;
        _faceVine = S(tipPoint + tipOut * VineWidth * .5f);   // 追加版 拟人化
        _faceVineWidth = Mathf.Max(VineWidth * 3 * PixelsPerUnit(tipPoint), 13f);
        _faceVineOk = _vineAlpha > .9f && _nearFade > .6f && _sink < .05f && _vine.Index != PlantSprite.Wilted;
        _front.Add((2, () => Tendril(tipPoint, tipOut + Vector3.Up, 1, env)));
    }

    private static Vector3 Turn(Vector3 v, float a) =>
        new(v.X * Mathf.Cos(a) - v.Z * Mathf.Sin(a), 0, v.X * Mathf.Sin(a) + v.Z * Mathf.Cos(a));

    private float FindArcAtHeight(float height)
    {
        float y0 = _foot.Y;
        for (int i = 1; i < _path.Count; i++)
        {
            if (!_path[i].Helix) break;
            if (_path[i].P.Y - y0 >= height * _emerge)
            {
                var a = _path[i - 1]; var b = _path[i];
                float k = Mathf.Clamp((height * _emerge - (a.P.Y - y0)) / Mathf.Max(1e-4f, b.P.Y - a.P.Y), 0, 1);
                return Mathf.Lerp(a.Arc, b.Arc, k);
            }
        }
        return _path[^1].Arc;
    }

    private PathPoint Sample(float arc)
    {
        for (int i = 1; i < _path.Count; i++)
            if (_path[i].Arc >= arc)
            {
                var a = _path[i - 1]; var b = _path[i];
                float k = (arc - a.Arc) / Mathf.Max(1e-4f, b.Arc - a.Arc);
                return new PathPoint { P = a.P.Lerp(b.P, k), Out = a.Out.Lerp(b.Out, k).Normalized(), Arc = arc, Helix = a.Helix };
            }
        return _path[^1];
    }

    /// <summary>Light running up the vine once it holds the lamp.</summary>
    private static float Pulse(float arc, float total, float since)
    {
        float head = (since * .45f % 1.2f) * total;
        float d = Mathf.Abs(arc - head);
        return Mathf.Clamp(1 - d / .9f, 0, 1) + Mathf.Clamp(since / 3f, 0, 1) * .25f;
    }

    private void VineSegment(Vector3 a, Vector3 b, float wa, float wb, Vector3 outward, Env env, float facing, float glow, float arcA = 0, float arcB = 0)
    {
        var sa = S(a); var sb = S(b);
        var along = sb - sa;
        if (along.LengthSquared() < .01f) return;
        var n = new Vector2(-along.Y, along.X).Normalized();
        float pa = PixelsPerUnit(a) * wa * .5f, pb = PixelsPerUnit(b) * wb * .5f;
        // 迭代 3: never thinner than VineMinPixels across (on a back-row column at the default camera it was a hair).
        float least = BambooPaint.On ? VineMinPixels * .5f * Mathf.Clamp(Mathf.Max(wa, wb) / VineWidth, .45f, 1) : .7f;
        pa = Mathf.Max(pa, least); pb = Mathf.Max(pb, least);
        // Front of the stalk: lit upper edge; behind it: dim.
        float k = Mathf.Clamp(facing * .5f + .5f, 0, 1);
        var shadeC = env.Apply(VineShade);
        var litC = env.Apply(VineMid.Lerp(VineLit, k));
        if (glow > 0) litC = litC.Lerp(new Color(1, .9f, .62f, litC.A), Mathf.Clamp(glow, 0, 1) * .8f);
        bool upLit = n.Y < 0;
        var c1 = upLit ? litC : shadeC;
        var c2 = upLit ? shadeC : litC;
        var mid = litC.Lerp(shadeC, .35f);
        if (BambooPaint.On)
        {
            // Bark: the picture runs along the stem (two repeats per unit of length); ink on the shaded edge.
            float va = arcA * 2.2f, vb = arcB * 2.2f;
            float whole = Mathf.Floor(va);
            va -= whole; vb = Mathf.Min(vb - whole, 1.99f);
            QuadT(sa + n * pa, sb + n * pb, sb, sa, c1, c1, mid, mid, new Vector2(0, va), new Vector2(0, vb), new Vector2(.5f, vb), new Vector2(.5f, va), BambooPaint.BarkRegion);
            QuadT(sa, sb, sb - n * pb, sa - n * pa, mid, mid, c2, c2, new Vector2(.5f, va), new Vector2(.5f, vb), new Vector2(1, vb), new Vector2(1, va), BambooPaint.BarkRegion);
            Circle(sb, pb * .92f, mid);
            var shadeSide = upLit ? -1 : 1;
            float ink = Mathf.Clamp(pb * .35f, .6f, 2.4f);
            Line(sa + n * pa * shadeSide, sb + n * pb * shadeSide, Ink with { A = .5f * env.Alpha }, ink, true);
        }
        else
        {
            Quad(sa + n * pa, sb + n * pb, sb, sa, c1, c1, mid, mid);
            Quad(sa, sb, sb - n * pb, sa - n * pa, mid, mid, c2, c2);
            Circle(sb, pb, mid);
        }
        if (k < .3f) return;
        Line(sa + n * pa * .45f, sb + n * pb * .45f, litC.Lightened(.18f) with { A = .5f * env.Alpha }, 1, true);
    }

    private void Tendril(Vector3 root, Vector3 outward, float grow, Env env)
    {
        if (grow <= .05f) return;
        var start = S(root);
        float px = PixelsPerUnit(root);
        var o2 = S(root + outward.Normalized() * .1f) - start;
        float baseAngle = o2.Angle();
        var points = new Vector2[14];
        for (int i = 0; i < points.Length; i++)
        {
            float t = i / (points.Length - 1f) * grow;
            float r = px * .1f * (1 - t * .75f);
            float a = baseAngle - Mathf.Pi * .5f + t * Mathf.Tau * 1.3f;
            points[i] = start + o2.Normalized() * px * .07f * t + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r * t;
        }
        Poly(points, env.Apply(VineMid.Lerp(VineLeafMid, .35f)), Mathf.Max(1, px * .008f), true);
    }

    private void DrawLamp(float g, double now)
    {
        if (!_column) return;
        var lamp = LampPoint();
        if (View.Behind(lamp)) return;
        // Only worth drawing when the vine is on its way there, or holds it.
        int bambooNodes = Math.Max(1, _nodes);
        if (_climbShown < bambooNodes + .3f && !VineReached) return;
        var c = S(lamp);
        float px = PixelsPerUnit(lamp);
        float shake = VineReached ? Mathf.Sin((float)(now - _reachedAt) * 7) * Mathf.Exp(-(float)(now - _reachedAt) * 1.5f) * .06f : 0;
        shake += _endingSwing;
        var tilt = new Vector2(Mathf.Cos(shake), Mathf.Sin(shake));
        Vector2 R(Vector2 v) => new(v.X * tilt.X - v.Y * tilt.Y, v.X * tilt.Y + v.Y * tilt.X);
        // Glow first (behind the shade).
        float pulse = VineReached ? .5f + .5f * Mathf.Sin((float)(now - _reachedAt) * 3) : 0;
        if (BambooPaint.On) { DrawLampPainted(lamp, c, px, R, pulse); return; }
        Halo(c + R(new Vector2(0, px * .25f)), px * 3f * (1 + pulse * .15f), new Color(1, .84f, .55f, .55f + .2f * pulse));
        // Cable.
        Line(c + R(new Vector2(0, -px * .3f)), S(lamp + Vector3.Up * 12), new Color(.05f, .05f, .06f), Mathf.Max(1.5f, px * .03f), true);
        // Shade: a wide metal dome.
        var shade = new List<Vector2>();
        for (int i = 0; i <= 12; i++)
        {
            float a = Mathf.Pi + Mathf.Pi * i / 12;
            shade.Add(c + R(new Vector2(Mathf.Cos(a) * px * .62f, Mathf.Sin(a) * px * .4f + px * .16f)));
        }
        var hub = c + R(new Vector2(0, px * .16f));
        for (int i = 0; i + 1 < shade.Count; i++)
        {
            float k = i / 12f;
            var col = new Color(.11f, .11f, .12f).Lerp(new Color(.3f, .27f, .22f), Mathf.Clamp(1 - Mathf.Abs(k - .3f) * 3, 0, 1));
            Tri(hub, shade[i], shade[i + 1], col, col, col);
        }
        Poly(shade.ToArray(), new Color(.75f, .62f, .4f, .8f), 1.4f, true);
        // Bulb under the shade.
        var bulb = c + R(new Vector2(0, px * .21f));
        Circle(bulb, px * .2f, new Color(1.4f, 1.2f, .9f));
        Circle(bulb, px * .11f, new Color(2f, 1.9f, 1.6f));
    }

    /// <summary>
    /// 迭代 3: the lamp in the plants' manner: an old enamel shade (dark green outside, worn at the rim, white inside),
    /// shaded from the upper left like everything else, a brass socket and a cord, inked with a heavier line on the
    /// shaded side; the bulb's light fills the inside of the shade and spills down.
    /// </summary>
    private void DrawLampPainted(Vector3 lamp, Vector2 c, float px, Func<Vector2, Vector2> R, float pulse)
    {
        var warm = new Color(1, .82f, .52f);
        // Light first: a wide soft spill below, a tight hot core round the bulb.
        Halo(c + R(new Vector2(0, px * .45f)), px * 2.6f * (1 + pulse * .12f), warm with { A = .42f + .18f * pulse });
        Halo(c + R(new Vector2(0, px * .3f)), px * .9f, new Color(1.2f, 1, .75f, .55f));
        // Cord and socket.
        var top = c + R(new Vector2(0, -px * .36f));
        var cordColor = new Color(.06f, .055f, .05f);
        Line(top, S(lamp + Vector3.Up * 5), cordColor, Mathf.Max(1.4f, px * .025f), true);
        float sw = px * .09f;
        var s0 = c + R(new Vector2(-sw, -px * .36f)); var s1 = c + R(new Vector2(sw, -px * .36f));
        var s2 = c + R(new Vector2(sw * 1.2f, -px * .2f)); var s3 = c + R(new Vector2(-sw * 1.2f, -px * .2f));
        Quad(s0, s1, s2, s3, new Color(.55f, .45f, .26f), new Color(.2f, .15f, .08f), new Color(.16f, .12f, .06f), new Color(.62f, .5f, .3f));
        // The shade: strips across, each a slice of the dome from its crown down to the rim.
        const int cols = 16;
        float w = px * .66f, h = px * .44f, rimY = px * .18f, crownY = -px * .22f;
        var outerShade = new Color(.05f, .08f, .07f); var outerMid = new Color(.16f, .24f, .2f); var outerLit = new Color(.46f, .54f, .44f);
        var rimPts = new Vector2[cols + 1];
        var crownPts = new Vector2[cols + 1];
        for (int i = 0; i <= cols; i++)
        {
            float u = -1 + 2f * i / cols;
            float bell = Mathf.Sqrt(Mathf.Max(0, 1 - u * u));
            rimPts[i] = c + R(new Vector2(u * w, rimY + bell * px * .05f));
            crownPts[i] = c + R(new Vector2(u * w * .34f, crownY + (1 - bell) * px * .04f));
        }
        for (int i = 0; i < cols; i++)
        {
            float u0 = -1 + 2f * i / cols, u1 = -1 + 2f * (i + 1) / cols;
            var a0 = Cylinder(outerShade, outerMid, outerLit, u0); var a1 = Cylinder(outerShade, outerMid, outerLit, u1);
            // A bulge between crown and rim: mid-way points pushed out.
            var m0 = (crownPts[i] + rimPts[i]) * .5f + R(new Vector2(u0 * px * .1f, -h * .12f));
            var m1 = (crownPts[i + 1] + rimPts[i + 1]) * .5f + R(new Vector2(u1 * px * .1f, -h * .12f));
            Quad(crownPts[i], crownPts[i + 1], m1, m0, a0.Darkened(.15f), a1.Darkened(.15f), a1, a0);
            // Toward the rim the warm light from inside catches the enamel.
            Quad(m0, m1, rimPts[i + 1], rimPts[i], a0, a1, a1.Lerp(new Color(.55f, .45f, .29f), .35f), a0.Lerp(new Color(.55f, .45f, .29f), .35f));
        }
        // Worn spots on the enamel.
        for (int i = 0; i < 5; i++)
        {
            var spot = c + R(new Vector2((Hash(i + 300) - .5f) * w * 1.2f, crownY * .2f + Hash(i + 310) * px * .3f));
            Circle(spot, Mathf.Max(.8f, px * (.015f + .02f * Hash(i + 320))), new Color(.32f, .22f, .12f, .55f));
        }
        // The inside of the shade under the rim: white enamel lit by the bulb.
        var inside = new List<Vector2>();
        for (int i = 0; i <= 20; i++)
        {
            float a = Mathf.Pi * i / 20f;
            inside.Add(c + R(new Vector2(Mathf.Cos(a) * w * .97f, rimY + Mathf.Sin(a) * px * .14f)));
        }
        var inCenter = c + R(new Vector2(0, rimY + px * .03f));
        for (int i = 0; i + 1 < inside.Count; i++)
            Tri(inCenter, inside[i], inside[i + 1], new Color(1.5f, 1.3f, .95f), new Color(.95f, .78f, .52f), new Color(.95f, .78f, .52f));
        // Bulb.
        var bulb = c + R(new Vector2(0, rimY + px * .04f));
        Circle(bulb, px * .15f, new Color(1.5f, 1.3f, .95f));
        Circle(bulb, px * .08f, new Color(2.1f, 1.95f, 1.6f));
        // Ink: the outline heavier on the shaded (right) side, the rim a lit line on the left.
        var ink = Ink with { A = .8f };
        var leftSide = new[] { rimPts[0], (crownPts[0] + rimPts[0]) * .5f + R(new Vector2(-px * .1f, -h * .12f)), crownPts[0], crownPts[cols / 2] };
        var rightSide = new[] { crownPts[cols / 2], crownPts[cols], (crownPts[cols] + rimPts[cols]) * .5f + R(new Vector2(px * .1f, -h * .12f)), rimPts[cols] };
        InkLine(leftSide, ink with { A = .55f }, Mathf.Clamp(px * .02f, 1, 3), Mathf.Clamp(px * .03f, 1, 4));
        InkLine(rightSide, ink, Mathf.Clamp(px * .03f, 1, 4), Mathf.Clamp(px * .05f, 1.4f, 6));
        InkLine(rimPts, new Color(.9f, .78f, .55f, .7f), Mathf.Clamp(px * .025f, 1, 3), Mathf.Clamp(px * .012f, .8f, 2));
    }

    // ---- Small helpers ------------------------------------------------------------------------

    /// <summary>A soft round glow: bright in the middle, gone at <paramref name="radius"/>.</summary>
    private void Halo(Vector2 c, float radius, Color color)
    {
        const int n = 24;
        var clear = color with { A = 0 };
        for (int i = 0; i < n; i++)
        {
            float a0 = Mathf.Tau * i / n, a1 = Mathf.Tau * (i + 1) / n;
            Tri(c, c + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * radius, c + new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * radius, color, clear, clear);
        }
    }

    private static float Hash(int n)
    {
        uint x = (uint)n * 747796405u + 2891336453u;
        x = ((x >> (int)((x >> 28) + 4)) ^ x) * 277803737u;
        return ((x >> 22) ^ x) / (float)uint.MaxValue;
    }

    private static float Smooth(float t) { t = Mathf.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }

    private static float EaseOutBack(float t, float s)
    {
        t = Mathf.Clamp(t, 0, 1) - 1;
        return t * t * ((s + 1) * t + s) + 1;
    }
}
