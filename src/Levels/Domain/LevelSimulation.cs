using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace OneBeam.Levels.Domain;

/// <summary>
/// One day on the field. Pure rules: the interface reads the state, sends actions (sow, shovel,
/// harvest, give a bud, move the lamp) and listens to <see cref="TakeEvents"/>.
/// <para>
/// Each slice of time: pressures (fog) move on, the light sources fill a <see cref="LightField"/>
/// (the lamp and direct light, then fog weakens what is not fog-proof, then plants that give light),
/// every plant takes the strongest tier over its cells, trait components run (储光, 拔节, 花苞,
/// 攀爬), panes break, and the day's fail and win conditions are checked.
/// </para>
/// Old single-plant configs (levels-demo.json) run as before: one species taking every number from
/// <see cref="GrowthRules"/>, no fog, no panes, root age factors of 0.
/// </summary>
public sealed partial class LevelSimulation
{
    private const double Epsilon = 1e-9;
    // Longest simulated slice while the beam sweeps or the campaign's timers run.
    private const double SweepSlice = .05;

    private LevelPlant?[] _slots;
    private LevelRemains?[] _remains;
    private int[] _owner;                 // anchor slot of what covers each cell, or -1
    private LevelPlant?[] _vines;         // vines on columns, by the column's slot
    private readonly Dictionary<string, int> _seeds = new();
    public int CampaignSeed { get; }
    private readonly Dictionary<int,(int X,int Y)> _landings = new();
    public IReadOnlyDictionary<int,(int X,int Y)> Landings => _landings;
    private readonly HashSet<int> _broken = new();
    private readonly List<LevelEvent> _events = new();
    private readonly List<(string Species, int PlantedDay)> _deaths = new();
    private readonly List<IPressure> _pressures = new();
    private readonly LampSource _lamp = new();
    private readonly StoredLightSource _stored = new();
    private readonly List<ILightSource> _sources;
    private LightField? _light;

    private Entry _entry;
    private double _lampX;
    private double _lampY;

    private sealed record Entry(LevelPlant?[] Plants, LevelRemains?[] Remains, int[] Owner, LevelPlant?[] Vines,
        Dictionary<string, int> Seeds, int[] Broken, int Points, (double X, double Y) Lamp, Vector2 MainTarget,
        BeamDirection Direction, AuxiliaryLamp[] Auxiliary);

    public LevelDefinition Level { get; private set; }
    public GrowthRules Rules { get; }
    public CampaignRules Campaign { get; }
    public int GridSize { get; private set; }
    public int SlotCount => _slots.Length;
    /// <summary>Plants by their slot (the top-left cell of their footprint). Other covered cells hold null; see <see cref="AnchorOf"/>.</summary>
    public IReadOnlyList<LevelPlant?> Slots { get; private set; }
    /// <summary>Withered remains by slot (only with GrowthRules.LeaveRemains). A slot holds a plant or remains, never both.</summary>
    public IReadOnlyList<LevelRemains?> Remains { get; private set; }
    /// <summary>Vines (菩提藤) by the slot of the column they climb.</summary>
    public IReadOnlyList<LevelPlant?> Vines { get; private set; }
    /// <summary>Reward points (关卡具体数值 4.3): pay for the shovel and the seed shop.</summary>
    public int RewardPoints { get; private set; }
    public LevelRunStatus Status { get; private set; }
    public double ElapsedSeconds { get; private set; }
    public double RemainingSeconds => Level.Unlimited ? double.PositiveInfinity : Level.DurationSeconds - ElapsedSeconds;
    public Vector2 LampPosition => new((float)_lampX, (float)_lampY);
    public Vector2 MainTarget => _mainTarget;
    public int LampTarget => (int)_mainTarget.X + (int)_mainTarget.Y * GridSize;
    private Vector2 _mainTarget;
    public BeamDirection Direction { get; private set; }
    public bool IsLampMoving => _lampX != _mainTarget.X || _lampY != _mainTarget.Y;
    public int AvailableSeeds => _seeds.Values.Sum();
    public IReadOnlyDictionary<string, int> Seeds => _seeds;
    private readonly HashSet<string> _produced = new();
    private readonly Dictionary<int,double> _nodeTimes = new();
    public bool SowedProducedSeed { get; private set; }
    public bool FogDeath { get; private set; }
    public bool LanternInFog { get; private set; }
    public bool NodesBefore(int nodes, double hour) => _nodeTimes.TryGetValue(nodes, out double seconds) && seconds < hour / (Level.ClockHours ?? 24) * Level.DurationSeconds;
    public int BudsMadeToday { get; private set; }
    public bool VineReachedLamp { get; private set; }
    public IReadOnlyList<(string Species, int PlantedDay)> DeathsToday => _deaths;
    /// <summary>Reward points earned at the end of the day just won, with what for.</summary>
    public IReadOnlyList<(string Text, int Points)> Earned => _earned;
    private readonly List<(string Text, int Points)> _earned = new();
    public IReadOnlyList<IPressure> Pressures => _pressures;

    public LevelSimulation(GrowthRules rules, LevelDefinition level, int gridSize, CampaignRules? campaign = null, int? campaignSeed = null)
    {
        ArgumentNullException.ThrowIfNull(rules);
        rules.Validate();
        gridSize = level?.GridSize ?? gridSize;
        if (gridSize <= 0 || (long)gridSize * gridSize > Array.MaxLength)
            throw new ArgumentOutOfRangeException(nameof(gridSize));
        if (level == null || !level.IsValidFor(gridSize)) throw new ArgumentException("Invalid level.", nameof(level));
        CampaignSeed = campaignSeed ?? Random.Shared.Next();
        GridSize = gridSize;
        Level = level;
        Campaign = campaign ?? CampaignRules.Single;
        Rules = rules with { Stages = Array.AsReadOnly(rules.Stages.ToArray()) };
        _slots = new LevelPlant?[gridSize * gridSize];
        Slots = Array.AsReadOnly(_slots);
        _remains = new LevelRemains?[_slots.Length];
        Remains = Array.AsReadOnly(_remains);
        _owner = Enumerable.Repeat(-1, _slots.Length).ToArray();
        _vines = new LevelPlant?[_slots.Length];
        Vines = Array.AsReadOnly(_vines);
        _sources = new List<ILightSource> { _lamp, new PaneSource(), _stored };
        AddSeeds(level);
        BuildPressures();
        _entry = Snapshot();
    }

    // ---- Seeds ---------------------------------------------------------------------------------

    public int SeedCount(string species) => _seeds.GetValueOrDefault(species);

    public bool CanSow(string species) => SeedCount(species) > 0;

    private void AddSeeds(LevelDefinition day)
    {
        if (day.Seeds is { } seeds)
            foreach (var (species, count) in seeds) _seeds[species] = SeedCount(species) + count;
        else if (day.AddedSeeds > 0) _seeds[Campaign.DefaultSpecies] = SeedCount(Campaign.DefaultSpecies) + day.AddedSeeds;
    }

    /// <summary>The species a plain TryPlant uses: the first in the species list that has seeds.</summary>
    public string? NextSeed() => Campaign.Species.Select(s => s.Id).Concat(_seeds.Keys).FirstOrDefault(CanSow);

    // ---- Cells -------------------------------------------------------------------------------

    private static int Snap(double position) => (int)Math.Floor(position + .5);

    /// <summary>The slot of the plant or remains covering a cell, or -1.</summary>
    public int AnchorOf(int slot) => slot >= 0 && slot < SlotCount ? _owner[slot] : -1;

    public bool IsPitEmpty(int slot) => slot >= 0 && slot < SlotCount && _owner[slot] < 0;

    /// <summary>Cells covered by what sits at <paramref name="anchor"/>.</summary>
    public IEnumerable<int> CellsOf(int anchor)
    {
        var species = _slots[anchor]?.Species ?? _remains[anchor]?.Species;
        var def = Campaign.Get(species);
        int w = Math.Max(1, def.Width), h = Math.Max(1, def.Height);
        int x0 = anchor % GridSize, y0 = anchor / GridSize;
        for (int y = y0; y < y0 + h && y < GridSize; y++)
            for (int x = x0; x < x0 + w && x < GridSize; x++)
                yield return y * GridSize + x;
    }

    /// <summary>Middle of a footprint, in cells.</summary>
    public (double X, double Y) CenterOf(int anchor)
    {
        var def = Campaign.Get(_slots[anchor]?.Species ?? _remains[anchor]?.Species);
        return (anchor % GridSize + (Math.Max(1, def.Width) - 1) * .5, anchor / GridSize + (Math.Max(1, def.Height) - 1) * .5);
    }

    public bool IsReserved(int slot) => IsReserved(Level, slot);

    /// <summary>The pane today's bamboo has to break (第 8、10、11 天), or 0. Its marker shows from the start of that day.</summary>
    public int GoalPane => GoalPaneOf(Level);

    private static int GoalPaneOf(LevelDefinition day) =>
        day.Goal.All.FirstOrDefault(c => c.Type == Conditions.BreakPane)?.Pane ?? 0;

    /// <summary>The cell of today's marker while its pane is whole, or -1.</summary>
    public int MarkerCell => Enumerable.Range(0, SlotCount).FirstOrDefault(IsReserved, -1);

    /// <summary>The marker of today's pane: only the bamboo goes there. On other days a marker is a plain cell.</summary>
    private bool IsReserved(LevelDefinition day, int slot) => slot >= 0 && slot < SlotCount && GoalPaneOf(day) is > 0 and var id &&
        !_broken.Contains(id) && Campaign.Panes.Any(p => p.Id == id && IsMarkerOf(p, slot));

    private bool IsMarkerOf(PaneDefinition pane, int slot) =>
        pane.Marker is [var x, var y] && x == slot % GridSize && y == slot / GridSize;

    /// <summary>Whether a seed of <paramref name="species"/> may go into this (empty) cell: the day's marker takes only the bamboo, and on that day the bamboo only goes there.</summary>
    public bool AllowsSeed(int slot, string species)
    {
        bool bamboo = species == SpeciesIds.Bamboo;
        if (IsReserved(slot)) return bamboo;
        return !(bamboo && Campaign.BambooOnlyOnMarker && GoalPane > 0 && !_broken.Contains(GoalPane));
    }

    private bool Fits(SpeciesDefinition def, int slot, bool forSowing = false)
    {
        int x0 = slot % GridSize, y0 = slot / GridSize;
        if (x0 + def.Width > GridSize || y0 + def.Height > GridSize) return false;
        for (int y = y0; y < y0 + def.Height; y++)
            for (int x = x0; x < x0 + def.Width; x++)
                if (_owner[y * GridSize + x] >= 0 || (forSowing && !AllowsSeed(y * GridSize + x, def.Id))) return false;
        return true;
    }

    private void Occupy(int anchor, int width, int height, bool on)
    {
        int x0 = anchor % GridSize, y0 = anchor / GridSize;
        for (int y = y0; y < y0 + Math.Max(1, height) && y < GridSize; y++)
            for (int x = x0; x < x0 + Math.Max(1, width) && x < GridSize; x++)
                _owner[y * GridSize + x] = on ? anchor : -1;
    }

    private void Place(int anchor, LevelPlant plant)
    {
        var def = Campaign.Get(plant.Species);
        _slots[anchor] = plant;
        Occupy(anchor, def.Width, def.Height, true);
    }

    private void Clear(int anchor)
    {
        var def = Campaign.Get(_slots[anchor]?.Species ?? _remains[anchor]?.Species);
        Occupy(anchor, def.Width, def.Height, false);
        _slots[anchor] = null;
        _remains[anchor] = null;
        _vines[anchor] = null;
    }

    /// <summary>The newest plant of a species (fog that comes near it), or -1.</summary>
    public int NewestOf(string species)
    {
        int best = -1, day = -1;
        for (int i = 0; i < SlotCount; i++)
            if (_slots[i] is { } p && p.Species == species && !p.Column && p.Day >= day) { best = i; day = p.Day; }
        return best;
    }

    public int MostNodes(string species) =>
        _slots.Where(p => p?.Species == species).Select(p => p!.Nodes).DefaultIfEmpty(0).Max();

    public bool IsPaneBroken(int id) => _broken.Contains(id);

    // ---- Light -------------------------------------------------------------------------------

    public bool IsLit(int slot) =>
        slot >= 0 && slot < SlotCount && LampCovers(slot);

    /// <summary>Whether a cell is inside the lamp's beam when the lamp stands at (x, y).</summary>
    public bool InBeam(int slot, double x, double y) =>
        Rules.EllipseBeam ? IsInEllipse(slot, x, y, Direction) : IsLit(slot, Snap(x), Snap(y));

    /// <summary>Whether a cell would be in the ellipse beam from (x, y) facing <paramref name="direction"/> (planning, tests).</summary>
    public bool InBeam(int slot, double x, double y, BeamDirection direction) => IsInEllipse(slot, x, y, direction);

    /// <summary>Whether the beam fits on the field from cell (x, y) facing <paramref name="direction"/>.</summary>
    public bool BeamFits(int x, int y, BeamDirection direction) => ClampAnchor(x, y, direction) == (x, y);

    /// <summary>Light tiers of every cell now (cached until something changes).</summary>
    public LightField Light => _light ??= ComputeLight(_lampX, _lampY);

    public LightTier LightAt(int slot) => slot >= 0 && slot < SlotCount ? Light.Tier[slot] : LightTier.None;

    /// <summary>The strongest tier over a plant's cells.</summary>
    public LightTier TierOf(int anchor, LightField field)
    {
        if (_slots[anchor] == null) return field.Tier[anchor];
        var tier = LightTier.None;
        foreach (int c in CellsOf(anchor)) if (field.Tier[c] > tier) tier = field.Tier[c];
        return tier;
    }

    /// <summary>Fog is over this cell and works on it (a yellow pansy keeps it out of its five cells).</summary>
    public bool IsFogged(int slot) => _pressures.Any(p => p.Covers(slot)) && !IsShielded(slot);
    public bool IsGlowing(int slot) => _stored.Glowing.Contains(slot);

    private LightField ComputeLight(double lampX, double lampY)
    {
        var field = new LightField(GridSize);
        _lamp.X = lampX;
        _lamp.Y = lampY;
        foreach (var source in _sources.Where(s => !s.Emitter)) source.Emit(this, field);
        for (int i = 0; i < field.Tier.Length; i++)
            if (!field.FogProof[i] && !IsShielded(i))
                foreach (var p in _pressures) field.Tier[i] = p.Filter(i, field.Tier[i]);
        foreach (var source in _sources.Where(s => s.Emitter)) source.Emit(this, field);
        EmitPlantLight(field);
        EmitBorrowedLight(field);
        return field;
    }

    private void Changed() => _light = null;

    // Q/E order when EllipseBeam is on: 45 degrees per press.
    private static readonly BeamDirection[] EighthTurns =
    {
        BeamDirection.East, BeamDirection.SouthEast, BeamDirection.South, BeamDirection.SouthWest,
        BeamDirection.West, BeamDirection.NorthWest, BeamDirection.North, BeamDirection.NorthEast
    };

    public static (int X, int Y) Step(BeamDirection direction) => direction switch
    {
        BeamDirection.East => (1, 0),
        BeamDirection.South => (0, 1),
        BeamDirection.West => (-1, 0),
        BeamDirection.North => (0, -1),
        BeamDirection.SouthEast => (1, 1),
        BeamDirection.SouthWest => (-1, 1),
        BeamDirection.NorthWest => (-1, -1),
        BeamDirection.NorthEast => (1, -1),
        _ => throw new ArgumentOutOfRangeException(nameof(direction))
    };

    /// <summary>
    /// Diagonal cell centres are farther apart, so the major axis follows the length of a grid step. The beam
    /// starts at the anchor cell and reaches LightRange - 1 cells along the direction (a diagonal
    /// step counts as one), so at range 2 it covers the anchor plus one side or diagonal neighbour.
    /// A plant is lit when its cell centre is strictly inside.
    /// </summary>
    public static (double Major, double Minor) BeamAxes(BeamDirection d, int range)
    {
        var (x, y) = Step(d);
        return (range * .5 * Math.Sqrt(x * x + y * y), .5);
    }

    private bool IsInEllipse(int slot, double anchorX, double anchorY, BeamDirection direction)
    {
        var (sx, sy) = Step(direction);
        double reach = (Level.LightRange - 1) * .5;
        double cx = anchorX + sx * reach, cy = anchorY + sy * reach;
        double angle = Math.Atan2(sy, sx);
        double dx = slot % GridSize - cx, dy = slot / GridSize - cy;
        double u = dx * Math.Cos(angle) + dy * Math.Sin(angle);
        double v = -dx * Math.Sin(angle) + dy * Math.Cos(angle);
        var (a, b) = BeamAxes(direction, Level.LightRange);
        return u * u / (a * a) + v * v / (b * b) < 1 - 1e-9;
    }

    private bool IsLit(int slot, int anchorX, int anchorY)
    {
        int dx = slot % GridSize - anchorX;
        int dy = slot / GridSize - anchorY;
        return Direction switch
        {
            BeamDirection.East => dy == 0 && dx >= 0 && dx < Level.LightRange,
            BeamDirection.South => dx == 0 && dy >= 0 && dy < Level.LightRange,
            BeamDirection.West => dy == 0 && dx <= 0 && -dx < Level.LightRange,
            BeamDirection.North => dx == 0 && dy <= 0 && -dy < Level.LightRange,
            _ => false
        };
    }

    // ---- Actions ------------------------------------------------------------------------------

    public bool TryPlant(int slot) => NextSeed() is { } species && TryPlant(slot, species);

    /// <summary>Sow a seed of <paramref name="species"/>: its whole footprint must be free; a vine goes on a column.</summary>
    public bool TryPlant(int slot, string species)
    {
        if (TurningActive || Status != LevelRunStatus.Playing || !CanSow(species) || slot < 0 || slot >= SlotCount) return false;
        var def = Campaign.Get(species);
        var plant = new LevelPlant(Species: def.Id, Day: Level.Number);
        if (def.OnColumn)
        {
            int column = AnchorOf(slot);
            if (!CanHostVine(column, species)) return false;
            _vines[column] = plant;
            slot = column;
        }
        else
        {
            if (!Fits(def, slot, forSowing: true)) return false;
            if (def.Id == SpeciesIds.Bamboo && IsReserved(slot)) plant = plant with { Pane = GoalPane };
            Place(slot, plant);
        }
        _seeds[species]--;
        SowedProducedSeed |= _produced.Contains(species);
        _events.Add(new LevelEvent(LevelEventKind.Planted, slot, species));
        Changed();
        return true;
    }

    /// <summary>
    /// Shovel a live plant or remains out of a pit: it becomes an empty pit, the plant leaves
    /// no remains and no seeds come back. Costs GrowthRules.ShovelCost reward points. Columns stay.
    /// </summary>
    public bool TryShovel(int slot)
    {
        int anchor = AnchorOf(slot);
        if (Relocating || TurningActive || Status != LevelRunStatus.Playing || anchor < 0 || RewardPoints < Rules.ShovelCost ||
            _slots[anchor] is { Column: true }) return false;
        RewardPoints -= Rules.ShovelCost;
        string? species = _slots[anchor]?.Species ?? _remains[anchor]?.Species;
        Clear(anchor);
        _events.Add(new LevelEvent(LevelEventKind.Shovelled, anchor, species));
        Changed();
        return true;
    }

    // ---- 搬家 (第 7 天起铲子换成搬家) -----------------------------------------------------------

    /// <summary>Whether today the shovel is replaced by moving plants.</summary>
    public bool Relocating => Campaign.Relocation is { } r && Level.Number >= r.FromDay;
    public int MovesToday { get; private set; }
    /// <summary>Reward points the next move costs: 1, 2, 3 … within a day.</summary>
    public int RelocateCost => Campaign.Relocation is { } r ? r.BaseCost + r.CostStep * MovesToday : 0;

    /// <summary>Reward points the next swap costs; its own base and step (RelocationRules.SwapBaseCost / SwapCostStep), counted on the same moves of the day.</summary>
    public int SwapCost => Campaign.Relocation is { } r ? (r.SwapBaseCost ?? r.BaseCost) + (r.SwapCostStep ?? r.CostStep) * MovesToday : 0;

    /// <summary>A plant or remains that may be moved: not a column, not a species the rules fix in place.</summary>
    public bool CanRelocate(int slot)
    {
        int anchor = AnchorOf(slot);
        if (!Relocating || anchor < 0) return false;
        string? species = _slots[anchor]?.Species ?? _remains[anchor]?.Species;
        return _slots[anchor] is not { Column: true } && _vines[anchor] == null &&
            !Campaign.Relocation!.FixedSpecies.Contains(species);
    }

    /// <summary>Whether what stands at <paramref name="from"/> may be put into <paramref name="to"/>: an empty cell that takes its species.</summary>
    public bool CanRelocateTo(int from, int to)
    {
        int anchor = AnchorOf(from);
        return CanRelocate(from) && to >= 0 && to < SlotCount && _owner[to] < 0 &&
            AllowsSeed(to, (_slots[anchor]?.Species ?? _remains[anchor]?.Species)!);
    }

    /// <summary>
    /// Move a plant or remains to an empty cell for RelocateCost reward points. The lamp stays where
    /// it is, also when the sun flower moves away from under it.
    /// </summary>
    public bool TryRelocate(int from, int to)
    {
        int anchor = AnchorOf(from);
        if (TurningActive || Status != LevelRunStatus.Playing || !CanRelocateTo(from, to) || RewardPoints < RelocateCost) return false;
        RewardPoints -= RelocateCost;
        MovesToday++;
        var plant = _slots[anchor];
        var remains = _remains[anchor];
        string species = (plant?.Species ?? remains?.Species)!;
        Clear(anchor);
        if (plant != null)
            Place(to, Campaign.Relocation!.KeepState ? plant
                : plant with { Growth = 0, Darkness = 0, Wilted = false, RootAge = 0, Buds = 0, Charge = 0 });
        else
        {
            _remains[to] = remains;
            Occupy(to, 1, 1, true);
        }
        _events.Add(new LevelEvent(LevelEventKind.Moved, to, species, anchor));
        Changed();
        return true;
    }

    /// <summary>What the 卡死兜底 took away today: species, cell, and whether it was remains.</summary>
    public IReadOnlyList<(string Species, int Slot, bool Remains)> UnblockedToday => _unblocked;
    private readonly List<(string Species, int Slot, bool Remains)> _unblocked = new();

    /// <summary>卡死 (UnblockRules): the shown marker is occupied by something other than the bamboo, no cell is empty and no mother can be harvested.</summary>
    public bool IsDeadlocked => Campaign.Relocation?.Unblock is { Enabled: true } && Relocating && MarkerCell is >= 0 and var marker &&
        _owner[marker] >= 0 && SpeciesAt(_owner[marker]) != SpeciesIds.Bamboo &&
        !_owner.Contains(-1) && !Enumerable.Range(0, SlotCount).Any(CanHarvest);

    /// <summary>卡死兜底 outside the clock: the interface calls this while the day is set up (unblock.atSetup), so a full field is freed as soon as the marker shows.</summary>
    public bool ResolveDeadlock()
    {
        int before = _unblocked.Count;
        if (!TurningActive) Unblock();
        return _unblocked.Count > before;
    }

    /// <summary>Free one cell when the field is deadlocked: a random plant (never a kept species, the bamboo or a column), else random remains; the marker's own blocker only when nothing else can go.</summary>
    private void Unblock()
    {
        if (Status != LevelRunStatus.Playing || !IsDeadlocked) return;
        var rules = Campaign.Relocation!.Unblock!;
        int blocker = _owner[MarkerCell];
        bool Free(int i) => _vines[i] == null && !rules.KeepSpecies.Contains(SpeciesAt(i)) && SpeciesAt(i) != SpeciesIds.Bamboo;
        var plants = Enumerable.Range(0, SlotCount).Where(i => _slots[i] is { Column: false } && Free(i)).ToList();
        var remains = Enumerable.Range(0, SlotCount).Where(i => _remains[i] != null && Free(i)).ToList();
        var pool = plants.Any(i => i != blocker) ? plants.Where(i => i != blocker).ToList()
            : remains.Any(i => i != blocker) ? remains.Where(i => i != blocker).ToList()
            : plants.Count > 0 ? plants : remains;
        if (pool.Count == 0) return;
        int slot = pool[new Random(unchecked(CampaignSeed * 17 + Level.Number * 101 + _unblocked.Count)).Next(pool.Count)];
        string species = SpeciesAt(slot);
        bool wasRemains = _slots[slot] == null;
        Clear(slot);
        _unblocked.Add((species, slot, wasRemains));
        _events.Add(new LevelEvent(LevelEventKind.Unblocked, slot, species, wasRemains ? 1 : 0));
        Changed();
    }

    private string SpeciesAt(int anchor) => (_slots[anchor]?.Species ?? _remains[anchor]?.Species)!;

    /// <summary>Whether what stands at <paramref name="anchor"/> fits at <paramref name="target"/> once it and <paramref name="other"/> are lifted.</summary>
    private bool FitsLifted(int anchor, int target, int other)
    {
        var def = Campaign.Get(SpeciesAt(anchor));
        int w = _slots[anchor] != null ? Math.Max(1, def.Width) : 1, h = _slots[anchor] != null ? Math.Max(1, def.Height) : 1;
        int x0 = target % GridSize, y0 = target / GridSize;
        if (x0 + w > GridSize || y0 + h > GridSize) return false;
        for (int y = y0; y < y0 + h; y++)
            for (int x = x0; x < x0 + w; x++)
            {
                int cell = y * GridSize + x;
                if (_owner[cell] >= 0 && _owner[cell] != anchor && _owner[cell] != other) return false;
                if (!AllowsSeed(cell, def.Id) && !(Campaign.Relocation!.SwapOntoMarker && IsReserved(cell))) return false;
            }
        return true;
    }

    /// <summary>
    /// 交换 (12-07, RelocationRules.Swap): whether the two plants or remains may change places. Both must be
    /// movable (no bamboo, no column), and each must be allowed where the other stands; the day's marker
    /// takes a swapped plant only with RelocationRules.SwapOntoMarker.
    /// </summary>
    public bool CanSwap(int from, int to)
    {
        int a = AnchorOf(from), b = AnchorOf(to);
        return Campaign.Relocation is { Swap: true } && a >= 0 && b >= 0 && a != b && CanRelocate(a) && CanRelocate(b) &&
            FitsLifted(a, b, b) && FitsLifted(b, a, a);
    }

    /// <summary>
    /// Two plants or remains change places for SwapCost reward points; the swap counts as
    /// RelocationRules.SwapMoves moves. Each keeps its own state; the lamp stays where it is.
    /// </summary>
    public bool TrySwap(int from, int to)
    {
        int a = AnchorOf(from), b = AnchorOf(to);
        if (TurningActive || Status != LevelRunStatus.Playing || !CanSwap(a, b) || RewardPoints < SwapCost) return false;
        var rules = Campaign.Relocation!;
        RewardPoints -= SwapCost;
        MovesToday += Math.Max(0, rules.SwapMoves);
        var (plantA, remainsA, plantB, remainsB) = (_slots[a], _remains[a], _slots[b], _remains[b]);
        string speciesA = SpeciesAt(a), speciesB = SpeciesAt(b);
        Clear(a);
        Clear(b);
        void Put(int cell, LevelPlant? plant, LevelRemains? remains)
        {
            if (plant != null)
                Place(cell, rules.KeepState ? plant : plant with { Growth = 0, Darkness = 0, Wilted = false, RootAge = 0, Buds = 0, Charge = 0 });
            else
            {
                _remains[cell] = remains;
                Occupy(cell, 1, 1, true);
            }
        }
        Put(b, plantA, remainsA);
        Put(a, plantB, remainsB);
        _events.Add(new LevelEvent(LevelEventKind.Moved, b, speciesA, a));
        _events.Add(new LevelEvent(LevelEventKind.Moved, a, speciesB, b));
        Changed();
        return true;
    }

    /// <summary>Harvest a mother: its species' harvest seeds (GrowthRules.HarvestSeeds), and the plant goes without remains.</summary>
    public bool TryHarvest(int slot)
    {
        int anchor = AnchorOf(slot);
        if (TurningActive || Status != LevelRunStatus.Playing || anchor < 0 || _slots[anchor] is not { Stage: GrowthStage.Mother } plant) return false;
        var def = Campaign.Get(plant.Species);
        if (!def.CanHarvest) return false;
        int seeds = HarvestCount(anchor);
        Clear(anchor);
        _seeds[plant.Species] = SeedCount(plant.Species) + seeds;
        _events.Add(new LevelEvent(LevelEventKind.Harvested, anchor, plant.Species, seeds));
        Changed();
        return true;
    }

    /// <summary>Seeds a harvest of this mother gives now (三色堇 by its form).</summary>
    public int HarvestCount(int slot)
    {
        int anchor = AnchorOf(slot);
        if (anchor < 0 || _slots[anchor] is not { } plant) return 0;
        var def = Campaign.Get(plant.Species);
        int seeds = def.HarvestSeeds ?? Rules.HarvestSeeds;
        return FormsOf(plant) is { } forms ? (int)forms[FormKey("harvest", plant.Form), seeds] : seeds;
    }

    public bool CanHarvest(int slot) =>
        AnchorOf(slot) is var a && a >= 0 && _slots[a] is { Stage: GrowthStage.Mother } p && Campaign.Get(p.Species).CanHarvest;

    /// <summary>Whether the shop sells this species today (a price, and its first day has come).</summary>
    public bool IsSold(string species) => Campaign.Shop.ContainsKey(species) &&
        Level.Number >= Campaign.ShopFromDay.GetValueOrDefault(species, 1);

    /// <summary>Buy a seed with reward points (商店). Only species with a price.</summary>
    public bool TryBuySeed(string species)
    {
        if (TurningActive || Status != LevelRunStatus.Playing || !IsSold(species) || !Campaign.Shop.TryGetValue(species, out int price) || RewardPoints < price) return false;
        RewardPoints -= price;
        _seeds[species] = SeedCount(species) + 1;
        _events.Add(new LevelEvent(LevelEventKind.SeedBought, -1, species, price));
        return true;
    }

    /// <summary>
    /// Give one bud of the sun flower at <paramref name="from"/> to the plant at <paramref name="to"/>
    /// (any distance; on a column, to its vine): growth +BudGrowth, darkness −BudDarkRelief.
    /// </summary>
    public bool TryGiveBud(int from, int to)
    {
        int sun = AnchorOf(from), target = AnchorOf(to);
        if (TurningActive || Status != LevelRunStatus.Playing || sun < 0 || target < 0 || sun == target ||
            _slots[sun] is not { Buds: > 0 } giver) return false;
        bool vine = _vines[target] != null;
        var plant = vine ? _vines[target]! : _slots[target];
        if (plant == null || (plant.Column && !vine)) return false;
        _slots[sun] = giver with { Buds = giver.Buds - 1 };
        double darkness = Math.Max(0, plant.Darkness - Rules.BudDarkRelief);
        var healed = plant with { Darkness = darkness, Wilted = plant.Wilted && darkness > Rules.RecoverDark + Epsilon };
        var storage = Campaign.Get(plant.Species).Trait(TraitTypes.StoreLight);
        if (storage == null && plant.Wilted && !healed.Wilted) _events.Add(new LevelEvent(LevelEventKind.Recovered, target, plant.Species));
        LevelPlant grown;
        if (storage == null)
        {
            grown = Grow(healed, Rules.BudGrowth, target, vine, fromBud: true);
            // 三色堇母体: the bud also turns it on by one form (budTurns).
            if (!grown.Wilted && FormsOf(plant) is { } forms)
                for (int k = 0; k < (int)forms["budTurns", 1]; k++) grown = grown with { Form = StepForm(grown.Species, target, grown.Form) };
        }
        else
        {
            // 灯笼草: less darkness taken away; stored light once it can store (常规起), growth before that.
            double left = Math.Max(0, plant.Darkness - Rules.BudLanternDarkRelief);
            bool wilted = plant.Wilted && left > Rules.RecoverDark + Epsilon;
            if (plant.Wilted && !wilted) _events.Add(new LevelEvent(LevelEventKind.Recovered, target, plant.Species));
            var eased = plant with { Darkness = left, Wilted = wilted };
            grown = (int)plant.Stage < (int)storage["fromStage", 2]
                ? Grow(eased, Rules.BudLanternGrowth, target, vine, fromBud: true)
                : eased with { Charge = Math.Min(storage["capacity", 60], plant.Charge + Rules.BudLanternCharge) };
        }
        if (vine) _vines[target] = grown; else _slots[target] = grown;
        _events.Add(new LevelEvent(LevelEventKind.BudGiven, target, plant.Species, sun));
        AfterGrowth();
        Changed();
        Judge(timeUp: false);   // a bud can break a pane or bring the vine to the lamp
        return true;
    }

    // ---- Lamp ------------------------------------------------------------------------------

    private (int X, int Y) ClampAnchor(int x, int y, BeamDirection direction)
    {
        int margin = Level.GridSize.HasValue ? Campaign.LampMargin : 0;
        int last = GridSize - 1 + margin;
        int reach = Level.LightRange - 1;
        var (dx, dy) = Step(direction);
        static int Fit(int value, int sign, int last, int reach) =>
            sign > 0 ? Math.Clamp(value, 0, last - reach) : sign < 0 ? Math.Clamp(value, reach, last) : Math.Clamp(value, 0, last);
        return (Fit(x + margin, dx, last + margin, reach) - margin, Fit(y + margin, dy, last + margin, reach) - margin);
    }

    public int ClampLampTarget(int slot)
    {
        if (slot < 0 || slot >= SlotCount) return -1;
        var anchor = ClampAnchor(slot % GridSize, slot / GridSize, Direction);
        return anchor.X + anchor.Y * GridSize;
    }

    public bool TryMoveLamp(int target)
    {
        if (Status != LevelRunStatus.Playing) return false;
        if (!Level.LampControl) { _events.Add(new LevelEvent(LevelEventKind.LampStuck)); return false; }
        if (target < 0 || ClampLampTarget(target) != target || new Vector2(target % GridSize, target / GridSize) == _mainTarget) return false;
        _mainTarget = new Vector2(target % GridSize, target / GridSize);
        return true;
    }

    /// <summary>Turns the beam one step: a quarter turn, or 45 degrees when the beam is an ellipse.</summary>
    public bool TryRotateLamp(int quarterTurns)
    {
        if (Status != LevelRunStatus.Playing || quarterTurns is not (-1 or 1)) return false;
        if (!Level.LampControl) { _events.Add(new LevelEvent(LevelEventKind.LampStuck)); return false; }
        var direction = Rules.EllipseBeam
            ? EighthTurns[(Array.IndexOf(EighthTurns, Direction) + quarterTurns + 8) % 8]
            : (BeamDirection)(((int)Direction + quarterTurns + 4) % 4);
        var current = (X: Snap(_lampX), Y: Snap(_lampY));
        var target = (X: (int)_mainTarget.X, Y: (int)_mainTarget.Y);
        if (ClampAnchor(current.X, current.Y, direction) != current ||
            ClampAnchor(target.X, target.Y, direction) != target) return false;
        Direction = direction;
        Changed();
        return true;
    }

    /// <summary>二阶段: the lamp stops over a plant of <paramref name="species"/>, facing where the beam fits.</summary>
    private void StopLampOver(string species)
    {
        int anchor = Enumerable.Range(0, SlotCount).FirstOrDefault(i => _slots[i]?.Species == species, -1);
        if (anchor < 0) return;
        int x = anchor % GridSize, y = anchor / GridSize;
        var order = new[] { BeamDirection.South, BeamDirection.East, BeamDirection.West, BeamDirection.North,
            BeamDirection.SouthEast, BeamDirection.SouthWest, BeamDirection.NorthEast, BeamDirection.NorthWest };
        var dir = order.FirstOrDefault(d => ClampAnchor(x, y, d) == (x, y), BeamDirection.South);
        Direction = dir;
        (x, y) = ClampAnchor(x, y, dir);
        (_lampX, _lampY) = (x, y);
        _mainTarget = new Vector2(x, y);
        Changed();
    }

    // ---- Time ------------------------------------------------------------------------------

    public void Advance(double seconds)
    {
        if (!double.IsFinite(seconds) || seconds < 0) throw new ArgumentOutOfRangeException(nameof(seconds));
        if (Status != LevelRunStatus.Playing || seconds == 0) return;
        double remaining = Math.Min(seconds, RemainingSeconds);
        bool fine = Rules.EllipseBeam || _pressures.Count > 0;
        while (remaining > Epsilon && Status == LevelRunStatus.Playing)
        {
            Unblock();
            double slice = remaining;
            double nextX = _lampX;
            double nextY = _lampY;
            int targetX = (int)_mainTarget.X;
            int targetY = (int)_mainTarget.Y;
            if (fine || ((Rules.EllipseBeam || Rules.DiagonalMove) && (_lampX != targetX || _lampY != targetY)))
                slice = Math.Min(slice, SweepSlice);
            if (Rules.DiagonalMove)
                (nextX, nextY) = MoveTogether(targetX, targetY, ref slice);
            else if (_lampX != targetX)
                nextX = MoveOneInterval(_lampX, targetX, ref slice);
            else if (_lampY != targetY)
                nextY = MoveOneInterval(_lampY, targetY, ref slice);

            double from = ElapsedSeconds, to = from + slice;
            foreach (var p in _pressures) p.Advance(this, from, to, _events);
            double midX = (_lampX + nextX) / 2, midY = (_lampY + nextY) / 2;
            AdvanceAuxiliary(slice);
            var field = ComputeLight(midX, midY);
            Step(field, slice);
            _lampX = nextX;
            _lampY = nextY;
            ElapsedSeconds = to;
            remaining -= slice;
            Judge(timeUp: false);
        }
        Changed();
        if (Status == LevelRunStatus.Playing && !Level.Unlimited && RemainingSeconds <= Epsilon)
        {
            ElapsedSeconds = Level.DurationSeconds;
            Judge(timeUp: true);
        }
    }

    private void Step(LightField field, double seconds)
    {
        for (int i = 0; i < SlotCount; i++)
        {
            if (_slots[i] is { } plant)
            {
                var tier = TierOf(i, field);
                bool fogged = CellsOf(i).Any(IsFogged);
                var next = AdvancePlant(plant, tier, seconds, fogged, _stored.Glowing.Contains(i), i, vine: false);
                if (next == null)
                {
                    Die(i, plant);
                    if (TurningActive) break;
                }
                else _slots[i] = next;
            }
            if (_vines[i] is { } vine)
            {
                var next = AdvancePlant(vine, field.Tier[i], seconds, IsFogged(i), false, i, vine: true);
                if (next == null)
                {
                    _vines[i] = null;
                    _deaths.Add((vine.Species, vine.Day));
                    _events.Add(new LevelEvent(LevelEventKind.Died, i, vine.Species));
                }
                else _vines[i] = next;
            }
        }
        FernBandMost = Math.Max(FernBandMost, PlantsInFernBands(field));
        AfterGrowth();
    }

    /// <summary>The most plants one fern's band has lit at the same moment today (第 4 天任务一).</summary>
    public int FernBandMost { get; private set; }

    private void Die(int anchor, LevelPlant plant)
    {
        var def = Campaign.Get(plant.Species);
        Occupy(anchor, def.Width, def.Height, false);
        _slots[anchor] = null;
        if (_vines[anchor] is { } vine)
        {
            _deaths.Add((vine.Species, vine.Day));
            _events.Add(new LevelEvent(LevelEventKind.Died, anchor, vine.Species));
        }
        _vines[anchor] = null;
        _deaths.Add((plant.Species, plant.Day));
        _events.Add(new LevelEvent(LevelEventKind.Died, anchor, plant.Species));
        // Withered to death: leave remains when the rules say so.
        if (Rules.LeaveRemains)
        {
            _remains[anchor] = new LevelRemains(plant.Stage, Level.Number, plant.Species);
            Occupy(anchor, def.Width, def.Height, true);
        }
    }

    /// <summary>Panes a bamboo has reached break; a vine that has wound past its column reaches the lamp.</summary>
    private void AfterGrowth()
    {
        foreach (var pane in Campaign.Panes)
        {
            if (_broken.Contains(pane.Id)) continue;
            for (int i = 0; i < SlotCount; i++)
                if (_slots[i] is { Column: false } p && Campaign.Get(p.Species).Has(TraitTypes.Jointing) &&
                    p.Day == Level.Number && p.Pane == pane.Id && p.Nodes >= pane.Nodes)
                {
                    _broken.Add(pane.Id);
                    _slots[i] = p with { Column = true, Darkness = 0, Wilted = false };
                    _events.Add(new LevelEvent(LevelEventKind.PaneBroken, i, p.Species, pane.Id));
                    // 12-08: the day goes on after the pane, so its sunlight comes in now (it used to wait for the next day).
                    ChooseLandings(strict: false);
                    break;
                }
        }
        for (int i = 0; i < SlotCount; i++)
            if (_vines[i] is { } vine && !VineReachedLamp && vine.Nodes >= VineCap(i))
            {
                VineReachedLamp = true;
                _events.Add(new LevelEvent(LevelEventKind.VineReachedLamp, i, vine.Species));
            }
    }

    /// <summary>
    /// GrowthRules.DiagonalMove: both axes travel at once along a straight line, taking
    /// MoveSecondsPerSlot per cell of the longer axis, so a diagonal step takes as long as a
    /// straight one.
    /// </summary>
    private (double X, double Y) MoveTogether(int targetX, int targetY, ref double seconds)
    {
        double dx = targetX - _lampX, dy = targetY - _lampY;
        double travel = Math.Max(Math.Abs(dx), Math.Abs(dy)) * Rules.MoveSecondsPerSlot;
        if (travel <= 0) return (_lampX, _lampY);
        if (seconds >= travel)
        {
            seconds = travel;
            return (targetX, targetY);
        }
        double f = seconds / travel;
        return (_lampX + dx * f, _lampY + dy * f);
    }

    private double MoveOneInterval(double position, int target, ref double seconds)
    {
        int sign = Math.Sign(target - position);
        // Each interval ends at the destination or at the next change in illuminated cells.
        double boundary = sign > 0 ? Math.Floor(position + .5) + .5 : Math.Ceiling(position - .5) - .5;
        double destination = sign > 0 ? Math.Min(boundary, target) : Math.Max(boundary, target);
        double travel = Math.Abs(destination - position) * Rules.MoveSecondsPerSlot;
        if (seconds < travel)
            return position + sign * seconds / Rules.MoveSecondsPerSlot;
        seconds = travel;
        return destination;
    }

    // ---- Plants ------------------------------------------------------------------------------

    private (double Growth, double Dark) Rates(LightTier tier) => tier switch
    {
        LightTier.Strong => (Rules.LightGrowthPerSecond, Rules.LightDarkPerSecond),
        LightTier.Normal => (Rules.NormalGrowthPerSecond, Rules.NormalDarkPerSecond),
        LightTier.Weak => (Rules.WeakGrowthPerSecond, Rules.WeakDarkPerSecond),
        _ => (0, 0),
    };

    /// <summary>
    /// 12-08 难度：没照到光时黑暗值累积的全局系数（普通 0.7、难 1，数在 camera-levels.json interface 的
    /// darkScaleNormal / darkScaleHard）。只乘在累积上，消退、生长、目标都不动；迷雾的倍率照常再乘。规则层默认 1。
    /// </summary>
    public double DarkScale { get; set; } = 1;

    public double DarkRate(LevelPlant plant)
    {
        var def = Campaign.Get(plant.Species);
        return def.Dark(Rules, plant.Stage) * def.DarkFactor(plant.Stage) * (1 - Rules.RootAgeDarkRelief * plant.RootAge) * DarkScale;
    }

    private LevelPlant? AdvancePlant(LevelPlant plant, LightTier tier, double seconds, bool fogged, bool glowing, int slot, bool vine)
    {
        if (plant.Column) return plant;   // a column has broken through: no darkness, no growth
        var def = Campaign.Get(plant.Species);
        LanternInFog |= glowing && fogged;
        plant = Charge(plant, def, tier, seconds, fogged, glowing);
        if (tier == LightTier.None)
        {
            double rate = DarkRate(plant);
            if (fogged) foreach (var fog in _pressures.OfType<FogPressure>()) rate *= fog.DarkMultiplier(slot);
            double dark = plant.Darkness + seconds * rate;
            var stage = Rules.Stages[(int)plant.Stage];
            if (ScriptProtect) dark = Math.Min(dark, stage.WiltAt - .5);   // 12-10 引导：脚本期间不蔫不死
            if (dark >= stage.DieAt - Epsilon) { FogDeath |= fogged; return null; }
            bool wilt = plant.Wilted || dark >= stage.WiltAt - Epsilon;
            if (wilt && !plant.Wilted) _events.Add(new LevelEvent(LevelEventKind.Wilted, slot, plant.Species));
            return plant with { Darkness = dark, Wilted = wilt };
        }

        var (growthRate, darkRate) = Rates(tier);
        double darkness = Math.Max(0, plant.Darkness + seconds * darkRate);
        if (plant.Wilted)
        {
            if (darkness > Rules.RecoverDark + Epsilon) return plant with { Darkness = darkness };
            double recovering = Math.Max(0, plant.Darkness - Rules.RecoverDark) / -darkRate;
            seconds = Math.Max(0, seconds - recovering);
            _events.Add(new LevelEvent(LevelEventKind.Recovered, slot, plant.Species));
        }
        var grown = plant with { Darkness = darkness, Wilted = false };
        return Turn(Grow(grown, seconds * growthRate * def.GrowthRate, slot, vine), tier, seconds, slot);
    }

    /// <summary>storeLight: charge only in strong light, from FromStage; drain while glowing (more in fog).</summary>
    private static LevelPlant Charge(LevelPlant plant, SpeciesDefinition def, LightTier tier, double seconds, bool fogged, bool glowing)
    {
        var trait = def.Trait(TraitTypes.StoreLight);
        if (trait == null || (int)plant.Stage < (int)trait["fromStage", 2]) return plant;
        double charge = plant.Charge;
        if (tier == LightTier.Strong) charge += trait["chargeStrong", 1] * seconds;
        if (glowing) charge -= (fogged ? trait["fogDrain", 2] : trait["drain", 1]) * seconds;
        return plant with { Charge = Math.Clamp(charge, 0, trait["capacity", 60]) };
    }

    /// <summary>Add growth: stages, then at the top stage seeds, buds or nodes.</summary>
    private LevelPlant Grow(LevelPlant plant, double amount, int slot, bool vine, bool fromBud = false)
    {
        var def = Campaign.Get(plant.Species);
        if (ScriptProtect && !_scriptCall && plant.Stage == def.TopStage) return plant;   // 12-10 引导：母体不自己结籽
        double growth = plant.Growth + amount;
        double darkness = plant.Darkness;
        var stage = plant.Stage;
        while (stage < def.TopStage && growth + Epsilon >= def.Growth(Rules, stage))
        {
            growth = Math.Max(0, growth - def.Growth(Rules, stage));
            darkness = Math.Max(0, darkness - Rules.StageDarkRelief);
            stage++;
            _events.Add(new LevelEvent(LevelEventKind.StageUp, slot, plant.Species, (int)stage));
        }
        plant = plant with { Stage = stage, Growth = growth, Darkness = darkness };
        if (stage != def.TopStage) return plant;

        if (def.Trait(TraitTypes.Buds) is { } buds)
        {
            if (fromBud || amount <= 0) return plant;
            double per = buds["growthPerBud", 30];
            int max = (int)buds["maxBuds", 3], held = plant.Buds, made = plant.BudsToday;
            while (growth + Epsilon >= per && held < max)
            {
                growth = Math.Max(0, growth - per);
                held++;
                made++;
                BudsMadeToday++;
                _events.Add(new LevelEvent(LevelEventKind.BudMade, slot, plant.Species, held));
            }
            if (held >= max) growth = Math.Min(growth, per);
            return plant with { Growth = growth, Buds = held, BudsToday = made };
        }
        var nodesTrait = def.Trait(TraitTypes.Jointing) ?? def.Trait(TraitTypes.Climb);
        if (nodesTrait != null)
        {
            double per = nodesTrait["growthPerNode", 20];
            int cap = vine ? VineCap(slot) : NodeCap(slot, nodesTrait);
            int nodes = plant.Nodes;
            while (growth + Epsilon >= per && nodes < cap)
            {
                growth = Math.Max(0, growth - per);
                nodes++;
                if (!vine && def.Id == SpeciesIds.Bamboo) _nodeTimes.TryAdd(nodes, ElapsedSeconds);
                _events.Add(new LevelEvent(vine ? LevelEventKind.VineClimbed : LevelEventKind.NodeGrown, slot, plant.Species, nodes));
            }
            if (nodes >= cap) growth = Math.Min(growth, per);
            return plant with { Growth = growth, Nodes = nodes };
        }
        if (stage == GrowthStage.Mother && (def.SeedsPerSet ?? Rules.SeedsPerHarvest) is var perSet && perSet > 0)
        {
            int produced = plant.SeedsProduced;
            double first = def.FirstSeedGrowth ?? Rules.FirstSeedGrowth, more = def.SeedGrowthIncrement ?? Rules.SeedGrowthIncrement;
            double threshold = first + produced * more;
            while (growth + Epsilon >= threshold)
            {
                growth = Math.Max(0, growth - threshold);
                produced++;
                _seeds[plant.Species] = SeedCount(plant.Species) + perSet;
                _produced.Add(plant.Species);
                _events.Add(new LevelEvent(LevelEventKind.SeedMade, slot, plant.Species, perSet));
                threshold = first + produced * more;
            }
            return plant with { Growth = growth, SeedsProduced = produced };
        }
        return plant;
    }

    /// <summary>A bamboo grows to its pane's nodes inside a pane that is still whole, else to the species' cap (一阶段 4 节).</summary>
    private int NodeCap(int slot, TraitDefinition trait)
    {
        var plant = _slots[slot];
        var pane = plant is { Pane: > 0 } && plant.Day == Level.Number
            ? Campaign.Panes.FirstOrDefault(p => p.Id == plant.Pane) : null;
        return pane?.Nodes ?? (int)trait["maxNodes", 4];
    }

    /// <summary>
    /// 迭代 15: whether a vine of <paramref name="species"/> may go on the bamboo anchored at <paramref name="column"/>.
    /// With the climb trait's columnOnly (data/species.json, default on) only a 竹柱 takes it: on a living bamboo every
    /// bud went to the vine, the bamboo could not be saved or moved, and in the dark it died about 70 s in and took
    /// the vine (and the day) with it. columnOnly 0 = any bamboo, as before.
    /// </summary>
    public bool CanHostVine(int column, string species) =>
        column >= 0 && column < SlotCount && _slots[column] is { Species: SpeciesIds.Bamboo } bamboo && _vines[column] == null &&
        (bamboo.Column || !VineNeedsColumn(species));

    /// <summary>The climb trait's columnOnly switch (on unless set to 0).</summary>
    public bool VineNeedsColumn(string species) =>
        Campaign.Get(species).Trait(TraitTypes.Climb) is not { } climb || climb["columnOnly", 1] > 0;

    /// <summary>A vine winds up its column, then ExtraNodes more around the lamp.</summary>
    public int VineCap(int column)
    {
        var vine = _vines[column];
        var trait = vine == null ? null : Campaign.Get(vine.Species).Trait(TraitTypes.Climb);
        return (_slots[column]?.Nodes ?? 0) + (int)(trait?["extraNodes", 3] ?? 3);
    }

    public double Vitality => _slots.Concat(_vines).Sum(p => p == null ? 0 : VitalityOf(p));

    public double VitalityOf(LevelPlant p)
    {
        double stage = Campaign.Get(p.Species).StageVitality(Rules, p.Stage);
        if (FormsOf(p) is { } forms) stage = forms[FormKey("vitality", p.Form), stage];   // 三色堇母体: by form
        return stage * (p.Wilted ? Rules.WiltMultiplier : 1) * (1 + Rules.RootAgeVitality * p.RootAge);
    }

    // ---- Judging -----------------------------------------------------------------------------

    private void Judge(bool timeUp)
    {
        if (Status != LevelRunStatus.Playing) return;
        if (BreakSeconds < 0 && GoalPane > 0 && _broken.Contains(GoalPane)) KeepAtBreak();
        if (Level.Fail.Any(c => Conditions.Holds(c, this))) { Finish(won: false); return; }
        var goal = Level.Goal;
        bool met = goal.All.All(c => Conditions.Holds(c, this));
        if (goal.Immediate && met) Finish(won: true);
        else if (timeUp) Finish(won: !goal.Immediate && met);
    }

    // ---- 12-08 破顶后继续到当天结束 (落雪：「破顶之后也应该继续玩，到当天结束」) ---------------------------
    // 第 8、10、11 天 days.json win.when 改成 "end"：到点时已破顶才过关。破顶那一刻当天的约定（「玻璃破开时，暗处的同伴
    // 不超过 N 株」「玻璃破开前，没有同伴死去」）就判定并记住，之后不再变（Conditions.Holds / Lost 先看这里）。
    private readonly Dictionary<ConditionDefinition, bool> _atBreak = new(ReferenceEqualityComparer.Instance);

    /// <summary>Game seconds into the day at which the day's pane broke (-1: not today).</summary>
    public double BreakSeconds { get; private set; } = -1;

    /// <summary>A reward task of a pane day as it stood when the pane broke (null: not judged yet).</summary>
    public bool? AtBreak(ConditionDefinition c) => _atBreak.TryGetValue(c, out bool held) ? held : null;

    private void KeepAtBreak()
    {
        var held = (Level.Rewards?.Tasks ?? Array.Empty<ConditionDefinition>()).Select(t => (t, Conditions.Holds(t, this))).ToList();
        foreach (var (task, holds) in held) _atBreak[task] = holds;
        BreakSeconds = ElapsedSeconds;
    }

    private void Finish(bool won)
    {
        Status = won ? LevelRunStatus.Won : LevelRunStatus.Lost;
        _earned.Clear();
        MutantSeedSlot = -1;
        MutantSeedsMade = 0;
        BudSeedsMade = (0, 0);
        if (won) GiveSettlementSeeds();
        if (won && Level.Rewards is { } r)
        {
            if (r.Pass > 0) _earned.Add(("通关", r.Pass));
            foreach (var task in r.Tasks)
                if (Conditions.Holds(task, this)) _earned.Add((Conditions.Describe(task, this), task.Points));
        }
        int conversion = Math.Min(Campaign.SeedPointLimit, Campaign.SeedsPerPoint.Sum(pair => SeedCount(pair.Key) / pair.Value));
        if (conversion > 0) _earned.Add(("剩余种子", conversion));
        foreach (var (text, points) in _earned)
        {
            RewardPoints += points;
            _events.Add(new LevelEvent(LevelEventKind.RewardEarned, Value: points, Text: text));
        }
        _events.Add(new LevelEvent(won ? LevelEventKind.DayWon : LevelEventKind.DayLost, Value: Level.Number));
    }

    /// <summary>Events since the last call, oldest first.</summary>
    public IReadOnlyList<LevelEvent> TakeEvents()
    {
        var taken = _events.ToArray();
        _events.Clear();
        return taken;
    }

    // ---- Days ---------------------------------------------------------------------------------

    private void BuildPressures()
    {
        _pressures.Clear();
        if (Level.Fog.Count > 0) _pressures.Add(new FogPressure(Level, GridSize, unchecked(CampaignSeed * 53 + Level.Number * 7919)));
    }

    private void ResizeField(int size)
    {
        if (size == GridSize) return;
        T[] Resize<T>(T[] cells)
        {
            var result = new T[size * size];
            int count = Math.Min(size, GridSize);
            for (int row = 0; row < count; row++) Array.Copy(cells, row * GridSize, result, row * size, count);
            return result;
        }
        Slots = Array.AsReadOnly(_slots = Resize(_slots));
        Vines = Array.AsReadOnly(_vines = Resize(_vines));
        Remains = Array.AsReadOnly(_remains = Resize(_remains));
        GridSize = size;
        _owner = Enumerable.Range(0, SlotCount).Select(i => _slots[i] != null || _remains[i] != null ? i : -1).ToArray();
        _light = null;
    }

    public bool TryStartNext(LevelDefinition next)
    {
        if (Status != LevelRunStatus.Won || next == null || next.Number != Level.Number + 1 ||
            !next.IsValidFor(next.GridSize ?? GridSize)) return false;
        ResizeField(next.GridSize ?? GridSize);
        Level = next;
        OpeningDeaths = 0;
        for (int i = 0; i < SlotCount; i++)
        {
            if (_slots[i] is { } p) _slots[i] = Survived(p);
            if (_vines[i] is { } v) _vines[i] = Survived(v);
        }
        for (int i = 0; i < SlotCount; i++)
            if (_remains[i] is { } r && next.Number - r.Day >= Rules.RemainsDays)
            {
                Clear(i);
                _events.Add(new LevelEvent(LevelEventKind.RemainsCleared, i, r.Species));
            }
        if (next.GridSize.HasValue)
            foreach (string species in _seeds.Keys.Where(k => !Campaign.CarrySeeds.Contains(k)).ToArray()) _seeds.Remove(species);
        if (next.ClearField) ClearAll();
        AddSeeds(next);
        BeginDay();
        return true;
    }

    /// <summary>A plant that lived through the night: darkness cleared, one more year of root.</summary>
    private LevelPlant Survived(LevelPlant p) => p with
    {
        Darkness = 0, Wilted = false, Buds = 0, BudsToday = 0,
        Growth = Campaign.Get(p.Species).Has(TraitTypes.Buds) && p.Stage == GrowthStage.Mother ? 0 : p.Growth,
        RootAge = Math.Min(Rules.MaxRootAge, p.RootAge + 1)
    };

    private void ClearAll()
    {
        Array.Clear(_slots);
        Array.Clear(_remains);
        Array.Clear(_vines);
        Array.Fill(_owner, -1);
        _seeds.Clear();
    }

    /// <summary>Seeds that go straight into the field, the fixed lamp, and the day's entry for restarts.</summary>
    private void BeginDay()
    {
        if (Level.GridSize.HasValue) { _mainTarget = Vector2.Zero; _lampX = _lampY = 0; Direction = BeamDirection.East; }
        RewardPoints += Level.StartPoints;
        if (Level.LampOver != null) StopLampOver(Level.LampOver);
        int x = Snap(_lampX), y = Snap(_lampY);
        var anchor = ClampAnchor(x, y, Direction);
        if (anchor != (x, y)) (_lampX, _lampY) = anchor;
        ArrangeFixedLamps();
        ChooseLandings();
        BuildPressures();
        _entry = Snapshot();
        ResetDayState();
    }

    /// <summary>
    /// Debug (跳到第 N 天): start <paramref name="day"/> on its expected opening field instead of
    /// whatever the days before left.
    /// </summary>
    public void StartDay(LevelDefinition day, IReadOnlyList<AuxiliaryLamp>? openingLamps = null)
    {
        if (day == null || !day.IsValidFor(day.GridSize ?? GridSize)) throw new ArgumentException("Invalid level.", nameof(day));
        ResizeField(day.GridSize ?? GridSize);
        TurningActive = TurningReady = _turningSeen = false;
        OpeningDeaths = 0;
        ValidateOpening(day);
        (_lampX, _lampY) = (0, 0);
        _auxiliary.Clear();
        if (openingLamps != null) _auxiliary.AddRange(openingLamps);
        _mainTarget = Vector2.Zero;
        Direction = BeamDirection.East;
        Level = day;
        ClearAll();
        _broken.Clear();
        _landings.Clear();
        VineReachedLamp = false;
        var opening = day.Opening ?? new DayOpening();
        foreach (var id in opening.BrokenPanes) _broken.Add(id);
        foreach (var s in opening.Plants)
        {
            int slot = s.Y * GridSize + s.X;
            var def = Campaign.Get(s.Species);
            Place(slot, new LevelPlant(s.Stage, s.Growth, 0, false, 0, def.Id, s.RootAge, s.Charge, s.Nodes, s.Buds, 0, s.Column, day.Number - 1,
                FernDirection: s.FernDirection, Form: s.Form, Turn: s.Turn));
        }
        foreach (var s in opening.Vines)
        {
            int slot = AnchorOf(s.Y * GridSize + s.X);
            if (slot >= 0 && _slots[slot] is { Species: SpeciesIds.Bamboo })
                _vines[slot] = new LevelPlant(s.Stage, s.Growth, 0, false, 0, s.Species, s.RootAge, 0, s.Nodes, 0, 0, false, day.Number - 1);
        }
        foreach (var (species, count) in opening.Seeds) _seeds[species] = count;
        RewardPoints = opening.Points;
        AddSeeds(day);
        BeginDay();
    }

    /// <summary>A sunlit cell for each broken pane that has none yet. Mid-day (<paramref name="strict"/> false) a pane with
    /// no free cell waits for the next day instead of stopping the game.</summary>
    private void ChooseLandings(bool strict = true)
    {
        foreach (int pane in _broken.OrderBy(id => id))
        {
            if (_landings.ContainsKey(pane)) continue;
            // No marker takes a landing: not a future one, and not a column either (its light would be lost).
            var cells = Enumerable.Range(0, SlotCount).Where(i => !Campaign.Panes.Any(p => IsMarkerOf(p, i)) && 
                _slots[i]?.Species != SpeciesIds.Sun && (Level.LampControl || !LampCovers(i)) &&
                !_landings.ContainsValue((i % GridSize, i / GridSize))).ToArray();
            if (cells.Length == 0)
            {
                if (strict) throw new InvalidOperationException("No available skylight cell.");
                continue;
            }
            int slot = cells[new Random(CampaignSeed ^ pane).Next(cells.Length)];
            if (Level.SkylightOverrides?.TryGetValue(pane, out var point) == true)
            {
                if (point.Length != 2 || point[0] < 0 || point[0] >= GridSize || point[1] < 0 || point[1] >= GridSize || !cells.Contains(point[1] * GridSize + point[0]))
                    throw new InvalidOperationException("Invalid skylight override.");
                slot = point[1] * GridSize + point[0];
            }
            _landings[pane] = (slot % GridSize, slot / GridSize);
        }
    }

    private void ValidateOpening(LevelDefinition day)
    {
        if (day.Opening == null) return;
        var occupied = new HashSet<int>();
        foreach (var plant in day.Opening.Plants)
        {
            var def = Campaign.Get(plant.Species);
            string location = $"Day {day.Number}: opening {plant.Species} at ({plant.X}, {plant.Y})";
            if (plant.X < 0 || plant.Y < 0 || plant.X > GridSize - def.Width || plant.Y > GridSize - def.Height)
                throw new InvalidOperationException($"{location} extends outside the field.");
            for (int y = plant.Y; y < plant.Y + def.Height; y++)
                for (int x = plant.X; x < plant.X + def.Width; x++)
                {
                    int slot = y * GridSize + x;
                    if (IsReserved(day, slot) && !(plant.Column && plant.Species == SpeciesIds.Bamboo)) throw new InvalidOperationException($"{location} covers a reserved marker at ({x}, {y}).");
                    if (!occupied.Add(slot)) throw new InvalidOperationException($"{location} overlaps another opening plant at ({x}, {y}).");
                }
        }
    }

    private Entry Snapshot() => new((LevelPlant?[])_slots.Clone(), (LevelRemains?[])_remains.Clone(),
        (int[])_owner.Clone(), (LevelPlant?[])_vines.Clone(), new Dictionary<string, int>(_seeds), _broken.ToArray(),
        RewardPoints, (_lampX, _lampY), _mainTarget, Direction, _auxiliary.ToArray());

    public void RestartCurrent()
    {
        TurningActive = TurningReady = false;
        Array.Copy(_entry.Plants, _slots, SlotCount);
        Array.Copy(_entry.Remains, _remains, SlotCount);
        Array.Copy(_entry.Owner, _owner, SlotCount);
        Array.Copy(_entry.Vines, _vines, SlotCount);
        _seeds.Clear();
        foreach (var (k, v) in _entry.Seeds) _seeds[k] = v;
        _broken.Clear();
        _broken.UnionWith(_entry.Broken);
        // 12-08: a pane broken earlier today is whole again, and its sunlight goes with it.
        foreach (int pane in _landings.Keys.Where(id => !_broken.Contains(id)).ToList()) _landings.Remove(pane);
        RewardPoints = _entry.Points;
        (_lampX, _lampY) = _entry.Lamp;
        _mainTarget = _entry.MainTarget;
        _auxiliary.Clear();
        _auxiliary.AddRange(_entry.Auxiliary);
        Direction = _entry.Direction;
        _events.Clear();
        ResetDayState();
    }

    private void ResetDayState()
    {
        ElapsedSeconds = 0;
        Status = LevelRunStatus.Playing;
        BudsMadeToday = 0;
        MovesToday = 0;
        _unblocked.Clear();
        VineReachedLamp = false;
        FernBandMost = 0;
        MutantSeedSlot = -1;
        MutantSeedsMade = 0;
        BudSeedsMade = (0, 0);
        _deaths.Clear();
        _nodeTimes.Clear();
        _produced.Clear();
        FogDeath = LanternInFog = SowedProducedSeed = false;
        _earned.Clear();
        _atBreak.Clear();
        BreakSeconds = -1;
        foreach (var p in _pressures) p.Reset();
        Changed();
    }
}
