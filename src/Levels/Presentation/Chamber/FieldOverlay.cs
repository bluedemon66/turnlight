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
    // Remains: the species' remains picture, still. A seed that died stays a dark seed.
    private readonly Dictionary<int, PlantSprite> _remains = new();
    private readonly Dictionary<int, PlantSprite> _vines = new();
    private static readonly Color RemainsTint = new(.42f, .36f, .31f);
    private static readonly Color LitTint = new(1.1f, 1.04f, .92f), DarkTint = new(.56f, .61f, .72f);
    private static readonly Color DirectTint = new(1.25f, 1.15f, .95f), WeakTint = new(.8f, .78f, .72f);
    private static readonly Color FogColor = new(.72f, .78f, .84f);
    private readonly Node2D _plantLayer = new() { Name = "Plants" };
    // Status bars sit above every plant (z 10+), front rows over back rows, the selected one on top.
    // The HUD (card, hints, corners) is a higher CanvasLayer, so it still covers them.
    private readonly Node2D _barLayer = new() { Name = "Bars", ZIndex = 10 };
    private readonly Dictionary<int, PlantStatusBar> _bars = new();
    private readonly List<PlantStatusBar> _fadingBars = new();
    private sealed class Wash(ColorRect surface)
    {
        public ColorRect Surface { get; } = surface;
        public float Age;
        public float Drying;
    }

    private readonly Dictionary<(int Pressure, double X, double Y, double Radius), Wash> _washes = new();
    private readonly List<(int Slot, ulong Start)> _rings = new();
    private Shader? _washShader;

    public bool RevealAll { get; set; }

    public void DevelopAt(int slot)
    {
        if (CyanoLook.On && slot >= 0) _rings.Add((slot, Time.GetTicksMsec()));
    }

    private Font _serif = null!;

    /// <summary>The pit whose card was opened last: its outline and status bar go on top.</summary>
    public int Selected { get; set; } = -1;
    /// <summary>Every pit with an open info card: each gets the gold outline and a fully opaque bar.</summary>
    public ISet<int> Marked { get; } = new HashSet<int>();
    public bool Sowing { get; set; }
    /// <summary>Species being sown (the preview picture and footprint).</summary>
    public string SowSpecies { get; set; } = SpeciesIds.Base;
    public bool Shoveling { get; set; }
    /// <summary>A bud is being given: plants that can take it are outlined.</summary>
    public bool Giving { get; set; }
    /// <summary>Debug (F3): draw every plant as this art set instead of its own species.</summary>
    public string? Species { get; set; }
    /// <summary>Show the glass panes and their nodes (from the breakthrough phase).</summary>
    public bool ShowPanes { get; set; }
    /// <summary>The pane the day's bamboo must break (K1: it lights up as the day opens); 0 for none.</summary>
    public int TargetPane { get; set; }
    public int Hover { get; private set; } = -1;

    public void Setup(ChamberView view, Font serif)
    {
        _view = view;
        _serif = serif;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        AddChild(_plantLayer);
        AddChild(_barLayer);
        MouseExited += () => Hover = -1;
    }

    public void Render(LevelSimulation sim)
    {
        _sim = sim;
        SyncPlants(sim);
        if (CyanoLook.On)
        {
            SyncPrintLight(sim);
            SyncWashes(sim, (float)GetProcessDeltaTime());
        }
        QueueRedraw();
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

    public override void _GuiInput(InputEvent input)
    {
        if (input is InputEventMouseMotion motion)
        {
            Hover = _view.SlotAt(motion.Position);
            QueueRedraw();
        }
        else if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } button)
        {
            int slot = _view.SlotAt(button.Position);
            if (slot >= 0)
            {
                SlotPressed?.Invoke(slot);
                AcceptEvent();
            }
        }
    }

    public override void _Draw()
    {
        if (_sim is not { } sim) return;
        int n = sim.GridSize;
        float half = n * .5f;
        var gold = ChamberStyle.Gold;
        var warm = CyanoLook.On ? CyanoLook.Warm : gold;
        if (CyanoLook.On)
        {
            if (sim.Level.Phase == LevelPhases.Experiment) DrawBlueprintNotes(sim);
            DrawPlantShadows(sim);
            DrawDevelopingRings(sim);
        }
        for (int i = 0; i < n; i++)
        {
            float x = i - (n - 1) * .5f;
            var top = _view.Screen(new Vector3(x, 0, -half - .2f));
            DrawCentered(((char)('A' + i)).ToString(), top, 24, Inscription(ChamberStyle.Engrave, Hover >= 0 && Hover % n == i, !ShowPanes ? .55f : .31f));
            var left = _view.Screen(new Vector3(-half - .24f, 0, x));
            DrawCentered((i + 1).ToString(), left, 24, Inscription(ChamberStyle.Engrave, Hover >= 0 && Hover / n == i, !ShowPanes ? .55f : .31f));
        }

        if (!CyanoLook.On) DrawLight(sim);
        if (ShowPanes) DrawPanes(sim);
        DrawFog(sim);
        for (int slot = 0; slot < sim.SlotCount; slot++)
            if (sim.IsReserved(slot))
            {
                Dashed(_view.PitOutline(slot, .02f), CyanoLook.On ? CyanoLook.Pale with { A = .55f } : Colors.Gray, 1.8f);
                DrawCentered("保留", _view.Screen(_view.CellCenter(slot)), 14, Inscription(Colors.LightGray, Hover == slot));
            }

        if (sim.IsLampMoving && sim.Status == LevelRunStatus.Playing)
            foreach (int slot in Footprint(sim, sim.LampTarget))
                Dashed(_view.PitOutline(slot, .02f), warm with { A = .85f }, 2f);

        if (Shoveling && Hover >= 0 && !sim.IsPitEmpty(Hover))
            foreach (int c in sim.CellsOf(sim.AnchorOf(Hover)))
                Dashed(_view.PitOutline(c, .02f), ChamberStyle.Warn with { A = .9f }, 1.8f);

        if (Giving)
            for (int i = 0; i < sim.SlotCount; i++)
                if (sim.Slots[i] is { Column: false } || sim.Vines[i] != null)
                    foreach (int c in sim.CellsOf(i))
                        Dashed(_view.PitOutline(c, .02f), (CyanoLook.On ? CyanoLook.Warm : new Color(1, .86f, .4f)) with { A = c == Hover ? .95f : .35f }, 1.6f);

        if (Sowing && Hover >= 0) DrawSowing(sim, gold);

        foreach (int slot in Marked)
            if (slot != Selected) Dashed(_view.PitOutline(slot, .03f), warm with { A = .75f }, 1.8f);
        if (Selected >= 0)
            Dashed(_view.PitOutline(Selected, .03f), warm, 2.4f);
    }

    private void DrawSowing(LevelSimulation sim, Color gold)
    {
        var def = sim.Campaign.Get(SowSpecies);
        if (def.OnColumn)
        {
            int column = sim.AnchorOf(Hover);
            if (sim.IsReserved(Hover) && (column < 0 || sim.Slots[column] is not { Column: true }))
            {
                Dashed(_view.PitOutline(Hover, .02f), ChamberStyle.Warn, 2);
                return;
            }
            if (column >= 0 && sim.Slots[column] is { Column: true } && sim.Vines[column] == null)
                foreach (int c in sim.CellsOf(column)) Dashed(_view.PitOutline(c, .02f), gold with { A = .8f }, 1.6f);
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
                fits &= sim.IsPitEmpty(c) && !sim.IsReserved(c);
            }
        foreach (int c in cells) Dashed(_view.PitOutline(c, .02f), fits ? gold with { A = .7f } : ChamberStyle.Warn with { A = .6f }, 1.6f);
        if (!fits) return;
        float h = _view.CellPixels(Hover) * .32f;
        var seed = PlantCatalog.Get(PlantInfo.ArtOf(sim, SowSpecies)).Art[PlantSprite.Seed];
        var px = new Vector2(h * seed.GetWidth() / seed.GetHeight(), h);
        var at = _view.Screen(_view.CellCenter(Hover, -ChamberView.PitDepth));
        DrawTextureRect(seed, new Rect2(at - new Vector2(px.X * .5f, px.Y * .85f), px), false, (CyanoLook.On ? CyanoLook.Pale : Colors.White) with { A = .45f });
    }

    /// <summary>Direct light under broken panes and the weak light of glowing lanterns, as a wash over the pits.</summary>
    private void DrawLight(LevelSimulation sim)
    {
        var field = sim.Light;
        for (int c = 0; c < sim.SlotCount; c++)
        {
            var tier = field.Tier[c];
            if (tier == LightTier.Direct || (tier == LightTier.Weak && field.Glow[c]))
                DrawColoredPolygon(_view.PitOutline(c, .04f), PlantInfo.TierColor(tier));
        }
    }

    private void DrawPanes(LevelSimulation sim)
    {
        foreach (var pane in sim.Campaign.Panes)
        {
            bool broken = sim.IsPaneBroken(pane.Id);
            var a = _view.Screen(CellPoint(sim, pane.X - .5, pane.Y - .5));
            var b = _view.Screen(CellPoint(sim, pane.X + pane.Size - .5, pane.Y - .5));
            var c = _view.Screen(CellPoint(sim, pane.X + pane.Size - .5, pane.Y + pane.Size - .5));
            var d = _view.Screen(CellPoint(sim, pane.X - .5, pane.Y + pane.Size - .5));
            bool target = !broken && pane.Id == TargetPane;
            var color = broken ? new Color(1, .9f, .6f, .75f) : target ? new Color(.75f, .9f, 1, .95f) : new Color(.6f, .82f, 1, .55f);
            if (CyanoLook.On) color = CyanoLook.Pale with { A = color.A };
            if (target) DrawColoredPolygon(new[] { a, b, c, d }, (CyanoLook.On ? CyanoLook.Pale : new Color(.6f, .82f, 1)) with { A = .1f });
            Dashed(new[] { a, b, c, d }, color, broken ? 2.2f : target ? 2.4f : 1.4f);
            string label = broken ? $"破口 {pane.Id}" : $"玻璃 {pane.Id}　{pane.Nodes} 节";
            DrawCentered(label, (a + b + c + d) * .25f, 16, Inscription(color, Hover >= 0 && Hover % sim.GridSize >= pane.X && Hover % sim.GridSize < pane.X + pane.Size
                && Hover / sim.GridSize >= pane.Y && Hover / sim.GridSize < pane.Y + pane.Size));
        }
    }

    /// <summary>Fog: a dashed ring and blinking vent while it is announced, a grey area while it covers.</summary>
    private void DrawFog(LevelSimulation sim)
    {
        var fogInk = CyanoLook.On ? CyanoLook.Pale : FogColor;
        float blink = (Time.GetTicksMsec() / 250) % 2 == 0 ? 1 : .35f;
        foreach (var pressure in sim.Pressures)
            foreach (var area in pressure.Areas)
            {
                var ring = new Vector2[40];
                for (int k = 0; k < ring.Length; k++)
                {
                    double t = k * Math.Tau / ring.Length;
                    ring[k] = _view.Screen(CellPoint(sim, area.X + area.Radius * Math.Cos(t), area.Y + area.Radius * Math.Sin(t)));
                }
                var vent = _view.Screen(CellPoint(sim, area.X, area.Y));
                if (area.Warning)
                {
                    Dashed(ring, fogInk with { A = .8f }, 1.8f);
                    if (CyanoLook.On)
                    {
                        DrawCircle(vent, 6, fogInk with { A = .60f * blink }, antialiased: true);
                        DrawColoredPolygon(new[] { vent + new Vector2(-5, -2), vent + new Vector2(0, -11),
                            vent + new Vector2(5, -2) }, fogInk with { A = .60f * blink });
                    }
                    else DrawCircle(vent, 9, ChamberStyle.Warn with { A = .8f * blink });
                    DrawCentered($"迷雾 {Math.Ceiling(area.SecondsLeft):0} 秒", vent + new Vector2(0, -22), 16, fogInk);
                }
                else if (!CyanoLook.On)
                {
                    for (int c = 0; c < sim.SlotCount; c++)
                        if (pressure.Covers(c)) DrawColoredPolygon(_view.PitOutline(c, .06f), FogColor with { A = .2f });
                    Dashed(ring, FogColor with { A = .55f }, 1.2f);
                    DrawCircle(vent, 7, FogColor with { A = .7f });
                }
            }
    }

    /// <summary>Cells lit by the lamp when its anchor sits at <paramref name="anchor"/>.</summary>
    public static IEnumerable<int> Footprint(LevelSimulation sim, int anchor)
    {
        int n = sim.GridSize;
        var (dx, dy) = Step(sim.Direction);
        for (int k = 0; k < sim.Level.LightRange; k++)
        {
            int x = anchor % n + dx * k, y = anchor / n + dy * k;
            if (x >= 0 && x < n && y >= 0 && y < n) yield return y * n + x;
        }
    }

    public static (int X, int Y) Step(BeamDirection direction) => LevelSimulation.Step(direction);

    private Color Inscription(Color original, bool near, float idle = .55f) =>
        !CyanoLook.On ? original : CyanoLook.Pale with { A = near || Sowing || Shoveling ? 1 : idle };

    private void DrawBlueprintNotes(LevelSimulation sim)
    {
        var ink = CyanoLook.Pale with { A = .5f };
        foreach (var (key, text, side) in new[] { ("left", "V-L", -1), ("right", "V-R", 1) })
        {
            if (!sim.Campaign.Vents.TryGetValue(key, out var vent)) continue;
            var at = _view.Screen(CellPoint(sim, vent[0], vent[1]));
            var label = new Vector2(Mathf.Clamp(at.X + side * 38, 68, Size.X - 68), at.Y - 32);
            DrawLine(at, label - new Vector2(side * 15, 0), ink, 1, true);
            DrawCentered(text, label, 12, ink);
        }
        var ring = _view.Screen(new Vector3(0, 0, -ChamberView.DomeRadius));
        var labelAt = ring + new Vector2(136, -15);
        DrawLine(ring, labelAt - new Vector2(27, 0), ink, 1, true);
        DrawCentered("Ø 12 000", labelAt, 12, ink);
        var center = new Vector2(Size.X * .5f, Mathf.Min(Size.Y - 102, _view.Screen(CellPoint(sim, 2, 4.55)).Y));
        var left = center - new Vector2(119, 0);
        var right = center + new Vector2(119, 0);
        DrawLine(left, center - new Vector2(49, 0), ink, 1, true);
        DrawLine(center + new Vector2(49, 0), right, ink, 1, true);
        foreach (var end in new[] { left, right })
            DrawLine(end - Vector2.Down * 5, end + Vector2.Down * 5, ink, 1);
        DrawCentered("5 × 5　2 500", center, 12, ink);
    }

    private Vector2[] GroundEllipse(LevelSimulation sim, int slot, float radius, int segments)
    {
        var center = FootCenter(sim, slot, -ChamberView.PitDepth);
        var ring = new Vector2[segments];
        for (int i = 0; i < segments; i++)
        {
            float angle = i * Mathf.Tau / segments;
            ring[i] = _view.Screen(center + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * radius);
        }
        return ring;
    }

    private void DrawPlantShadows(LevelSimulation sim)
    {
        foreach (var (slot, sprite) in _plants)
        {
            if (sprite.Ghost || (!RevealAll && sim.TierOf(slot, sim.Light) < LightTier.Standard)) continue;
            for (int i = 0; i < 6; i++)
                DrawColoredPolygon(GroundEllipse(sim, slot, .30f - i * .035f, 20),
                    new Color(.18f, .09f, .04f, .094f * sprite.VisibleExposure));
        }
    }

    private void DrawDevelopingRings(LevelSimulation sim)
    {
        ulong now = Time.GetTicksMsec();
        _rings.RemoveAll(r => now - r.Start >= 500);
        foreach (var (slot, start) in _rings)
        {
            float t = (now - start) / 500f;
            var ring = GroundEllipse(sim, slot, Mathf.Lerp(.2f, .7f, t), 33);
            ring[^1] = ring[0];
            DrawPolyline(ring, CyanoLook.Warm with { A = (1 - t) * .85f }, 1.5f, true);
        }
    }

    private void SyncPrintLight(LevelSimulation sim)
    {
        float offset = (sim.GridSize - 1) * .5f;
        var direct = sim.Campaign.Panes.Where(p => sim.IsPaneBroken(p.Id)).Take(3)
            .Select(p => new Vector4(p.X - offset + (p.Size - 1) * .5f, p.Y - offset + (p.Size - 1) * .5f,
                p.Size * .5f, p.Size * .5f)).ToArray();
        var weak = Enumerable.Range(0, sim.SlotCount).Where(sim.IsGlowing).Take(8)
            .Select(slot =>
            {
                var center = FootCenter(sim, slot, 0);
                return new Vector4(center.X, center.Z, 1.5f, 0);
            }).ToArray();
        _view.SetPrintLight(direct, weak);
    }

    private void SyncWashes(LevelSimulation sim, float delta)
    {
        var active = new HashSet<(int, double, double, double)>();
        int index = 0;
        foreach (var pressure in sim.Pressures)
        {
            foreach (var area in pressure.Areas)
            {
                if (area.Warning) continue;
                var key = (index, area.X, area.Y, area.Radius);
                active.Add(key);
                if (!_washes.TryGetValue(key, out var wash))
                {
                    _washShader ??= GD.Load<Shader>("res://shaders/cyano_wash.gdshader");
                    var material = new ShaderMaterial { Shader = _washShader };
                    material.SetShaderParameter("grain", CyanoLook.Grain);
                    var surface = new ColorRect { Material = material, MouseFilter = MouseFilterEnum.Ignore, ZIndex = 8 };
                    AddChild(surface);
                    _washes[key] = wash = new Wash(surface);
                }
                wash.Drying = 0;
            }
            index++;
        }

        foreach (var (key, wash) in _washes.ToArray())
        {
            if (active.Contains(key)) wash.Age = Mathf.Min(1.2f, wash.Age + delta);
            else wash.Drying += delta;
            if (wash.Drying >= 2)
            {
                wash.Surface.QueueFree();
                _washes.Remove(key);
                continue;
            }

            var center = _view.Screen(CellPoint(sim, key.X, key.Y));
            var right = _view.Screen(CellPoint(sim, key.X + key.Radius, key.Y));
            var back = _view.Screen(CellPoint(sim, key.X, key.Y - key.Radius));
            var front = _view.Screen(CellPoint(sim, key.X, key.Y + key.Radius));
            // Invert the ground-plane projection in the shader so the wet edge starts at the vent.
            float near = front.DistanceTo(center), far = back.DistanceTo(center);
            float perspective = (far - near) / Mathf.Max(.001f, far + near);
            var horizontal = right - center;
            var vertical = (front - center) * (1 + perspective);
            var extents = (horizontal.Abs() + vertical.Abs()) * (1.12f / Mathf.Max(.15f, 1 + perspective * 1.12f));
            wash.Surface.Position = center - extents;
            wash.Surface.Size = extents * 2;
            var material = (ShaderMaterial)wash.Surface.Material!;
            material.SetShaderParameter("axis_x", horizontal / extents);
            material.SetShaderParameter("axis_y", vertical / extents);
            material.SetShaderParameter("perspective", perspective);
            material.SetShaderParameter("spread", wash.Age / 1.2f);
            material.SetShaderParameter("drying", wash.Drying / 2);
        }
    }

    private void DrawCentered(string text, Vector2 at, int size, Color color)
    {
        var dims = _serif.GetStringSize(text, HorizontalAlignment.Left, -1, size);
        DrawString(_serif, at + new Vector2(-dims.X * .5f, dims.Y * .3f), text, HorizontalAlignment.Left, -1, size, color);
    }

    private void Dashed(Vector2[] corners, Color color, float width)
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
        foreach (var p in _plants.Values.Concat(_dying).Concat(_remains.Values).Concat(_vines.Values)) p.QueueFree();
        foreach (var wash in _washes.Values) wash.Surface.QueueFree();
        _washes.Clear();
        _rings.Clear();
        RevealAll = false;
        _remains.Clear();
        _vines.Clear();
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
        bar.ZIndex = slot == Selected ? sim.GridSize + 1 : bar.Selected ? sim.GridSize : slot / sim.GridSize;
    }

    /// <summary>The status bar over a slot, if a plant grows there (for tests).</summary>
    public PlantStatusBar? BarAt(int slot) => _bars.GetValueOrDefault(slot);

    private static int PictureOf(LevelPlant plant) =>
        plant.Wilted && plant.Stage != GrowthStage.Seed ? PlantSprite.Wilted : (int)plant.Stage;

    private string ArtFor(LevelSimulation sim, string species) => Species ?? PlantInfo.ArtOf(sim, species);

    private Color Tint(LevelSimulation sim, int anchor)
    {
        var tier = sim.TierOf(anchor, sim.Light);
        return tier switch
        {
            LightTier.Direct => DirectTint,
            LightTier.Standard => LitTint,
            LightTier.Weak => WeakTint,
            _ => DarkTint,
        };
    }

    /// <summary>Cyanotype trial: colour follows light and darkness instead of a tint (see <see cref="CyanoLook"/>).</summary>
    private void Cyano(LevelSimulation sim, PlantSprite view, LevelPlant plant, int slot)
    {
        if (!CyanoLook.On) return;
        var tier = sim.TierOf(slot, sim.Light);
        view.Modulate = Colors.White;
        view.Ghost = plant.Wilted && !RevealAll;
        view.Reveal = RevealAll;
        view.Washed = sim.CellsOf(slot).Any(sim.IsFogged);
        view.KeepGlow = plant.Species is SpeciesIds.Lantern or SpeciesIds.Sun or "pansy_b";
        view.Exposure = plant.Wilted ? 0 : CyanoLook.ExposureOf(plant.Column || tier >= LightTier.Standard,
            tier == LightTier.Weak, plant.Darkness, sim.Rules.Stages[(int)plant.Stage].WiltAt);
    }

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
            view!.Still = true;
            bool seed = remains.Stage == GrowthStage.Seed;
            view.DarkSeed = seed;
            view.Show(seed ? PlantSprite.Seed : PlantSprite.Remains, animate: turning);
            _remains[slot] = view;
        }
        string art = ArtFor(sim, remains.Species);
        if (view!.Species != art) view.Species = art;
        view.Stretch = 1;
        view.Fit(_view.CellPixels(slot));
        view.Modulate = view.DarkSeed ? RemainsTint : Tint(sim, slot);
        if (CyanoLook.On)
        {
            float alpha = Mathf.Clamp(.55f - .15f * (sim.Level.Number - remains.Day), .25f, .55f);
            view.Modulate = Colors.White with { A = alpha };
            view.Scale = new Vector2(1, .42f);
            view.Imprint = true;
            view.Exposure = 0;
            view.Ghost = true;
        }
        view.Position = _view.Screen(FootCenter(sim, slot, -ChamberView.PitDepth * .55f));
        view.ZIndex = CyanoLook.On ? -1 : slot / sim.GridSize;
        if (CyanoLook.On) view.Position += Vector2.Down * view.VisibleHeight(view.Index) * .21f;
    }

    /// <summary>The remains view in a slot, if any (for tests).</summary>
    public bool HasRemainsView(int slot) => _remains.ContainsKey(slot);

    private void SyncPlants(LevelSimulation sim)
    {
        for (int slot = 0; slot < sim.SlotCount; slot++)
        {
            SyncVine(sim, slot);
            var plant = sim.Slots[slot];
            if (plant == null)
            {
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
            string art = ArtFor(sim, plant.Species);
            bool fresh = !_plants.TryGetValue(slot, out var view);
            if (fresh)
            {
                view = new PlantSprite { Name = $"Plant{slot}", Phase = slot * .731f, Species = art };
                _plants[slot] = view;
                _plantLayer.AddChild(view);
            }
            if (view!.Species != art) view.Species = art;
            view.Stretch = PlantInfo.Stretch(plant);
            view.Fit(_view.CellPixels(slot));
            view.DarkSeed = plant.Wilted && plant.Stage == GrowthStage.Seed;
            view.Show(PictureOf(plant), animate: !fresh);
            bool lit = sim.TierOf(slot, sim.Light) >= LightTier.Standard;
            view.Modulate = plant.Column ? DirectTint : Tint(sim, slot);
            Cyano(sim, view, plant, slot);
            view.Position = _view.Screen(FootCenter(sim, slot, -ChamberView.PitDepth * .55f));
            view.ZIndex = slot / sim.GridSize;
            if (sim.Vines[slot] == null) SyncBar(sim, slot, plant, view, lit, fresh);
        }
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
    }

    /// <summary>A vine on a column: drawn beside the column, taller as it climbs.</summary>
    private void SyncVine(LevelSimulation sim, int slot)
    {
        var vine = sim.Vines[slot];
        if (vine == null)
        {
            if (_vines.Remove(slot, out var gone)) { gone.Die(); _dying.Add(gone); }
            return;
        }
        bool fresh = !_vines.TryGetValue(slot, out var view);
        if (fresh)
        {
            view = new PlantSprite { Name = $"Vine{slot}", Phase = slot * .53f, Species = ArtFor(sim, vine.Species) };
            _vines[slot] = view;
            _plantLayer.AddChild(view);
        }
        view!.Stretch = PlantInfo.Stretch(vine);
        view.Fit(_view.CellPixels(slot) * .8f);
        view.Show(PictureOf(vine), animate: !fresh);
        view.Modulate = DarkTint;
        Cyano(sim, view, vine, slot);
        view.Position = _view.Screen(FootCenter(sim, slot, -ChamberView.PitDepth * .55f) + new Vector3(.22f, 0, .2f));
        view.ZIndex = slot / sim.GridSize + 1;
        SyncBar(sim, slot, vine, view, false, fresh);
    }
}
