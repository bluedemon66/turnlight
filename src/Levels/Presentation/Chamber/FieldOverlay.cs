using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OneBeam.Levels.Domain;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>
/// Everything drawn on top of the chamber at cell positions: engraved coordinates, light tiers
/// (direct light, a lantern's glow), fog and its warning, the glass panes, selection and destination
/// outlines, the sowing preview, the plants (each as its own species, centred on its footprint;
/// bamboo and vines taller by their nodes) and their status bars. It also turns clicks into cell presses.
/// </summary>
public partial class FieldOverlay : Control
{
    public event Action<int>? SlotPressed;

    private ChamberView _view = null!;
    private LevelSimulation? _sim;
    private readonly Dictionary<int, PlantSprite> _plants = new();
    private readonly List<PlantSprite> _dying = new();
    // Every dead stage uses the species' still remains picture.
    private readonly Dictionary<int, PlantSprite> _remains = new();
    private readonly Dictionary<int, PlantSprite> _vines = new();
    private static readonly Color FogColor = new(.72f, .78f, .84f);
    private readonly Node2D _plantLayer = new() { Name = "Plants" };
    // Status bars sit above every plant (z 10+), front rows over back rows, the selected one on top.
    // The HUD (card, hints, corners) is a higher CanvasLayer, so it still covers them.
    private readonly Node2D _barLayer = new() { Name = "Bars", ZIndex = 10 };
    private readonly Dictionary<int, PlantStatusBar> _bars = new();
    private readonly List<PlantStatusBar> _fadingBars = new();
    private Font _serif = null!;

    /// <summary>The pit whose card was opened last: its outline and status bar go on top.</summary>
    public int Selected { get; set; } = -1;
    /// <summary>Every pit with an open info card: each gets the gold outline and a fully opaque bar.</summary>
    public ISet<int> Marked { get; } = new HashSet<int>();
    public event Action<int>? LampPressed;
    public int SelectedLamp { get; set; }
    /// <summary>搬家 (第 7 天起): the shovel moves plants; MovingFrom is the one picked up, or -1.</summary>
    public bool Moving { get; set; }
    public int MovingFrom { get; set; } = -1;
    private int _pulseTier, _pulseSlot;
    private ulong _pulseEnd;
    private float _pulseDuration;

    public int LastPulseTier => _pulseTier;
    private bool _expansion;
    public bool Pulse(int tier, int slot, float duration, bool expansion)
    {
        ulong now = Time.GetTicksMsec();
        if (now < _pulseEnd && tier < _pulseTier) return false;
        _expansion = expansion;
        _pulseTier = tier;
        _pulseSlot = slot;
        _pulseDuration = duration;
        _pulseEnd = now + (ulong)(duration * 1000);
        QueueRedraw();
        return true;
    }

    // ---- 迭代 2: the picture answering what the player did (ActionFeedback) --------------------------
    private readonly ActionFeedback _feedback = new();
    private readonly Dictionary<int, float> _pendingBounce = new();
    /// <summary>Switch for all of it (data/camera-levels.json interface.actionFeedback).</summary>
    public bool ActionFeedbackOn { get; set; } = true;

    /// <summary>A plant was sown or moved here: soil specks now, a squash and spring once its picture is there.</summary>
    public void Landed(int slot)
    {
        if (!ActionFeedbackOn || _sim == null || slot < 0 || slot >= _sim.SlotCount) return;
        _feedback.Puff(_view.Screen(_view.CellCenter(slot, -ChamberView.PitDepth * .55f)), _view.CellPixels(slot));
        _pendingBounce[slot] = .14f;
    }

    /// <summary>A plant grew a stage: a spring and a few motes of light (more for a mother).</summary>
    public void Grew(int slot, bool mother)
    {
        if (!ActionFeedbackOn || _sim == null || slot < 0 || slot >= _sim.SlotCount) return;
        int anchor = _sim.AnchorOf(slot) >= 0 ? _sim.AnchorOf(slot) : slot;
        if (_sim.Slots[anchor] is { Column: true } || _sim.Slots[anchor]?.Species == SpeciesIds.Bamboo) return;   // the bamboo rig has its own growth
        _pendingBounce[anchor] = mother ? .12f : .08f;
        _feedback.Sparkle(PlantAnchor(anchor), _view.CellPixels(anchor), mother ? 9 : 5);
    }

    /// <summary>A bud given to a plant: it springs when the bud lands (FlyBud takes 0.4 s).</summary>
    public void TookBud(int slot)
    {
        if (!ActionFeedbackOn) return;
        GetTree().CreateTimer(.4).Timeout += () =>
        {
            if (_plants.TryGetValue(slot, out var plant)) ActionFeedback.Bounce(plant, .09f);
            PlantFaces.Cheer(slot);   // 追加版 拟人化
            if (_sim != null && slot >= 0 && slot < _sim.SlotCount) _feedback.Sparkle(PlantAnchor(slot), _view.CellPixels(slot), 6);
        };
    }

    /// <summary>A harvest: the seeds fly from the plant into the seed button, 「+n」 rises where it stood.</summary>
    public void Harvested(int slot, string species, int seeds, Vector2 button, Action? arrived)
    {
        if (!ActionFeedbackOn || _sim == null || slot < 0 || slot >= _sim.SlotCount) { arrived?.Invoke(); return; }
        float cell = _view.CellPixels(slot);
        var soil = _view.Screen(_view.CellCenter(slot, -ChamberView.PitDepth * .55f));
        _feedback.Puff(soil, cell);
        // Above the plant's head (and its status bar), where the eye already is.
        _feedback.FloatText(PlantAnchor(slot) - new Vector2(0, cell * .62f), $"+{seeds} 颗");
        _feedback.Fly(PlantCatalog.Get(PlantInfo.ArtOf(_sim, species)).Icon, soil - new Vector2(0, cell * .2f), button, seeds, Mathf.Clamp(cell * .24f, 20, 34), arrived);
    }

    public void FlyBud(int from, int to)
    {
        var texture = PlantCatalog.Piece("part_sunbloom_bud_flying");
        float scale = _view.CellPixels(from) * .24f / texture.GetHeight();
        var bud = new Sprite2D { Texture = texture, Position = PlantAnchor(from), Scale = Vector2.One * scale, ZIndex = 16 };
        AddChild(bud);
        var flight = bud.CreateTween();
        flight.TweenProperty(bud, "position", PlantAnchor(to), .4).SetTrans(Tween.TransitionType.Sine);
        flight.TweenCallback(Callable.From(bud.QueueFree));
    }

    // ---- The seed shows of a won day (SeedShow) ---------------------------------------------------
    private readonly List<SeedShow> _shows = new();
    /// <summary>A seed show is still playing: the result of the day waits for it.</summary>
    public bool SeedShowRunning => _shows.Any(s => IsInstanceValid(s) && !s.IsQueuedForDeletion())
        || _rigs.Values.Any(r => IsInstanceValid(r) && r.Busy);   // a pane breaking (BambooRig) holds the result too

    private void Play(SeedShow show)
    {
        _shows.RemoveAll(s => !IsInstanceValid(s) || s.IsQueuedForDeletion());
        _shows.Add(show);
        AddChild(show);
    }

    /// <summary>变异种子结出: the pansy at <paramref name="slot"/> (-1: none, the middle of the field) gives the seed, which flies to <paramref name="target"/>.</summary>
    public void ShowMutantSeed(int slot, Vector2 target)
    {
        bool planted = slot >= 0 && _plants.ContainsKey(slot);
        float height = planted ? PlantHeight(slot) : _view.CellPixels(Math.Max(slot, 0));
        var soil = planted ? PlantAnchor(slot) + new Vector2(0, height * .6f) : Size * .5f + new Vector2(0, height * .4f);
        Play(new SeedShow(SeedShow.Kind.Mutant, soil - new Vector2(0, height * .78f), height, PlantCatalog.Get("sunbloom").Icon, null, target));
    }

    /// <summary>花苞变灯笼草种子: on the plant at <paramref name="slot"/> and on every other plant that still carries buds.</summary>
    public void ShowBudSeeds(int slot)
    {
        var slots = new HashSet<int>();
        if (slot >= 0) slots.Add(slot);
        if (_sim != null)
            for (int i = 0; i < _sim.SlotCount; i++)
                if (_sim.Slots[i] is { Buds: > 0 }) slots.Add(i);
        foreach (int s in slots)
        {
            if (!_plants.TryGetValue(s, out var plant)) continue;
            // Each bud opens where it hangs on the plant; a plant whose buds are already gone gets one above its middle.
            var (places, size) = plant.BudPlaces();
            if (places.Length == 0)
            {
                places = new[] { PlantAnchor(s) - new Vector2(0, PlantHeight(s) * .22f) };
                size = _view.CellPixels(s) * .2f;
            }
            foreach (var place in places)
                Play(new SeedShow(SeedShow.Kind.Bud, place, size, PlantCatalog.Get("lantern").Icon, PlantCatalog.Piece("part_sunbloom_bud")));
        }
    }

    public bool Sowing { get; set; }
    /// <summary>Species being sown (the preview picture and footprint).</summary>
    public string SowSpecies { get; set; } = SpeciesIds.Base;
    public bool Shoveling { get; set; }
    /// <summary>A bud is being given: plants that can take it are outlined.</summary>
    public bool Giving { get; set; }
    /// <summary>迭代 6: the sun flower the bud comes from (for the preview of what it would do), or -1.</summary>
    public int GivingFrom { get; set; } = -1;
    /// <summary>迭代 6: the plates saying what a choice would do (DecisionPreview).</summary>
    private readonly DecisionPreview _preview = new();
    public string PreviewTextForTest() => _preview.TextForTest();
    /// <summary>Debug (F3): draw every plant as this art set instead of its own species.</summary>
    public string? Species { get; set; }
    /// <summary>Show the glass panes and their nodes (from the breakthrough phase).</summary>
    public bool ShowPanes { get; set; }
    /// <summary>迭代 8: the title shows the empty field without its row numbers and column letters.</summary>
    public bool HideLabels { get; set; }
    /// <summary>最终版: how much the row numbers and column letters show (faded out under a story caption).</summary>
    public float CoordinateAlpha { get; set; } = 1;
    /// <summary>迭代 9: the title — the ground's pools follow the drawn shaft, not the rules' lamp.</summary>
    public bool SweepLight { get; set; }
    /// <summary>
    /// 追加版 (第 7 天演出): the picture only, the rules untouched. PretendWilt(slot) 0..1 shows a plant drooping and drained
    /// (≥ 0.5 its wilted picture); PretendLight(slot) 0..1 replaces how lit it looks. Null the rest of the time.
    /// </summary>
    public Func<int, float>? PretendWilt { get; set; }
    public Func<int, float>? PretendLight { get; set; }
    /// <summary>追加版 (the ending): light added on top of the rules' light, cell by cell 0..1 — on the plants and on the
    /// floor's pools. The picture only. Null the rest of the time.</summary>
    public Func<int, float>? FloodLight { get; set; }
    /// <summary>The cell of the column whose vine holds the lamp, or -1.</summary>
    public int EndingSlot => _rigs.FirstOrDefault(r => IsInstanceValid(r.Value) && r.Value.VineReached, new KeyValuePair<int, BambooRig>(-1, null!)).Key;
    /// <summary>追加版: the plants' status bars hidden (the withering has no text at all).</summary>
    public bool HideBars { get => !_barLayer.Visible; set => _barLayer.Visible = !value; }
    /// <summary>The pane the day's bamboo must break (K1: it lights up as the day opens); 0 for none.</summary>
    public int TargetPane { get; set; }
    public int Hover { get; private set; } = -1;

    private readonly Node2D _lettering = new() { Name = "FieldLabels", ZIndex = 32 };
    // 12-06 画面提升: light added on top of the plants (fern light, lantern bulbs), under the status bars.
    private readonly Node2D _glowLayer = new() { Name = "Glow", ZIndex = 9, Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add } };
    // Plant shadows lie on the soil, under every plant and outline (plant_shadow.gdshader).
    private readonly Node2D _shadowLayer = new() { Name = "Shadows", ZIndex = -1 };
    // 迭代 3: a soft dark spot where each plant meets the soil (contact shadow), under the cast shadows.
    private readonly Node2D _contactLayer = new() { Name = "Contact", ZIndex = -1 };
    /// <summary>Switch for the contact shadows (data/camera-levels.json interface.soilContact).</summary>
    public bool SoilContactOn { get; set; } = true;
    // The camera feed's finish over the chamber and this overlay, under the HUD (chamber_post.gdshader).
    private readonly ColorRect _post = new() { Name = "Post", ZIndex = 60, MouseFilter = MouseFilterEnum.Ignore };
    private static GradientTexture2D? _soft;
    /// <summary>A round soft spot, white in the middle and clear at the rim (shadows and glows).</summary>
    private static GradientTexture2D Soft => _soft ??= new GradientTexture2D
    {
        Width = 128, Height = 128, Fill = GradientTexture2D.FillEnum.Radial,
        FillFrom = new Vector2(.5f, .5f), FillTo = new Vector2(1f, .5f),
        Gradient = new Gradient { Offsets = new[] { 0f, .45f, 1f }, Colors = new[] { Colors.White, new Color(1, 1, 1, .45f), new Color(1, 1, 1, 0) } }
    };
    private byte[] _lightBytes = Array.Empty<byte>();

    /// <summary>
    /// 黄形挡雾 (12-06, waiting for the rules): slots of yellow pansies; the fog stays out of each one's
    /// cell and its four neighbours. The rules code fills this once the pansy forms exist.
    /// </summary>
    public List<int> FogShields { get; } = new();
    /// <summary>青形借光 (12-06, waiting for the rules): light borrowed from a strongly lit cell (From) by a cyan pansy (To).</summary>
    public List<(int From, int To)> BorrowLinks { get; } = new();

    /// <summary>
    /// From the rules (12-06, ChamberGame calls it before every Render): the yellow pansies whose shield
    /// works now (LevelSimulation.ShieldActive / ShieldCells) and the cells cyan pansies borrow from
    /// (LevelSimulation.BorrowSource, LightField.Borrow).
    /// </summary>
    public void SyncPansyEffects(LevelSimulation sim)
    {
        FogShields.Clear();
        BorrowLinks.Clear();
        for (int i = 0; i < sim.SlotCount; i++)
            if (sim.ShieldActive(i)) FogShields.Add(i);
        foreach (var (to, from) in sim.Light.Borrow) BorrowLinks.Add((from, to));
    }

    /// <summary>For previews and tests on a field without the plants: slots of shields, then pairs of borrow links (a scene with ChamberGame overwrites them every frame).</summary>
    public void PreviewPansyEffects(int[] shields, int[] borrow)
    {
        FogShields.Clear();
        FogShields.AddRange(shields);
        BorrowLinks.Clear();
        for (int i = 0; i + 1 < borrow.Length; i += 2) BorrowLinks.Add((borrow[i], borrow[i + 1]));
    }

    /// <summary>How bright each tier looks (floor pools and plants): strong 1, normal 0.62, weak 0.32.</summary>
    public static float LightFactor(LightTier tier) => tier switch
    {
        LightTier.Strong => 1f, LightTier.Normal => .62f, LightTier.Weak => .32f, _ => 0f
    };

    public void Setup(ChamberView view, Font serif)
    {
        _view = view;
        _serif = serif;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        AddChild(_plantLayer);
        _contactLayer.Draw += DrawContacts;
        AddChild(_contactLayer);
        _shadowLayer.Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/plant_shadow.gdshader") };
        _shadowLayer.Draw += DrawShadows;
        AddChild(_shadowLayer);
        AddChild(_glowLayer);
        AddChild(_barLayer);
        AddChild(_lettering);
        _lettering.Draw += DrawFieldLabels;
        _preview.Setup(serif);
        AddChild(_preview);
        _glowLayer.Draw += DrawGlows;
        _feedback.Setup(serif);
        AddChild(_feedback);
        _post.Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/chamber_post.gdshader") };
        _post.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_post);
        MouseExited += () => Hover = -1;
    }

    /// <summary>迭代 4: apply <see cref="GraphicsQuality.Current"/> to the overlay (the shadow blur).</summary>
    public void ApplyQuality()
    {
        (_shadowLayer.Material as ShaderMaterial)?.SetShaderParameter("taps", GraphicsQuality.ShadowTaps);
        var live = (_post.Material as ShaderMaterial)?.GetShaderParameter("live") ?? default;
        var post = new ShaderMaterial { Shader = GD.Load<Shader>(GraphicsQuality.PostReadsScreen ? "res://shaders/chamber_post.gdshader" : "res://shaders/chamber_post_lite.gdshader") };
        if (live.VariantType != Variant.Type.Nil) post.SetShaderParameter("live", live);
        // 迭代 10: 画面方案 (ChamberLook): the global the 2D shaders read, and the lite post's finish. Default sets nothing.
        RenderingServer.GlobalShaderParameterSet("look", ChamberLook.ShaderId);
        if (ChamberLook.Current != ChamberLook.Kind.Default)
        {
            var p = ChamberLook.Post;
            post.SetShaderParameter("scan", p.Scan);
            post.SetShaderParameter("grain", p.Grain);
            post.SetShaderParameter("vignette", p.Vignette);
            post.SetShaderParameter("edge_tint", new Vector3(p.Edge.R, p.Edge.G, p.Edge.B));
            post.SetShaderParameter("paper", p.Paper);
            post.SetShaderParameter("roll", p.Roll);
        }
        _post.Material = post;
        // 迭代 5: without the screen read the grade (cool shadows, warm highlights) is done by the plants' and the rigs'
        // shaders (feed_grade.gdshaderinc) and by the 3D's colour correction; high leaves it to chamber_post.
        RenderingServer.GlobalShaderParameterSet("feed_grade", GraphicsQuality.PostReadsScreen ? 0f : 1f);
        _view.SetFeedGrade(!GraphicsQuality.PostReadsScreen, _feedLive);
    }

    public void Render(LevelSimulation sim)
    {
        _sim = sim;
        ((ShaderMaterial)_post.Material).SetShaderParameter("clock", (float)(Time.GetTicksMsec() % 1000000 / 1000.0));
        _lettering.QueueRedraw();
        SyncLight(sim);
        SyncPlants(sim);
        BuildPreview(sim);
        QueueRedraw();
        _glowLayer.QueueRedraw();
        _shadowLayer.QueueRedraw();
        _contactLayer.QueueRedraw();
    }

    /// <summary>World point on the soil at the middle of what stands at <paramref name="anchor"/>.</summary>
    private Vector3 FootCenter(LevelSimulation sim, int anchor, float y)
    {
        var (cx, cy) = sim.CenterOf(anchor);
        int n = sim.GridSize;
        return new Vector3((float)cx - (n - 1) * .5f, y, (float)cy - (n - 1) * .5f);
    }

    private Vector3 CellPoint(LevelSimulation sim, double x, double y, float height = 0)
    {
        int n = sim.GridSize;
        return new Vector3((float)x - (n - 1) * .5f, height, (float)y - (n - 1) * .5f);
    }

    /// <summary>Screen point at the top of the plant in a slot (or the pit center when empty).</summary>
    public Vector2 PlantAnchor(int slot)
    {
        int anchor = _sim != null && _sim.AnchorOf(slot) >= 0 ? _sim.AnchorOf(slot) : slot;
        var soil = _sim != null && _sim.AnchorOf(slot) >= 0
            ? _view.Screen(FootCenter(_sim, anchor, -ChamberView.PitDepth))
            : _view.Screen(_view.CellCenter(slot, -ChamberView.PitDepth));
        return (_plants.TryGetValue(anchor, out var s) || _remains.TryGetValue(anchor, out s)) && s.Visible
            ? soil - new Vector2(0, PlantHeight(anchor) * .6f)
            : soil;
    }

    private const float DragThreshold = 6;
    private bool _pressed, _dragging;
    private Vector2 _pressAt;
    /// <summary>True while the left button is turning the camera (no hover, no click).</summary>
    public bool TurningCamera => _dragging;
    /// <summary>12-10 引导：受控期间镜头不能缩放、转动（点击照常，只放行当前步骤指定的格子）。</summary>
    public bool CameraLocked { get; set; }

    public override void _GuiInput(InputEvent input)
    {
        // 12-07 (落雪): the wheel moves the camera in and out, a left drag turns it. A press that moves more
        // than a few pixels is a drag and does not click; the click itself now lands on release.
        if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel)
        {
            if (!CameraLocked) _view.ZoomCamera(wheel.ButtonIndex == MouseButton.WheelUp ? 1 : -1, wheel.Position);
            AcceptEvent();
        }
        else if (input is InputEventMouseMotion motion)
        {
            if (_pressed && (motion.ButtonMask & MouseButtonMask.Left) != 0)
            {
                if (!CameraLocked && !_dragging && motion.Position.DistanceTo(_pressAt) > DragThreshold) _dragging = true;
                if (_dragging) _view.TurnCamera(motion.Relative);
            }
            Hover = _dragging ? -1 : _view.SlotAt(motion.Position);
            QueueRedraw();
        }
        else if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } press)
        {
            _pressed = true;
            _dragging = false;
            _pressAt = press.Position;
            AcceptEvent();
        }
        else if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false } button)
        {
            bool clicked = _pressed && !_dragging;
            _pressed = _dragging = false;
            if (!clicked) return;
            int slot = _view.SlotAt(button.Position);
            if (!Sowing && !Shoveling && !Giving && _sim is { } sim && (sim.Level.LampControl || sim.TurningActive))
            {
                // Cards open only on a click now, so while the lamp is stuck a click on a plant must reach the plant.
                bool plantHere = slot >= 0 && sim.AnchorOf(slot) >= 0;
                bool Takes(int id) => sim.TurningActive ? !plantHere : SelectedLamp != id;
                for (int i = 0; i < sim.Auxiliary.Count; i++)
                {
                    var p = sim.Auxiliary[i].Position;
                    if (Takes(i+1) && Geometry2D.IsPointInPolygon(button.Position, LampCircle(sim, p.X, p.Y)))
                    { LampPressed?.Invoke(i+1); AcceptEvent(); return; }
                }
                var main = sim.LampPosition;
                var (dx,dy) = LevelSimulation.Step(sim.Direction);
                if (Takes(0) && (Geometry2D.IsPointInPolygon(button.Position, LampCircle(sim, main.X, main.Y)) || Geometry2D.IsPointInPolygon(button.Position, LampCircle(sim, main.X+dx, main.Y+dy))))
                { LampPressed?.Invoke(0); AcceptEvent(); return; }
            }
            if (slot >= 0)
            {
                SlotPressed?.Invoke(slot);
                AcceptEvent();
            }
        }
    }

    public override void _Draw()
    {
        long __probe = PerfProbe.Start();
        try {
        if (_sim is not { } sim) return;
        int n = sim.GridSize;
        var gold = ChamberStyle.Gold;
        if (ShowPanes) DrawPanes(sim);
        DrawFog(sim);
        for (int slot = 0; slot < sim.SlotCount; slot++)
            if (sim.IsReserved(slot))
            {
                // 标记格: a dashed frame from the start of the day its pane has to break.
                Dashed(_view.PitOutline(slot, .02f), ChamberStyle.Gold with { A = .9f }, 2.2f);
            }

        if (sim.IsLampMoving && sim.Status == LevelRunStatus.Playing)
            foreach (int slot in Footprint(sim, sim.MainTarget))
                Dashed(_view.PitOutline(slot, .02f), gold with { A = .85f }, 2f);

        if (Shoveling && Hover >= 0 && !sim.IsPitEmpty(Hover))
            foreach (int c in sim.CellsOf(sim.AnchorOf(Hover)))
                Dashed(_view.PitOutline(c, .02f), ChamberStyle.Warn with { A = .9f }, 1.8f);

        // 12-09（Xingtong 6：送花苞时满屏都是框）：only the plant under the mouse, if it can take the bud, gets a light
        // outline; the others have none (they used to have a faint frame each). An empty pit or one that cannot take it: nothing.
        if (Giving && Hover >= 0 && sim.AnchorOf(Hover) is var target and >= 0 && GiftTakes(sim, target))
            foreach (int c in sim.CellsOf(target))
                Dashed(_view.PitOutline(c, .02f), new Color(1, .86f, .4f, .8f), 1.6f);

        if (Moving && MovingFrom >= 0)
        {
            Dashed(_view.PitOutline(MovingFrom, .03f), ChamberStyle.Gold, 2.6f);
            // 交换: every plant or remains the picked one can change places with gets a faint outline.
            for (int i = 0; i < sim.SlotCount; i++)
                if (i != MovingFrom && sim.AnchorOf(i) == i && sim.CanSwap(MovingFrom, i))
                    foreach (int c in sim.CellsOf(i))
                        Dashed(_view.PitOutline(c, .03f), new Color(.65f, .95f, .75f, .4f), 1.6f);
            if (Hover >= 0 && sim.AnchorOf(Hover) != MovingFrom)
                Dashed(_view.PitOutline(Hover, .03f), sim.CanRelocateTo(MovingFrom, Hover) || sim.CanSwap(MovingFrom, Hover) ? new Color(.65f,.95f,.75f) : ChamberStyle.Warn with { A = .8f }, 2.4f);
        }
        var now = Time.GetTicksMsec();
        if (now < _pulseEnd)
        {
            float fade = (_pulseEnd - now) / (_pulseDuration * 1000);
            var color = gold with { A = .65f * fade };
            if (_pulseSlot >= 0 && _pulseSlot < sim.SlotCount)
                DrawArc(_view.Screen(_view.CellCenter(_pulseSlot)), _view.CellPixels(_pulseSlot) * (.5f + .18f * (1-fade)), 0, Mathf.Tau, 48, color, _pulseTier + 1, true);
            if (_expansion)
                for (int cell = 0; cell < sim.SlotCount; cell++)
                    if (cell % n == n - 1 || cell / n == n - 1)
                        DrawColoredPolygon(_view.PitOutline(cell, .03f), color with { A = fade * .3f });
            if (_pulseTier == 3) DrawRect(new Rect2(Vector2.One*4, Size-Vector2.One*8), color, false, 4);
        }
        if (Sowing && Hover >= 0) DrawSowing(sim, gold);

        foreach (int slot in Marked)
            if (slot != Selected) Dashed(_view.PitOutline(slot, .03f), gold with { A = .75f }, 1.8f);
        if (Selected >= 0)
            Dashed(_view.PitOutline(Selected, .03f), gold, 2.4f);
            } finally { PerfProbe.Stop("overlay._Draw", __probe); }
    }

    private void DrawSowing(LevelSimulation sim, Color gold)
    {
        var def = sim.Campaign.Get(SowSpecies);
        if (def.OnColumn)
        {
            int column = sim.AnchorOf(Hover);
            if (sim.IsReserved(Hover) && (column < 0 || sim.Slots[column] is not { Species: SpeciesIds.Bamboo }))
            {
                Dashed(_view.PitOutline(Hover, .02f), ChamberStyle.Warn, 2);
                return;
            }
            // 迭代 15: same outline as any other sowable pit (gold .7); a bamboo that cannot take the vine (not a 竹柱
            // while columnOnly is on, or already has one) is outlined like a pit the seed does not fit.
            if (sim.CanHostVine(column, SowSpecies))
                foreach (int c in sim.CellsOf(column)) Dashed(_view.PitOutline(c, .02f), gold with { A = .7f }, 1.6f);
            else if (column >= 0 && sim.Slots[column] is { Species: SpeciesIds.Bamboo })
                foreach (int c in sim.CellsOf(column)) Dashed(_view.PitOutline(c, .02f), ChamberStyle.Warn with { A = .6f }, 1.6f);
            return;
        }
        int x0 = Hover % sim.GridSize, y0 = Hover / sim.GridSize;
        var cells = new List<int>();
        bool fits = x0 + def.Width <= sim.GridSize && y0 + def.Height <= sim.GridSize;
        for (int y = y0; y < y0 + def.Height && y < sim.GridSize; y++)
            for (int x = x0; x < x0 + def.Width && x < sim.GridSize; x++)
            {
                int c = y * sim.GridSize + x;
                cells.Add(c);
                fits &= sim.IsPitEmpty(c) && sim.AllowsSeed(c, SowSpecies);
            }
        foreach (int c in cells) Dashed(_view.PitOutline(c, .02f), fits ? gold with { A = .7f } : ChamberStyle.Warn with { A = .6f }, 1.6f);
        if (!fits && sim.IsPitEmpty(Hover) && !sim.AllowsSeed(Hover, SowSpecies))
        {
            // 迭代 6: a pit this seed may not go into (the marker, or a bamboo off the marker) is crossed out, not just outlined.
            var pit = _view.PitOutline(Hover, .02f);
            Dashed(pit, ChamberStyle.Warn, 2.4f);
            var mid = (pit[0] + pit[2]) * .5f;
            for (int k = 0; k < 2; k++)
            {
                var a = mid + (pit[k] - mid) * .45f;
                var b = mid + (pit[k + 2] - mid) * .45f;
                DrawLine(a, b, new Color(0, 0, 0, .5f), 5, true);
                DrawLine(a, b, ChamberStyle.Warn, 2.2f, true);
            }
        }
        if (!fits) return;
        float h = _view.CellPixels(Hover) * PlantSprite.SeedCellFraction;
        var seed = PlantCatalog.Get(PlantInfo.ArtOf(sim, SowSpecies)).Art[PlantSprite.Seed];
        var px = new Vector2(h * seed.GetWidth() / seed.GetHeight(), h);
        var at = _view.Screen(_view.CellCenter(Hover, -ChamberView.PitDepth));
        DrawTextureRect(seed, new Rect2(at - new Vector2(px.X * .5f, px.Y), px), false, new Color(1, 1, 1, .45f));
    }

    /// <summary>The round area of an auxiliary beam (clicking it selects that beam).</summary>
    private Vector2[] LampCircle(LevelSimulation sim, double x, double y)
    {
        var points = new Vector2[32];
        for (int i = 0; i < points.Length; i++)
        {
            double angle = Math.Tau * i / points.Length;
            points[i] = _view.Screen(CellPoint(sim, x + .5*Math.Cos(angle), y + .5*Math.Sin(angle), .03f));
        }
        return points;
    }

    /// <summary>
    /// Tell the chamber what light every cell gets (the floor draws its pools from this), where
    /// sunlight comes in, and which beam the keys move. Light shows only where the rules put it.
    /// </summary>
    private void SyncLight(LevelSimulation sim)
    {
        long __probe = PerfProbe.Start();
        try {
        int n = sim.GridSize;
        var field = sim.Light;
        var bytes = new byte[n * n * 4];
        static byte B(float v) => (byte)Mathf.Clamp(Mathf.RoundToInt(v * 255), 0, 255);
        for (int c = 0; c < n * n; c++)
        {
            var tier = field.Tier[c];
            bytes[c * 4] = B(LightFactor(tier));
            bytes[c * 4 + 1] = B(field.Sky[c] ? 1 : 0);
            bytes[c * 4 + 2] = B(field.Glow[c] && tier < LightTier.Strong ? LightFactor(tier) : 0);
        }
        foreach (var cell in FernCells(sim))
            if (field.Tier[cell] < LightTier.Strong || !field.Sky[cell])
                bytes[cell * 4 + 3] = B(LightFactor(field.Tier[cell]) * (field.Tier[cell] == LightTier.Strong ? .35f : 1));
        if (SweepLight)
        {
            // 迭代 9: the title's light is only a picture sweeping over the empty field (the rules' lamp stays still);
            // the pools on the ground follow the shaft instead, fading in and out at its edge.
            float half = (n - 1) * .5f;
            var axis = _view.BeamAxis;
            var across = new Vector2(-axis.Y, axis.X);
            var size = new Vector2(Mathf.Max(_view.BeamHalf.X, .1f), Mathf.Max(_view.BeamHalf.Y, .1f));
            for (int c = 0; c < n * n; c++)
            {
                var p = new Vector2(c % n - half, c / n - half) - _view.BeamCenter;
                float d = new Vector2(p.Dot(axis) / size.X, p.Dot(across) / size.Y).Length();
                bytes[c * 4] = B(LightFactor(LightTier.Strong) * (1 - Mathf.SmoothStep(.75f, 1.25f, d)));
                // 追加版 (第 7 天演出): no lantern or fern light of the rules' lamp either — it is not the light on screen.
                bytes[c * 4 + 2] = bytes[c * 4 + 3] = 0;
            }
        }
        if (FloodLight != null)
            for (int c = 0; c < n * n; c++)
                bytes[c * 4] = Math.Max(bytes[c * 4], B(LightFactor(LightTier.Strong) * FloodLight(c)));
        if (!bytes.AsSpan().SequenceEqual(_lightBytes))
        {
            _lightBytes = bytes;
            _view.SetLightMap(bytes);
        }
        float origin = (n - 1) * .5f;
        // 12-09: each pane's sunlight comes down from its own hole (SkyHole) onto its own landing.
        _view.SetSkyLight(sim.Landings.OrderBy(kv => kv.Key)
            .Select(kv => (new Vector2(kv.Value.X - origin, kv.Value.Y - origin), SkyHole(sim, kv.Key) is { } h ? new Vector2(h.X - origin, h.Y - origin) : (Vector2?)null))
            .ToList());
        _view.SetSelectedBeam(sim.Level.LampControl && sim.Auxiliary.Count > 0 ? SelectedLamp : -1);
        var fog = new List<Vector4>();
        foreach (var pressure in sim.Pressures)
            foreach (var area in pressure.Areas)
                fog.Add(new Vector4((float)area.X - origin, (float)area.Y - origin, (float)area.Radius + .35f, area.Warning ? .35f : 1f));
        _view.SetFog(fog);
        _view.SetFogShields(FogShields.Select(c => new Vector2(c % n - origin, c / n - origin)).ToList());
            } finally { PerfProbe.Stop("overlay.SyncLight", __probe); }
    }

    /// <summary>
    /// 12-09: the cell under a broken pane's hole (grid x, y). The hole is torn where the bamboo that broke it stands
    /// (BambooRig.DrawHole: the glass straight above the column's foot), so: that pane's column if it is on the field,
    /// else the pane's marker, else its own cell. Null for a pane the data does not know, or off a smaller field.
    /// </summary>
    public static (int X, int Y)? SkyHole(LevelSimulation sim, int paneId)
    {
        int n = sim.GridSize;
        for (int i = 0; i < sim.SlotCount; i++)
            if (sim.Slots[i] is { Species: SpeciesIds.Bamboo, Column: true } p && p.Pane == paneId && sim.AnchorOf(i) == i)
                return (i % n, i / n);
        var pane = sim.Campaign.Panes.FirstOrDefault(p => p.Id == paneId);
        if (pane == null) return null;
        var (x, y) = pane.Marker is [var mx, var my] ? (mx, my) : (pane.X, pane.Y);
        return x < n && y < n ? (x, y) : null;
    }

    /// <summary>Cells the fern light passes, from the cell after the fern to the end of its band.</summary>
    private static IEnumerable<int> FernCells(LevelSimulation sim)
    {
        int n = sim.GridSize;
        foreach (var (from, to, _) in sim.Light.FernBands)
        {
            int dx = Math.Sign(to % n - from % n), dy = Math.Sign(to / n - from / n);
            for (int x = from % n + dx, y = from / n + dy; x >= 0 && y >= 0 && x < n && y < n; x += dx, y += dy)
            {
                yield return y * n + x;
                if (y * n + x == to) break;
            }
        }
    }

    /// <summary>
    /// Plant shadows (lookdev): each plant's picture laid flat on the soil from its foot, away from the
    /// light it stands in (toward the camera side), long and dark in light, short and faint in the dark.
    /// Sunlight throws them away from the sun.
    /// </summary>
    private void DrawShadows()
    {
        long __probe = PerfProbe.Start();
        try {
        if (_sim is not { } sim) return;
        foreach (var (slot, view) in _plants.Concat(_remains))
        {
            if (!view.Visible || view.Index < PlantSprite.Seedling || view.Index >= view.Kind.Art.Length) continue;
            var tex = view.Kind.Art[view.Index];
            var ground = view.Kind.Profiles[view.Index][0];
            float s = 1.05f / view.Kind.CellPx;
            float x0 = -ground.X * s, x1 = (tex.GetWidth() - ground.X) * s;
            float h = ground.Y * s * view.Stretch;
            if (view.RigDrawsBody)
            {
                // 迭代 3: the bamboo drawn from code casts a long thin culm-and-tufts shadow (BambooPaint.Shadow), not the
                // old one-cell picture's; the vine on it casts none of its own.
                if (!BambooPaint.On || view.RigTop <= 0) continue;
                tex = BambooPaint.Shadow;
                ground = ground with { X = tex.GetWidth() * .5f, Y = tex.GetHeight() };
                x0 = -.3f; x1 = .3f;
                h = Mathf.Min(view.RigTop * .55f, 3.2f) / .7f;
            }
            float lit = view.LightNow;
            var foot3 = FootCenter(sim, slot, -ChamberView.PitDepth);
            var at = new Vector2(foot3.X, foot3.Z);
            Vector2 dir;
            if (view.SkyTarget > .5f) dir = new Vector2(.42f, .5f).Normalized();
            else if (lit > .01f)
            {
                var from = _view.BeamCenter;
                foreach (var c in _view.AuxCenters) if (c.DistanceSquaredTo(at) < from.DistanceSquaredTo(at)) from = c;
                var away = (at - from).LengthSquared() > 1e-4f ? (at - from).Normalized() : Vector2.Zero;
                dir = (away * .45f + new Vector2(.4f, .8f)).Normalized();
            }
            else dir = new Vector2(.35f, 1).Normalized();
            var perp = new Vector2(-dir.Y, dir.X);
            if (perp.X < 0) perp = -perp;
            float length = h * (lit > .01f ? .7f : .3f);
            var b0 = foot3 + new Vector3(0, .004f, .06f);
            Vector3 P(Vector2 v) => b0 + new Vector3(v.X, 0, v.Y);
            var a = P(perp * x0); var b = P(perp * x1);
            var d = new Vector3(dir.X, 0, dir.Y) * length;
            float vbase = ground.Y / tex.GetHeight();
            float strength = Mathf.Lerp(.45f, 1f, lit) * view.Modulate.A;
            var color = new Color(1, 1, 1, strength);
            _shadowLayer.DrawPrimitive(
                new[] { _view.Screen(a + d), _view.Screen(b + d), _view.Screen(b), _view.Screen(a) },
                new[] { color, color, color, color },
                new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, vbase), new Vector2(0, vbase) },
                tex);
        }
            } finally { PerfProbe.Stop("overlay.Shadows", __probe); }
    }

    /// <summary>
    /// 迭代 3 (the painted plants' pictures stop at the soil line, so they looked set on the soil rather than in it):
    /// a soft dark oval on the soil round each plant's foot, wider for grown plants, a little weaker in the light.
    /// 《Hollow Knight》 and 《Gris》 seat every prop with a dark pool at its base.
    /// </summary>
    private void DrawContacts()
    {
        long __probe = PerfProbe.Start();
        try {
        if (!SoilContactOn || _sim is not { } sim) return;
        foreach (var (slot, view) in _plants.Concat(_remains))
        {
            if (!view.Visible || view.Index < PlantSprite.Seedling) continue;
            bool grown = view.Index >= PlantSprite.Normal && view.Index != PlantSprite.Remains;
            float r = grown ? .36f : .2f;
            float rz = r * .8f;
            var foot = FootCenter(sim, slot, -ChamberView.PitDepth) + new Vector3(0, .004f, .02f);
            float strength = Mathf.Lerp(.62f, .42f, view.LightNow) * view.Modulate.A;
            var color = new Color(.01f, .012f, .025f, strength);
            _contactLayer.DrawPrimitive(
                new[] { _view.Screen(foot + new Vector3(-r, 0, -rz)), _view.Screen(foot + new Vector3(r, 0, -rz)),
                        _view.Screen(foot + new Vector3(r, 0, rz)), _view.Screen(foot + new Vector3(-r, 0, rz)) },
                new[] { color, color, color, color },
                new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) },
                Soft);
        }
            } finally { PerfProbe.Stop("overlay.Contacts", __probe); }
    }

    /// <summary>Light drawn over the plants: the fern's refracted ray and glowing lantern bulbs.</summary>
    private void DrawGlows()
    {
        long __probe = PerfProbe.Start();
        try {
        if (_sim is not { } sim) return;
        float t = Time.GetTicksMsec() / 1000f;
        int n = sim.GridSize;
        foreach (var (from, to, _) in sim.Light.FernBands)
            DrawFernRay(sim, from, to, t);
        foreach (var (from, to) in BorrowLinks)
            DrawBorrow(sim, from, to, t);
        for (int c = 0; c < sim.SlotCount; c++)
        {
            if (sim.Slots[c] is not { Species: SpeciesIds.Lantern, Wilted: false } lantern || lantern.Charge <= 0 ||
                lantern.Stage < GrowthStage.Normal || !_plants.TryGetValue(c, out var view)) continue;
            bool glowing = false;
            for (int k = 0; k < n * n && !glowing; k++)
                glowing = sim.Light.Glow[k] && Math.Abs(k % n - c % n) <= 1 && Math.Abs(k / n - c / n) <= 1 && k != c;
            if (!glowing) continue;
            float cell = _view.CellPixels(c);
            var bulb = view.Position - new Vector2(0, view.VisibleHeight(view.Index) * .62f);
            float pulse = .85f + .15f * Mathf.Sin(t * 1.7f + c);
            float r = cell * .55f * pulse;
            _glowLayer.DrawTextureRect(Soft, new Rect2(bulb - Vector2.One * r, Vector2.One * r * 2), false, new Color(1f, .62f, .25f, .5f));
            _glowLayer.DrawTextureRect(Soft, new Rect2(bulb - Vector2.One * r * .35f, Vector2.One * r * .7f), false, new Color(1f, .9f, .6f, .55f));
        }
            } finally { PerfProbe.Stop("overlay.Glows", __probe); }
    }

    /// <summary>
    /// 青形借光: a low arc of pale light lifts off the strongly lit cell next to the cyan pansy and settles
    /// into its flowers, with motes running along it, so the player sees where its light comes from.
    /// </summary>
    private void DrawBorrow(LevelSimulation sim, int from, int to, float t)
    {
        var a = _view.Screen(_view.CellCenter(from, -ChamberView.PitDepth * .5f));
        var b = PlantAnchor(to);
        var c = (a + b) * .5f + new Vector2(0, -_view.CellPixels(to) * .45f);
        Vector2 At(float u) => (1 - u) * (1 - u) * a + 2 * (1 - u) * u * c + u * u * b;
        float w = _view.CellPixels(to) * .035f;
        var color = new Color(.75f, .95f, 1f);
        var prev = a;
        for (int i = 1; i <= 24; i++)
        {
            float u = i / 24f;
            var p = At(u);
            float fade = Mathf.Sin(u * Mathf.Pi) * .7f + .3f;
            _glowLayer.DrawLine(prev, p, color with { A = .12f * fade }, w * 4, true);
            _glowLayer.DrawLine(prev, p, color with { A = .38f * fade }, w, true);
            prev = p;
        }
        for (int k = 0; k < 4; k++)
        {
            float u = Mathf.PosMod(t * .6f + k * .25f, 1f);
            var p = At(u);
            float r = w * (2.2f + 1.2f * Mathf.Sin(u * Mathf.Pi));
            _glowLayer.DrawTextureRect(Soft, new Rect2(p - Vector2.One * r, Vector2.One * r * 2), false, color with { A = .7f * Mathf.Sin(u * Mathf.Pi) });
        }
        // A soft glow where it arrives.
        float g = _view.CellPixels(to) * .38f * (.9f + .1f * Mathf.Sin(t * 2.4f));
        _glowLayer.DrawTextureRect(Soft, new Rect2(b - Vector2.One * g, Vector2.One * g * 2), false, color with { A = .22f });
    }

    /// <summary>
    /// 折光蕨: a ray leaves the fern at stem height and runs along its row to the field's edge. It is
    /// as bright as the tier each cell gets, so it visibly steps down behind every plant it passes,
    /// with a small flare where it goes through one. Thin cool and warm fringes say it was bent.
    /// </summary>
    private void DrawFernRay(LevelSimulation sim, int from, int to, float t)
    {
        int n = sim.GridSize;
        int dx = Math.Sign(to % n - from % n), dy = Math.Sign(to / n - from / n);
        const float height = .1f;
        Vector2 At(float x, float y) => _view.Screen(CellPoint(sim, x, y, height - ChamberView.PitDepth));
        float cell = _view.CellPixels(from);
        var prev = At(from % n + dx * .15f, from / n + dy * .15f);
        // A bright knot where the light turns inside the fern.
        _glowLayer.DrawTextureRect(Soft, new Rect2(prev - Vector2.One * cell * .3f, Vector2.One * cell * .6f), false, new Color(.95f, 1f, .85f, .55f));
        int x = from % n, y = from / n;
        while (true)
        {
            int cx = x + dx, cy = y + dy;
            if (cx < 0 || cy < 0 || cx >= n || cy >= n) break;
            int c = cy * n + cx;
            // Squared, so each tier lost behind a plant is a clear step down.
            float f = Mathf.Pow(LightFactor(sim.Light.Tier[c]), 1.6f);
            bool last = c == to;
            var end = At(cx + (last ? dx * .5f : 0), cy + (last ? dy * .5f : 0));
            if (f > 0)
            {
                var dir = (end - prev).Normalized();
                var side = dir.Orthogonal();
                float w = cell * (.025f + .03f * f);
                _glowLayer.DrawLine(prev, end, new Color(.9f, .95f, .8f, .08f * f), w * 6, true);
                _glowLayer.DrawLine(prev + side * w * 1.2f, end + side * w * 1.2f, new Color(.4f, .8f, 1f, .2f * f), w * .6f, true);
                _glowLayer.DrawLine(prev - side * w * 1.2f, end - side * w * 1.2f, new Color(1f, .6f, .45f, .16f * f), w * .6f, true);
                _glowLayer.DrawLine(prev, end, new Color(1f, 1f, .9f, .42f * f), w, true);
                // Light running along the ray.
                for (int k = 0; k < 2; k++)
                {
                    float u = Mathf.PosMod(t * .9f + k * .5f + c * .37f, 1f);
                    var spark = prev.Lerp(end, u);
                    _glowLayer.DrawTextureRect(Soft, new Rect2(spark - Vector2.One * w * 1.6f, Vector2.One * w * 3.2f), false, new Color(1, 1, .9f, .5f * f));
                }
            }
            if (sim.AnchorOf(c) >= 0 && sim.Slots[sim.AnchorOf(c)] != null && f > 0)
                _glowLayer.DrawTextureRect(Soft, new Rect2(At(cx, cy) - Vector2.One * cell * .22f, Vector2.One * cell * .44f), false, new Color(1f, .95f, .8f, .4f * f));
            prev = end;
            x = cx; y = cy;
            if (last) break;
        }
    }

    private void DrawFieldLabels()
    {
        long __probe = PerfProbe.Start();
        try {
        if (_sim is not { } sim || HideLabels) return;
        int n = sim.GridSize;
        for (int i = 0; i < n && CoordinateAlpha > 0; i++)
        {
            // 迭代 1: the numbers stand off the field by most of a cell, so the leaves of column A and the
            // labels under its pits (标记格) no longer cover them.
            var row = _view.PitOutline(i * n, .4f);
            // Column letters along the front edge, where tall plants of the back row cannot cover them.
            var front = _view.PitOutline((n - 1) * n + i);
            // With the camera turned or near, the letters stay above the bottom buttons and the
            // numbers right of the journal tab and under the top bar.
            var letter = (front[2] + front[3]) / 2 + Vector2.Down * 32;
            LabelAt(((char)('A' + i)).ToString(), letter with { Y = Mathf.Min(letter.Y, Size.Y - 98) }, 18, CoordinateAlpha);
            var number = (row[0] + row[3]) / 2 + Vector2.Left * 14;
            LabelAt((i+1).ToString(), new Vector2(Mathf.Max(number.X, 64), Mathf.Clamp(number.Y, 124, Size.Y - 98)), 18, CoordinateAlpha);
        }
        foreach (var pane in sim.Campaign.Panes)
        {
            if (pane.X >= n || pane.Y >= n) continue;
            int slot = pane.Y * n + pane.X;
            bool reserved = sim.IsReserved(slot);
            if (!reserved && !(ShowPanes && sim.IsPaneBroken(pane.Id))) continue;
            string text = sim.IsPaneBroken(pane.Id) ? $"破口 {pane.Id}"
                : reserved ? $"标记格 · {pane.Nodes} 节" : $"玻璃 · {pane.Nodes} 节";
            var pit = _view.PitOutline(slot);
            LabelAt(text, (pit[2] + pit[3]) / 2, 14);
        }
        DrawFogCountdowns(sim);
            } finally { PerfProbe.Stop("overlay.Labels", __probe); }
    }

    /// <summary>
    /// 迭代 2: 「迷雾 n 秒」 used to sit straight above the vent, under the status bars and on the row numbers.
    /// Now it stands off the field, away from its middle, on a small dark plate above everything on the field
    /// (like the off-screen markers of 《Into the Breach》: the warning never shares a spot with a unit's health).
    /// </summary>
    private void DrawFogCountdowns(LevelSimulation sim)
    {
        int n = sim.GridSize;
        var middle = _view.Screen(CellPoint(sim, (n - 1) * .5, (n - 1) * .5));
        float blink = (Time.GetTicksMsec() / 250) % 2 == 0 ? 1 : .55f;
        foreach (var pressure in sim.Pressures)
            foreach (var area in pressure.Areas)
            {
                if (!area.Warning) continue;
                var vent = _view.Screen(CellPoint(sim, area.X, area.Y));
                var away = vent - middle;
                away = away.LengthSquared() < 1 ? Vector2.Up : away.Normalized();
                string text = $"迷雾 {Math.Ceiling(area.SecondsLeft):0} 秒";
                const int size = 16;
                var dims = _serif.GetStringSize(text, HorizontalAlignment.Left, -1, size);
                // Far enough out that the plate clears the vent dot whichever side it is on.
                var at = vent + away * (18 + Mathf.Abs(away.X) * dims.X * .5f + Mathf.Abs(away.Y) * 12);
                var plate = new Rect2(at - new Vector2(dims.X * .5f + 10, 13), new Vector2(dims.X + 20, 26));
                _lettering.DrawRect(plate, ChamberStyle.Deep(.78f));
                _lettering.DrawRect(plate, ChamberStyle.Warn with { A = .55f * blink }, false, 1);
                var baseline = at + new Vector2(-dims.X * .5f, (_serif.GetAscent(size) - _serif.GetDescent(size)) / 2);
                _lettering.DrawString(_serif, baseline, text, HorizontalAlignment.Left, -1, size, ChamberStyle.Cream);
            }
    }

    private void LabelAt(string text, Vector2 at, int size, float alpha = 1)
    {
        float width = _serif.GetStringSize(text, HorizontalAlignment.Left, -1, size).X;
        var baseline = at + new Vector2(-width / 2, (_serif.GetAscent(size) - _serif.GetDescent(size)) / 2);
        _lettering.DrawStringOutline(_serif, baseline, text, HorizontalAlignment.Left, -1, size, 4, new Color(0, 0, 0, alpha));
        var cream = ChamberStyle.Cream;
        _lettering.DrawString(_serif, baseline, text, HorizontalAlignment.Left, -1, size, cream with { A = cream.A * alpha });
    }

    private void DrawPanes(LevelSimulation sim)
    {
        foreach (var pane in sim.Campaign.Panes)
        {
            if (pane.X >= sim.GridSize || pane.Y >= sim.GridSize) continue;
            bool broken = sim.IsPaneBroken(pane.Id);
            var a = _view.Screen(CellPoint(sim, pane.X - .5, pane.Y - .5));
            var b = _view.Screen(CellPoint(sim, pane.X + pane.Size - .5, pane.Y - .5));
            var c = _view.Screen(CellPoint(sim, pane.X + pane.Size - .5, pane.Y + pane.Size - .5));
            var d = _view.Screen(CellPoint(sim, pane.X - .5, pane.Y + pane.Size - .5));
            bool target = !broken && pane.Id == TargetPane;
            // A pane still whole shows only on the day it has to break (标记格到破顶日才显示).
            if (!broken && !target) continue;
            var color = broken ? new Color(1, .9f, .6f, .75f) : target ? new Color(.75f, .9f, 1, .95f) : new Color(.6f, .82f, 1, .55f);
            // Near and turned, a corner can fall behind the camera: no fill then.
            if (target && Geometry2D.TriangulatePolygon(new[] { a, b, c, d }).Length > 0)
                DrawColoredPolygon(new[] { a, b, c, d }, new Color(.6f, .82f, 1, .1f));
            Dashed(new[] { a, b, c, d }, color, broken ? 2.2f : target ? 2.4f : 1.4f);
        }
    }

    /// <summary>Fog: a dashed ring and blinking vent while it is announced, a grey area while it covers.</summary>
    private void DrawFog(LevelSimulation sim)
    {
        float blink = (Time.GetTicksMsec() / 250) % 2 == 0 ? 1 : .35f;
        foreach (var pressure in sim.Pressures)
            foreach (var area in pressure.Areas)
            {
                // The mist itself is drawn on the floor (chamber_floor fog_areas) and over the plants
                // (plant_lit fog); here only the vent and the countdown while it is announced.
                var vent = _view.Screen(CellPoint(sim, area.X, area.Y));
                // 迭代 2: the countdown itself is drawn with the field labels (DrawFogCountdowns), above the status bars.
                if (area.Warning) DrawCircle(vent, 6, ChamberStyle.Warn with { A = .8f * blink });
                else DrawCircle(vent, 5, FogColor with { A = .6f });
                EdgeHint(vent, area.Warning ? $"迷雾 {Math.Ceiling(area.SecondsLeft):0} 秒" : "迷雾",
                    area.Warning ? ChamberStyle.Warn with { A = .55f + .45f * blink } : FogColor);
            }
    }

    /// <summary>
    /// 12-07: the camera can be moved in, so something announced on the field may be out of the picture.
    /// Then an arrow at the edge of the screen points toward it, with a word.
    /// </summary>
    private void EdgeHint(Vector2 target, string text, Color color)
    {
        const float margin = 46;
        // The HUD sits in the four corners; keep the arrow clear of the top and bottom bands.
        var inside = new Rect2(margin, 96, Size.X - margin * 2, Size.Y - 96 - 120);
        if (inside.Grow(margin * .5f).HasPoint(target)) return;
        var center = inside.GetCenter();
        var dir = target - center;
        if (dir.LengthSquared() < 1) return;
        float t = Mathf.Min(inside.Size.X * .5f / Mathf.Max(Mathf.Abs(dir.X), .001f), inside.Size.Y * .5f / Mathf.Max(Mathf.Abs(dir.Y), .001f));
        var at = center + dir * t;
        var n = dir.Normalized();
        var side = new Vector2(-n.Y, n.X);
        DrawCircle(at - n * 2, 24, ChamberStyle.Deep(.72f));
        DrawArc(at - n * 2, 24, 0, Mathf.Tau, 40, color with { A = color.A * .7f }, 1.5f, true);
        DrawColoredPolygon(new[] { at + n * 16, at - n * 9 + side * 12, at - n * 3, at - n * 9 - side * 12 }, color);
        DrawCentered(text, at - n * 64 + new Vector2(0, 6), 17, color);
    }

    /// <summary>Cells lit by the lamp when its anchor sits at <paramref name="anchor"/>.</summary>
    public static IEnumerable<int> Footprint(LevelSimulation sim, System.Numerics.Vector2 anchor)
    {
        int n = sim.GridSize;
        var (dx, dy) = Step(sim.Direction);
        for (int k = 0; k < sim.Level.LightRange; k++)
        {
            int x = (int)anchor.X + dx * k, y = (int)anchor.Y + dy * k;
            if (x >= 0 && x < n && y >= 0 && y < n) yield return y * n + x;
        }
    }

    public static (int X, int Y) Step(BeamDirection direction) => LevelSimulation.Step(direction);

    private void DrawCentered(string text, Vector2 at, int size, Color color)
    {
        var dims = _serif.GetStringSize(text, HorizontalAlignment.Left, -1, size);
        DrawString(_serif, at + new Vector2(-dims.X * .5f, dims.Y * .3f), text, HorizontalAlignment.Left, -1, size, color);
    }

    /// <summary>
    /// Outline of a cell or pane (12-06): four corner brackets like the camera's viewfinder, a faint
    /// line between them and a soft glow, instead of the old debug-looking dashes.
    /// </summary>
    private void Dashed(Vector2[] corners, Color color, float width)
    {
        if (corners.Length == 4)
        {
            for (int i = 0; i < 4; i++)
            {
                Vector2 a = corners[i], b = corners[(i + 1) % 4], z = corners[(i + 3) % 4];
                DrawLine(a, b, color with { A = color.A * .22f }, width * .6f, true);
                foreach (var to in new[] { b, z })
                {
                    var end = a + (to - a) * .24f;
                    DrawLine(a, end, color with { A = color.A * .25f }, width * 3.2f, true);
                    DrawLine(a, end, color, width * 1.1f, true);
                }
            }
            return;
        }
        DashedLine(corners, color, width);
    }

    private void DashedLine(Vector2[] corners, Color color, float width)
    {
        const float dash = 9, gap = 6;
        for (int i = 0; i < corners.Length; i++)
        {
            Vector2 a = corners[i], b = corners[(i + 1) % corners.Length];
            float length = a.DistanceTo(b);
            if (length < .01f) continue;
            Vector2 dir = (b - a) / length;
            for (float t = 0; t < length; t += dash + gap)
                DrawLine(a + dir * t, a + dir * Mathf.Min(t + dash, length), color, width, true);
        }
    }

    /// <summary>Height of the plant above the soil, in screen pixels.</summary>
    private float PlantHeight(int slot) =>
        _plants.TryGetValue(slot, out var p) || _remains.TryGetValue(slot, out p) ? p.VisibleHeight(p.Index) : 0;

    /// <summary>Drop every plant without animating, e.g. when the level restarts.</summary>
    public void ResetPlants()
    {
        _pulseEnd = 0;
        _pulseTier = 0;
        Hover = -1;
        foreach (var child in GetChildren()) if (child is Sprite2D bud) bud.QueueFree();
        foreach (var p in _plants.Values.Concat(_dying).Concat(_remains.Values).Concat(_vines.Values)) p.QueueFree();
        _remains.Clear();
        _vines.Clear();
        _rigs.Clear();
        foreach (var b in _bars.Values.Concat(_fadingBars)) b.QueueFree();
        _plants.Clear();
        _dying.Clear();
        _bars.Clear();
        _fadingBars.Clear();
    }

    private void SyncBar(LevelSimulation sim, int slot, LevelPlant plant, PlantSprite view, bool lit, bool fresh)
    {
        if (!_bars.TryGetValue(slot, out var bar))
        {
            bar = new PlantStatusBar { Name = $"Bar{slot}" };
            _bars[slot] = bar;
            _barLayer.AddChild(bar);
            fresh = true;
        }
        bar.Visible = !plant.Column;
        bar.Anchor = view.Position;
        bar.Sync(plant, sim.Rules, lit, view.VisibleHeight(PictureOf(plant)), snap: fresh, PlantInfo.Goal(sim, plant));
        bar.Selected = Marked.Contains(slot) || slot == Selected;
        bar.ZIndex = slot == Selected ? sim.GridSize + 1 : bar.Selected ? sim.GridSize : _view.DepthRow(slot);
    }

    /// <summary>
    /// 迭代 1（参考《陷阵之志》每格一条血条、从不叠在一起）: on a crowded field a tall plant's bar used
    /// to land on the bar of the plant behind it. Going from the back of the picture to the front, a bar
    /// that would sit within <see cref="BarSpacing"/> of a bar behind it (and overlapping it sideways)
    /// is pushed down to just under it, never below its own soil. Uncrowded fields are left as they were.
    /// </summary>
    private void SpaceBars()
    {
        const float BarSpacing = PlantStatusBar.Height + 11;   // the bar, its wilt mark, a gap
        var bars = _bars.Values.Where(b => b.Visible && !b.Dying).OrderBy(b => b.Anchor.Y).ToList();
        var tops = new float[bars.Count];
        for (int i = 0; i < bars.Count; i++)
        {
            var bar = bars[i];
            float top = bar.NaturalTop, limit = float.NegativeInfinity;
            for (int j = 0; j < i; j++)
            {
                if (Mathf.Abs(bars[j].Anchor.X - bar.Anchor.X) >= PlantStatusBar.Width + 14) continue;
                if (top < tops[j] + BarSpacing) limit = Mathf.Max(limit, tops[j] + BarSpacing);
            }
            float lowest = bar.Anchor.Y - PlantStatusBar.Height - 4;
            if (limit > lowest) limit = lowest;
            bar.MinTop = limit;
            tops[i] = float.IsNegativeInfinity(limit) ? top : Mathf.Max(top, limit);
        }
    }

    /// <summary>The status bar over a slot, if a plant grows there (for tests).</summary>
    /// <summary>The feed's finish: 0 = the experiment's monitor picture, towards 1 the scan lines, grain and fringing ease off and the picture warms (破顶期, chamber_post.gdshader 「live」).</summary>
    public void SetFeedLive(float live)
    {
        ((ShaderMaterial)_post.Material).SetShaderParameter("live", live);
        // 迭代 5: the grade done by the pictures themselves and the 3D's colour correction follow it too.
        if (Mathf.IsEqualApprox(live, _feedLive)) return;
        _feedLive = live;
        RenderingServer.GlobalShaderParameterSet("feed_live", live);
        _view.SetFeedGrade(!GraphicsQuality.PostReadsScreen, live);
    }

    private float _feedLive;

    public PlantStatusBar? BarAt(int slot) => _bars.GetValueOrDefault(slot);

    private static int PictureOf(LevelPlant plant) =>
        plant.Wilted && plant.Stage != GrowthStage.Seed ? PlantSprite.Wilted : (int)plant.Stage;

    private string ArtFor(LevelSimulation sim, string species) => Species ?? PlantInfo.ArtOf(sim, species);

    /// <summary>Remains in a pit: the dying plant turns into them in place, or they appear (e.g. after a restart).</summary>
    private void SyncRemains(LevelSimulation sim, int slot, LevelRemains remains)
    {
        if (!_remains.TryGetValue(slot, out var view))
        {
            bool turning = _plants.Remove(slot, out view);
            if (!turning)
            {
                view = new PlantSprite { Name = $"Remains{slot}", Species = ArtFor(sim, remains.Species) };
                _plantLayer.AddChild(view);
            }
            else view!.Name = $"Remains{slot}";
            if (turning) PlantFaces.Mourn(slot, sim.GridSize);   // 追加版 拟人化: the neighbours turn toward it
            view!.Still = true;
            view.DarkSeed = false;
            view.Show(PlantSprite.Remains, animate: turning);
            _remains[slot] = view;
        }
        string art = ArtFor(sim, remains.Species);
        if (view!.Species != art) view.Species = art;
        view.Stretch = 1;
        view.Fit(_view.CellPixels(slot));
        Light(sim, view, slot, false, Giving);
        view.Position = _view.Screen(FootCenter(sim, slot, -ChamberView.PitDepth * .55f));
        view.ZIndex = _view.DepthRow(slot);
    }

    private void Light(LevelSimulation sim, PlantSprite view, int slot, bool column, bool dim = false)
    {
        // 迭代 6: while a bud is being given, what cannot take it is dimmed (like the untargetable cards of 《Slay the Spire》).
        view.Modulate = dim ? new Color(.42f, .44f, .5f) : Colors.White;
        // Plants: weaker tiers fall off faster than on the floor, so a plant in a beam stands clearly apart
        // from one in a lantern's or fern's light (strong 1, normal 0.45, weak 0.15).
        // Darkness toward the wilt line drains the plant's colour (蔫、缺光的表现); fog veils it.
        float starve = 0;
        if (sim.Slots[slot] is { } plant && !column)
            starve = plant.Wilted ? 1 : (float)Math.Clamp(plant.Darkness / sim.Rules.Stages[(int)plant.Stage].WiltAt, 0, 1);
        else if (sim.Remains[slot] != null) starve = 1;
        bool fog = sim.Pressures.Any(p => p.Covers(slot));
        float light = column ? 1 : Mathf.Pow(LightFactor(sim.TierOf(slot, sim.Light)), 1.7f);
        if (!column && PretendLight != null) light = PretendLight(slot);   // 追加版: the day-7 show's own light
        if (!column && PretendWilt != null) starve = Mathf.Max(starve, PretendWilt(slot));
        if (FloodLight != null)
        {
            float flood = FloodLight(slot);
            light = Mathf.Max(light, flood);
            if (sim.Slots[slot] is { Wilted: false }) starve *= 1 - flood;
            else if (sim.Slots[slot] != null && PretendUpright != null) starve *= 1 - Mathf.Clamp(PretendUpright(slot), 0, 1);   // 12-09: the ending; remains stay as they are
        }
        view.SetLight(light, sim.Light.Sky[slot], starve, fog ? 1 : 0);
    }

    /// <summary>The remains view in a slot, if any (for tests).</summary>
    public bool HasRemainsView(int slot) => _remains.ContainsKey(slot);

    private void SyncPlants(LevelSimulation sim)
    {
        long __probe = PerfProbe.Start();
        try {
        for (int slot = 0; slot < sim.SlotCount; slot++)
        {
            SyncVine(sim, slot);
            var plant = sim.Slots[slot];
            if (plant == null)
            {
                _pendingBounce.Remove(slot);
                if (sim.Remains[slot] is { } remains)
                    SyncRemains(sim, slot, remains);
                else
                {
                    // Gone (shovelled, harvested, remains cleared, or no remains rule): sink into the soil.
                    if (_plants.Remove(slot, out var gone) || _remains.Remove(slot, out gone))
                    {
                        gone.Die();
                        _dying.Add(gone);
                    }
                }
                if (_bars.Remove(slot, out var bar))
                {
                    bar.FadeOut();
                    _fadingBars.Add(bar);
                }
                continue;
            }
            if (_remains.Remove(slot, out var old)) old.QueueFree();
            string art = Species ?? PlantInfo.ArtOf(sim, plant);   // a pansy mother: the picture of its form
            // 折光蕨母体结过籽: the same plant with full, golden spore cases.
            if (Species == null && art == "fern" && plant is { Stage: GrowthStage.Mother, SeedsProduced: > 0 }) art = "fern_seeded";
            // Its turn progress shows on the petals; when the form changes PlantSprite plays the drawn opening.
            string? nextForm = Species == null && sim.FormOf(slot) is { } form
                ? art[..(art.LastIndexOf('_') + 1)] + ((OneBeam.Levels.Domain.PansyForm)(((int)form + 1) % 3)).ToString().ToLowerInvariant()
                : null;
            bool fresh = !_plants.TryGetValue(slot, out var view);
            if (fresh)
            {
                view = new PlantSprite { Name = $"Plant{slot}", Phase = slot * .731f, Species = art };
                _plants[slot] = view;
                _plantLayer.AddChild(view);
            }
            if (view!.Species != art) view.Species = art;
            view.SetTurn(nextForm == null ? 0 : (float)sim.TurnProgress(slot), nextForm);
            view.Stretch = 1; view.Nodes = plant.Nodes; view.Buds = plant.Buds;
            view.Fit(_view.CellPixels(slot));
            view.DarkSeed = plant.Wilted && plant.Stage == GrowthStage.Seed && !Upright(slot);
            bool pretendWilted = PretendWilt != null && plant.Stage != GrowthStage.Seed && !plant.Column && PretendWilt(slot) >= .5f;
            view.Show(pretendWilted ? PlantSprite.Wilted : Upright(slot) ? (int)plant.Stage : PictureOf(plant), animate: !fresh);   // 12-09: the ending stands wilted plants up
            bool lit = sim.TierOf(slot, sim.Light) >= LightTier.Normal;
            Light(sim, view, slot, plant.Column, Giving && !GiftTakes(sim, slot));
            view.Position = _view.Screen(FootCenter(sim, slot, -ChamberView.PitDepth * .55f));
            view.ZIndex = _view.DepthRow(slot);
            // 追加版 拟人化: from day 7 the plant has a face (PlantFaces); it looks toward the main light.
            PlantFaces.Tend(view, slot, sim.GridSize, sim.Level.Number, _view.Screen(new Vector3(_view.BeamCenter.X, 0, _view.BeamCenter.Y)));
            if (_pendingBounce.Remove(slot, out float bounce) && plant.Species != SpeciesIds.Bamboo) ActionFeedback.Bounce(view, bounce);
            if (Species == null && plant.Species == SpeciesIds.Bamboo) SyncRig(sim, slot, plant, view, fresh);
            if (sim.Vines[slot] == null) SyncBar(sim, slot, plant, view, lit, fresh);
        }
        SpaceBars();
        for (int i = _fadingBars.Count - 1; i >= 0; i--)
        {
            if (!_fadingBars[i].Finished) continue;
            _fadingBars[i].QueueFree();
            _fadingBars.RemoveAt(i);
        }
        for (int i = _dying.Count - 1; i >= 0; i--)
        {
            if (!_dying[i].Finished) continue;
            _dying[i].QueueFree();
            _dying.RemoveAt(i);
        }
            } finally { PerfProbe.Stop("overlay.SyncPlants", __probe); }
    }

    /// <summary>A vine on a column: drawn beside the column, taller as it climbs.</summary>
    private void SyncVine(LevelSimulation sim, int slot)
    {
        var vine = sim.Vines[slot];
        if (vine == null)
        {
            if (_vines.Remove(slot, out var gone)) { gone.Die(); _dying.Add(gone); }
            if (_rigs.TryGetValue(slot, out var bare) && IsInstanceValid(bare)) bare.ClearVine();
            return;
        }
        bool fresh = !_vines.TryGetValue(slot, out var view);
        if (fresh)
        {
            view = new PlantSprite { Name = $"Vine{slot}", Phase = slot * .53f, Species = ArtFor(sim, vine.Species) };
            _vines[slot] = view;
            _plantLayer.AddChild(view);
        }
        view!.Stretch = 1; view.Nodes = vine.Nodes; view.AerialRoots = vine.Nodes > (sim.Slots[slot]?.Nodes ?? 0);
        view.Fit(_view.CellPixels(slot));
        view.Show(PictureOf(vine), animate: !fresh);
        Light(sim, view, slot, false);
        view.Position = _view.Screen(FootCenter(sim, slot, -ChamberView.PitDepth * .55f) + new Vector3(.22f, 0, .2f));
        view.ZIndex = _view.DepthRow(slot) + 1;
        // 12-07: from the normal stage the column's BambooRig draws the vine winding up it.
        if (Species == null && _rigs.TryGetValue(slot, out var rig) && IsInstanceValid(rig))
        {
            view.Rigged = true;
            view.RiggedHeight = _view.CellPixels(slot) * .9f;
            double per = sim.Campaign.Get(vine.Species).Trait(TraitTypes.Climb)?["growthPerNode", 20] ?? 20;
            float climb = vine.Stage >= GrowthStage.Normal ? vine.Nodes + (float)Math.Clamp(vine.Growth / per, 0, 1) : 0;
            int cap = sim.VineCap(slot);
            rig.SetVine(view, climb, cap, vine.Wilted && !Upright(slot), sim.VineReachedLamp && vine.Nodes >= cap, fresh);
        }
        SyncBar(sim, slot, vine, view, false, fresh);
    }

    // ---- 窜天竹 / 菩提藤 drawn from code (BambooRig, 12-07) ------------------------------------
    private readonly Dictionary<int, BambooRig> _rigs = new();

    /// <summary>The column whose vine holds the lamp (the ending shots), if any.</summary>
    public BambooRig? EndingRig => _rigs.Values.FirstOrDefault(r => IsInstanceValid(r) && r.VineReached);

    private void SyncRig(LevelSimulation sim, int slot, LevelPlant plant, PlantSprite view, bool fresh)
    {
        if (!_rigs.TryGetValue(slot, out var rig) || !IsInstanceValid(rig) || rig.Host != view)
        {
            rig = new BambooRig { Name = "Rig", View = _view, Host = view };
            view.AddChild(rig);
            _rigs[slot] = rig;
            fresh = true;
        }
        view.Rigged = true;
        double per = sim.Campaign.Get(plant.Species).Trait(TraitTypes.Jointing)?["growthPerNode", 20] ?? 20;
        var pane = plant.Pane > 0 && plant.Day == sim.Level.Number ? sim.Campaign.Panes.FirstOrDefault(p => p.Id == plant.Pane) : null;
        int paneNodes = pane != null && !sim.IsPaneBroken(pane.Id) ? pane.Nodes : 0;
        bool lastPane = sim.Campaign.Panes.All(p => sim.IsPaneBroken(p.Id));
        rig.Sync(FootCenter(sim, slot, -ChamberView.PitDepth * .55f), plant.Nodes, (float)Math.Clamp(plant.Growth / per, 0, 1),
            paneNodes, plant.Column, (plant.Wilted && !Upright(slot)) || (!plant.Column && PretendWilt?.Invoke(slot) >= .5f), lastPane, slot * .731f, fresh);
    }
}
