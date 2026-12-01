using System;
using System.Collections.Generic;
using System.Linq;

namespace OneBeam.Levels.Domain;

/// <summary>
/// A light source: writes the tier it gives into cells. Base sources (the lamp, direct light) run
/// first and pressures may weaken what they gave unless it is marked fog-proof; emitters (灯笼草,
/// later 三色堇乙, 折光蕨, 光络根) run after and see the result. Each cell keeps the strongest tier.
/// </summary>
public interface ILightSource
{
    bool Emitter { get; }
    void Emit(LevelSimulation sim, LightField field);
}

/// <summary>Light tiers per cell for one moment, plus which cells weak light from a plant reaches.</summary>
public sealed class LightField
{
    public LightTier[] Tier { get; }
    public bool[] FogProof { get; }
    public bool[] Glow { get; }
    public int Size { get; }

    public LightField(int gridSize)
    {
        Size = gridSize;
        Tier = new LightTier[gridSize * gridSize];
        FogProof = new bool[Tier.Length];
        Glow = new bool[Tier.Length];
    }

    public void Raise(int cell, LightTier tier, bool fogProof = false)
    {
        if (cell < 0 || cell >= Tier.Length) return;
        if (tier > Tier[cell]) { Tier[cell] = tier; FogProof[cell] = fogProof; }
        else if (tier == Tier[cell] && fogProof) FogProof[cell] = true;
    }
}

/// <summary>The experiment lamp: standard light over the ellipse (or the old line beam).</summary>
public sealed class LampSource : ILightSource
{
    public bool Emitter => false;
    public double X { get; set; }
    public double Y { get; set; }

    public void Emit(LevelSimulation sim, LightField field)
    {
        for (int i = 0; i < field.Tier.Length; i++)
            if (sim.InBeam(i, X, Y)) field.Raise(i, LightTier.Standard);
    }
}

/// <summary>Direct light under every broken pane; fog does not touch it.</summary>
public sealed class PaneSource : ILightSource
{
    public bool Emitter => false;

    public void Emit(LevelSimulation sim, LightField field)
    {
        foreach (var pane in sim.Campaign.Panes)
            if (sim.IsPaneBroken(pane.Id))
                for (int y = pane.Y; y < pane.Y + pane.Size; y++)
                    for (int x = pane.X; x < pane.X + pane.Size; x++)
                        if (x >= 0 && y >= 0 && x < field.Size && y < field.Size)
                            field.Raise(y * field.Size + x, LightTier.Direct, fogProof: true);
    }
}

/// <summary>
/// storeLight (灯笼草): a plant at or past FromStage, not wilted, with stored light, and not lit by
/// the lamp or the sky, gives weak light to the cells around it (radius in cells, not its own).
/// Fog does not weaken it. Which plants are glowing is remembered so their store drains.
/// </summary>
public sealed class StoredLightSource : ILightSource
{
    public bool Emitter => true;
    public HashSet<int> Glowing { get; } = new();

    public void Emit(LevelSimulation sim, LightField field)
    {
        Glowing.Clear();
        for (int slot = 0; slot < sim.SlotCount; slot++)
        {
            if (sim.Slots[slot] is not { } plant) continue;
            var trait = sim.Campaign.Get(plant.Species).Trait(TraitTypes.StoreLight);
            if (trait == null || plant.Wilted || plant.Charge <= 0 ||
                (int)plant.Stage < (int)trait["fromStage", 2]) continue;
            if (sim.TierOf(slot, field) >= LightTier.Standard) continue;
            Glowing.Add(slot);
            int r = (int)trait["radius", 1];
            bool self = trait["includeSelf", 0] > 0;
            int px = slot % field.Size, py = slot / field.Size;
            for (int y = py - r; y <= py + r; y++)
                for (int x = px - r; x <= px + r; x++)
                {
                    if (x < 0 || y < 0 || x >= field.Size || y >= field.Size || (!self && x == px && y == py)) continue;
                    int cell = y * field.Size + x;
                    field.Raise(cell, LightTier.Weak, fogProof: true);
                    field.Glow[cell] = true;
                }
        }
    }
}

/// <summary>
/// A pressure on the field (迷雾 now; 虫子 later): it has a schedule, a warning, an area, and
/// changes light or plants inside it. Pressures report what they do as events.
/// </summary>
public interface IPressure
{
    void Reset();
    /// <summary>Move the pressure's clock from <paramref name="from"/> to <paramref name="to"/> seconds of the day.</summary>
    void Advance(LevelSimulation sim, double from, double to, List<LevelEvent> events);
    /// <summary>Light a cell gets after this pressure (only for light that is not fog-proof).</summary>
    LightTier Filter(int cell, LightTier tier);
    /// <summary>The cell is inside the pressure's active area.</summary>
    bool Covers(int cell);
    IReadOnlyList<PressureArea> Areas { get; }
}

/// <summary>An area a pressure announces or covers now, for the interface.</summary>
public sealed record PressureArea(string Kind, double X, double Y, double Radius, bool Warning, double SecondsLeft, string? Vent);

/// <summary>
/// 迷雾 (关卡具体数值 4.2): warned WarningSeconds before, then for Seconds the cells within Radius of
/// the vent turn standard light into weak light. Darkness without light is not doubled.
/// </summary>
public sealed class FogPressure : IPressure
{
    private readonly LevelDefinition _day;
    private readonly int _size;
    private readonly List<(double Start, FogDefinition Fog, int Turn)> _fixed = new();
    private readonly Dictionary<(FogDefinition, int), (double X, double Y, string? Vent)> _sources = new();
    private readonly List<PressureArea> _areas = new();
    private readonly HashSet<int> _covered = new();

    public FogPressure(LevelDefinition day, int gridSize)
    {
        _day = day;
        _size = gridSize;
    }

    public IReadOnlyList<PressureArea> Areas => _areas;

    public void Reset()
    {
        _sources.Clear();
        _areas.Clear();
        _covered.Clear();
    }

    private double Seconds(double hour) => hour / 24 * _day.DurationSeconds;

    /// <summary>Every fog whose warning or cover overlaps [from, to].</summary>
    private IEnumerable<(double Start, FogDefinition Fog, int Turn)> Around(double from, double to)
    {
        foreach (var fog in _day.Fog)
        {
            double first = Seconds(fog.AtHour);
            if (fog.Every is { } every && every > 0)
            {
                int k0 = Math.Max(0, (int)Math.Floor((from - first - fog.Seconds) / every));
                for (int k = k0; ; k++)
                {
                    double start = first + k * every;
                    if (start - fog.WarningSeconds > to) break;
                    yield return (start, fog, k);
                }
            }
            else yield return (first, fog, 0);
        }
    }

    public void Advance(LevelSimulation sim, double from, double to, List<LevelEvent> events)
    {
        _areas.Clear();
        _covered.Clear();
        foreach (var (start, fog, turn) in Around(from, to))
        {
            double warn = start - fog.WarningSeconds, end = start + fog.Seconds;
            if (to <= warn || from > end) continue;
            var key = (fog, turn);
            if (!_sources.TryGetValue(key, out var source))
            {
                source = Resolve(sim, fog, turn);
                _sources[key] = source;
            }
            if (from <= warn && warn < to && fog.WarningSeconds > 0)
                events.Add(new LevelEvent(LevelEventKind.FogWarning, Text: source.Vent));
            if (from <= start && start < to) events.Add(new LevelEvent(LevelEventKind.FogStarted, Text: source.Vent));
            if (from <= end && end < to)
            {
                events.Add(new LevelEvent(LevelEventKind.FogCleared, Text: source.Vent));
                _sources.Remove(key);
                continue;
            }
            bool active = to > start;
            _areas.Add(new PressureArea("fog", source.X, source.Y, fog.Radius, !active, active ? end - to : start - to, source.Vent));
            if (!active) continue;
            for (int cell = 0; cell < _size * _size; cell++)
            {
                double dx = cell % _size - source.X, dy = cell / _size - source.Y;
                if (dx * dx + dy * dy <= fog.Radius * fog.Radius + 1e-6) _covered.Add(cell);
            }
        }
    }

    /// <summary>Where a fog comes from: its point, a vent (taking turns), or the vent nearest to a plant of a species.</summary>
    private (double X, double Y, string? Vent) Resolve(LevelSimulation sim, FogDefinition fog, int turn)
    {
        var vents = sim.Campaign.Vents;
        if (fog.At is { Length: 2 } at) return (at[0], at[1], null);
        if (fog.Near != null)
        {
            int target = sim.NewestOf(fog.Near);
            if (target >= 0 && vents.Count > 0)
            {
                var (cx, cy) = sim.CenterOf(target);
                var nearest = vents.OrderBy(v => (v.Value[0] - cx) * (v.Value[0] - cx) + (v.Value[1] - cy) * (v.Value[1] - cy)).First();
                return (nearest.Value[0], nearest.Value[1], nearest.Key);
            }
        }
        if (fog.Vents.Length > 0)
        {
            string name = fog.Vents[turn % fog.Vents.Length];
            if (vents.TryGetValue(name, out var p)) return (p[0], p[1], name);
        }
        var any = vents.FirstOrDefault();
        return any.Value is { } v ? (v[0], v[1], any.Key) : (-1, _size / 2, null);
    }

    public LightTier Filter(int cell, LightTier tier) =>
        _covered.Contains(cell) && tier == LightTier.Standard ? LightTier.Weak : tier;

    public bool Covers(int cell) => _covered.Contains(cell);
}
