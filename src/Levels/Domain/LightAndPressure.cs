using System;
using System.Collections.Generic;
using System.Linq;

namespace OneBeam.Levels.Domain;

/// <summary>
/// A light source: writes the tier it gives into cells. Base sources (the lamp, the sky under a
/// broken pane) run first and pressures may weaken what they gave unless it is marked fog-proof;
/// emitters (灯笼草, later 三色堇乙, 折光蕨) run after and see the result. Light a plant
/// stores or passes on comes out one tier lower. Each cell keeps the strongest tier.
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
    /// <summary>Cells under a broken pane (drawn apart from the lamp's light).</summary>
    public List<(int From, int To, LightTier Tier)> FernBands { get; } = new();
    /// <summary>青·借光: the cell of each cyan pansy that is borrowing → the lit cell it borrows from.</summary>
    public Dictionary<int, int> Borrow { get; } = new();
    public bool[] Sky { get; }
    public int Size { get; }

    public LightField(int gridSize)
    {
        Size = gridSize;
        Tier = new LightTier[gridSize * gridSize];
        FogProof = new bool[Tier.Length];
        Glow = new bool[Tier.Length];
        Sky = new bool[Tier.Length];
    }

    public void Raise(int cell, LightTier tier, bool fogProof = false)
    {
        if (cell < 0 || cell >= Tier.Length) return;
        if (tier > Tier[cell]) { Tier[cell] = tier; FogProof[cell] = fogProof; }
        else if (tier == Tier[cell] && fogProof) FogProof[cell] = true;
    }
}

/// <summary>The experiment lamp: strong light over the ellipse (or the old line beam).</summary>
public sealed class LampSource : ILightSource
{
    public bool Emitter => false;
    public double X { get; set; }
    public double Y { get; set; }

    public void Emit(LevelSimulation sim, LightField field)
    {
        for (int i = 0; i < field.Tier.Length; i++)
            if (sim.InBeam(i, X, Y) || sim.AuxiliaryCovers(i)) field.Raise(i, LightTier.Strong);
    }
}

/// <summary>Strong light under every broken pane; fog does not touch it.</summary>
public sealed class PaneSource : ILightSource
{
    public bool Emitter => false;

    public void Emit(LevelSimulation sim, LightField field)
    {
        foreach (var (x,y) in sim.Landings.Values)
        {
            int slot = y * field.Size + x;
            field.Raise(slot, LightTier.Strong, fogProof: true);
            field.Sky[slot] = true;
        }
    }
}

/// <summary>
/// storeLight (灯笼草): a plant at or past FromStage, not wilted, with stored light, and not in
/// strong light, gives light of EmitTier (normal: one tier below what it stored) to the cells
/// around it (radius in cells; only straight up, down, left and right when Cross; its own when IncludeSelf). Fog does not weaken it. Which plants are
/// glowing is remembered so their store drains.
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
            if (sim.TierOf(slot, field) >= LightTier.Strong) continue;
            Glowing.Add(slot);
            int r = (int)trait["radius", 1];
            var emit = (LightTier)Math.Clamp((int)trait["emitTier", 1], (int)LightTier.Weak, (int)LightTier.Normal);
            bool self = trait["includeSelf", 0] > 0, cross = trait["cross", 0] > 0;
            int px = slot % field.Size, py = slot / field.Size;
            for (int y = py - r; y <= py + r; y++)
                for (int x = px - r; x <= px + r; x++)
                {
                    if (x < 0 || y < 0 || x >= field.Size || y >= field.Size || (!self && x == px && y == py)) continue;
                    if (cross && x != px && y != py) continue;   // 上下左右 only
                    int cell = y * field.Size + x;
                    field.Raise(cell, emit, fogProof: true);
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
/// the vent lose two tiers of light (strong becomes weak). Unlit cells use the scheduled darkness multiplier.
/// </summary>
public sealed class FogPressure : IPressure
{
    private readonly LevelDefinition _day;
    private readonly int _size;
    // 迭代 12: from the campaign seed (and the day), so a test with a fixed campaign seed sees the same fog. A real
    // campaign's seed is itself random (LevelSimulation), so fog still differs from one run to the next. Not
    // HashCode.Combine below: .NET seeds that per process, so even a fixed seed gave other durations each run.
    private readonly int _durationSeed;
    private readonly Dictionary<(FogDefinition, int), (double X, double Y, string? Vent, double End)> _sources = new();
    private readonly List<PressureArea> _areas = new();
    private readonly Dictionary<int,double> _covered = new();
    public double DarkMultiplier(int cell) => _covered.GetValueOrDefault(cell, 1);

    public FogPressure(LevelDefinition day, int gridSize, int? durationSeed = null)
    {
        _day = day;
        _size = gridSize;
        _durationSeed = durationSeed ?? Random.Shared.Next();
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
                var (x, y, vent) = Resolve(sim, fog, turn);
                double duration = fog.Seconds;
                if (fog.MinSeconds is double min)
                    duration = min + new Random(unchecked(_durationSeed * 31 + (int)Math.Round(start * 1000) * 17 + turn)).NextDouble() * (fog.Seconds - min);
                if (from > start + duration) continue;
                source = (x, y, vent, start + duration);
                _sources[key] = source;
            }
            end = source.End;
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
                if (dx * dx + dy * dy <= fog.Radius * fog.Radius + 1e-6) _covered[cell] = Math.Max(DarkMultiplier(cell), fog.DarkMultiplier);
            }
        }
    }

    /// <summary>Where a fog comes from: its point, a vent (taking turns), or the vent nearest to a plant of a species.</summary>
    private (double X, double Y, string? Vent) Resolve(LevelSimulation sim, FogDefinition fog, int turn)
    {
        double mid = (_size - 1) * .5;
        var vents = sim.Campaign.Vents.ToDictionary(pair => pair.Key, pair => pair.Key switch
        {
            "left" => new[] {-1d, mid}, "right" => new[] {(double)_size, mid},
            "top" => new[] {mid, -1d}, "bottom" => new[] {mid, (double)_size}, _ => pair.Value
        });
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
        _covered.ContainsKey(cell) ? (LightTier)Math.Max(0, (int)tier - 2) : tier;

    public bool Covers(int cell) => _covered.ContainsKey(cell);
}
