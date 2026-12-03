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
        for (int i = 0; i < n; i++)
        {
            float x = i - (n - 1) * .5f;
            var top = _view.Screen(new Vector3(x, 0, -half - .2f));
            DrawCentered(((char)('A' + i)).ToString(), top, 24, ChamberStyle.Engrave);
            var left = _view.Screen(new Vector3(-half - .24f, 0, x));
            DrawCentered((i + 1).ToString(), left, 24, ChamberStyle.Engrave);
        }

        DrawLight(sim);
        if (ShowPanes) DrawPanes(sim);
        DrawFog(sim);
        for (int slot = 0; slot < sim.SlotCount; slot++)
            if (sim.IsReserved(slot))
            {
                Dashed(_view.PitOutline(slot, .02f), Colors.Gray, 1.8f);
                DrawCentered("保留", _view.Screen(_view.CellCenter(slot)), 14, Colors.LightGray);
            }

        if (sim.IsLampMoving && sim.Status == LevelRunStatus.Playing)
            foreach (int slot in Footprint(sim, sim.LampTarget))
                Dashed(_view.PitOutline(slot, .02f), gold with { A = .85f }, 2f);

        if (Shoveling && Hover >= 0 && !sim.IsPitEmpty(Hover))
            foreach (int c in sim.CellsOf(sim.AnchorOf(Hover)))
                Dashed(_view.PitOutline(c, .02f), ChamberStyle.Warn with { A = .9f }, 1.8f);

        if (Giving)
            for (int i = 0; i < sim.SlotCount; i++)
                if (sim.Slots[i] is { Column: false } || sim.Vines[i] != null)
                    foreach (int c in sim.CellsOf(i))
                        Dashed(_view.PitOutline(c, .02f), new Color(1, .86f, .4f, c == Hover ? .95f : .35f), 1.6f);

        if (Sowing && Hover >= 0) DrawSowing(sim, gold);

        foreach (int slot in Marked)
            if (slot != Selected) Dashed(_view.PitOutline(slot, .03f), gold with { A = .75f }, 1.8f);
        if (Selected >= 0)
            Dashed(_view.PitOutline(Selected, .03f), gold, 2.4f);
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
        DrawTextureRect(seed, new Rect2(at - new Vector2(px.X * .5f, px.Y * .85f), px), false, new Color(1, 1, 1, .45f));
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
            if (target) DrawColoredPolygon(new[] { a, b, c, d }, new Color(.6f, .82f, 1, .1f));
            Dashed(new[] { a, b, c, d }, color, broken ? 2.2f : target ? 2.4f : 1.4f);
            string label = broken ? $"破口 {pane.Id}" : $"玻璃 {pane.Id}　{pane.Nodes} 节";
            DrawCentered(label, (a + b + c + d) * .25f, 16, color);
        }
    }

    /// <summary>Fog: a dashed ring and blinking vent while it is announced, a grey area while it covers.</summary>
    private void DrawFog(LevelSimulation sim)
    {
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
                    Dashed(ring, FogColor with { A = .8f }, 1.8f);
                    DrawCircle(vent, 9, ChamberStyle.Warn with { A = .8f * blink });
                    DrawCentered($"迷雾 {Math.Ceiling(area.SecondsLeft):0} 秒", vent + new Vector2(0, -22), 16, FogColor);
                }
                else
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
        view.Position = _view.Screen(FootCenter(sim, slot, -ChamberView.PitDepth * .55f));
        view.ZIndex = slot / sim.GridSize;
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
        view.Position = _view.Screen(FootCenter(sim, slot, -ChamberView.PitDepth * .55f) + new Vector3(.22f, 0, .2f));
        view.ZIndex = slot / sim.GridSize + 1;
        SyncBar(sim, slot, vine, view, false, fresh);
    }
}
