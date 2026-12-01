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
public sealed class LevelSimulation
{
    private const double Epsilon = 1e-9;
    // Longest simulated slice while the beam sweeps or the campaign's timers run.
    private const double SweepSlice = .05;

    private readonly LevelPlant?[] _slots;
    private readonly LevelRemains?[] _remains;
    private readonly int[] _owner;                 // anchor slot of what covers each cell, or -1
    private readonly LevelPlant?[] _vines;         // vines on columns, by the column's slot
    private readonly Dictionary<string, int> _seeds = new();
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
        Dictionary<string, int> Seeds, int[] Broken, int Points, (double X, double Y) Lamp, int LampTarget,
        BeamDirection Direction);

    public LevelDefinition Level { get; private set; }
    public GrowthRules Rules { get; }
    public CampaignRules Campaign { get; }
    public int GridSize { get; }
    public int SlotCount => _slots.Length;
    /// <summary>Plants by their slot (the top-left cell of their footprint). Other covered cells hold null; see <see cref="AnchorOf"/>.</summary>
    public IReadOnlyList<LevelPlant?> Slots { get; }
    /// <summary>Withered remains by slot (only with GrowthRules.LeaveRemains). A slot holds a plant or remains, never both.</summary>
    public IReadOnlyList<LevelRemains?> Remains { get; }
    /// <summary>Vines (菩提藤) by the slot of the column they climb.</summary>
    public IReadOnlyList<LevelPlant?> Vines { get; }
    /// <summary>Reward points (关卡具体数值 4.3): pay for the shovel and the seed shop.</summary>
    public int RewardPoints { get; private set; }
    public LevelRunStatus Status { get; private set; }
    public double ElapsedSeconds { get; private set; }
    public double RemainingSeconds => Level.Unlimited ? double.PositiveInfinity : Level.DurationSeconds - ElapsedSeconds;
    public Vector2 LampPosition => new((float)_lampX, (float)_lampY);
    public int LampTarget { get; private set; }
    public BeamDirection Direction { get; private set; }
    public bool IsLampMoving => _lampX != LampTarget % GridSize || _lampY != LampTarget / GridSize;
    public int AvailableSeeds => _seeds.Values.Sum();
    public IReadOnlyDictionary<string, int> Seeds => _seeds;
    public int BudsMadeToday { get; private set; }
    public bool VineReachedLamp { get; private set; }
    public IReadOnlyList<(string Species, int PlantedDay)> DeathsToday => _deaths;
    /// <summary>Reward points earned at the end of the day just won, with what for.</summary>
    public IReadOnlyList<(string Text, int Points)> Earned => _earned;
    private readonly List<(string Text, int Points)> _earned = new();
    public IReadOnlyList<IPressure> Pressures => _pressures;

    public LevelSimulation(GrowthRules rules, LevelDefinition level, int gridSize, CampaignRules? campaign = null)
    {
        ArgumentNullException.ThrowIfNull(rules);
        rules.Validate();
        if (gridSize <= 0 || (long)gridSize * gridSize > Array.MaxLength)
            throw new ArgumentOutOfRangeException(nameof(gridSize));
        if (level == null || !level.IsValidFor(gridSize)) throw new ArgumentException("Invalid level.", nameof(level));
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

    public bool CanSow(string species) => SeedCount(species) > 0 &&
        (Level.Phase == LevelPhases.Experiment || Level.Seeds?.ContainsKey(species) == true);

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

    private bool IsReserved(LevelDefinition day, int slot) => day.ReserveMarkers && slot >= 0 && slot < SlotCount &&
        Campaign.Panes.Any(p => p.Marker is [var x, var y] && x == slot % GridSize &&
            slot / GridSize >= y && slot / GridSize < y + Campaign.Get(SpeciesIds.Bamboo).Height);

    private bool Fits(SpeciesDefinition def, int slot, bool forSowing = false)
    {
        int x0 = slot % GridSize, y0 = slot / GridSize;
        if (x0 + def.Width > GridSize || y0 + def.Height > GridSize) return false;
        for (int y = y0; y < y0 + def.Height; y++)
            for (int x = x0; x < x0 + def.Width; x++)
                if (_owner[y * GridSize + x] >= 0 || (forSowing && IsReserved(y * GridSize + x))) return false;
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
        slot >= 0 && slot < SlotCount && InBeam(slot, _lampX, _lampY);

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

    public bool IsFogged(int slot) => _pressures.Any(p => p.Covers(slot));
    public bool IsGlowing(int slot) => _stored.Glowing.Contains(slot);

    private LightField ComputeLight(double lampX, double lampY)
    {
        var field = new LightField(GridSize);
        _lamp.X = lampX;
        _lamp.Y = lampY;
        foreach (var source in _sources.Where(s => !s.Emitter)) source.Emit(this, field);
        for (int i = 0; i < field.Tier.Length; i++)
            if (!field.FogProof[i])
                foreach (var p in _pressures) field.Tier[i] = p.Filter(i, field.Tier[i]);
        foreach (var source in _sources.Where(s => s.Emitter)) source.Emit(this, field);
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
        if (Status != LevelRunStatus.Playing || !CanSow(species) || slot < 0 || slot >= SlotCount) return false;
        var def = Campaign.Get(species);
        var plant = new LevelPlant(Species: def.Id, Day: Level.Number);
        if (def.OnColumn)
        {
            int column = AnchorOf(slot);
            if (column < 0 || _slots[column] is not { Column: true } || _vines[column] != null) return false;
            _vines[column] = plant;
            slot = column;
        }
        else
        {
            if (!Fits(def, slot, forSowing: true)) return false;
            Place(slot, plant);
        }
        _seeds[species]--;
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
        if (Status != LevelRunStatus.Playing || anchor < 0 || RewardPoints < Rules.ShovelCost ||
            _slots[anchor] is { Column: true }) return false;
        RewardPoints -= Rules.ShovelCost;
        string? species = _slots[anchor]?.Species ?? _remains[anchor]?.Species;
        Clear(anchor);
        _events.Add(new LevelEvent(LevelEventKind.Shovelled, anchor, species));
        Changed();
        return true;
    }

    /// <summary>Harvest a mother: its species' harvest seeds (GrowthRules.HarvestSeeds), and the plant goes without remains.</summary>
    public bool TryHarvest(int slot)
    {
        int anchor = AnchorOf(slot);
        if (Status != LevelRunStatus.Playing || anchor < 0 || _slots[anchor] is not { Stage: GrowthStage.Mother } plant) return false;
        var def = Campaign.Get(plant.Species);
        if (Level.Phase != LevelPhases.Experiment || !def.CanHarvest) return false;
        int seeds = def.HarvestSeeds ?? Rules.HarvestSeeds;
        Clear(anchor);
        _seeds[plant.Species] = SeedCount(plant.Species) + seeds;
        _events.Add(new LevelEvent(LevelEventKind.Harvested, anchor, plant.Species, seeds));
        Changed();
        return true;
    }

    public bool CanHarvest(int slot) =>
        Level.Phase == LevelPhases.Experiment && AnchorOf(slot) is var a && a >= 0 && _slots[a] is { Stage: GrowthStage.Mother } p && Campaign.Get(p.Species).CanHarvest;

    /// <summary>Buy a seed with reward points (商店). Only species with a price.</summary>
    public bool TryBuySeed(string species)
    {
        if (Status != LevelRunStatus.Playing || Level.Phase != LevelPhases.Experiment || !Campaign.Shop.TryGetValue(species, out int price) || RewardPoints < price) return false;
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
        if (Status != LevelRunStatus.Playing || sun < 0 || target < 0 || sun == target ||
            _slots[sun] is not { Buds: > 0 } giver) return false;
        bool vine = _vines[target] != null;
        var plant = vine ? _vines[target]! : _slots[target];
        if (plant == null || (plant.Column && !vine)) return false;
        _slots[sun] = giver with { Buds = giver.Buds - 1 };
        double darkness = Math.Max(0, plant.Darkness - Rules.BudDarkRelief);
        var healed = plant with { Darkness = darkness, Wilted = plant.Wilted && darkness > Rules.RecoverDark + Epsilon };
        if (plant.Wilted && !healed.Wilted) _events.Add(new LevelEvent(LevelEventKind.Recovered, target, plant.Species));
        var grown = Grow(healed, Rules.BudGrowth, target, vine);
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
        int last = GridSize - 1;
        int reach = Level.LightRange - 1;
        var (dx, dy) = Step(direction);
        static int Fit(int value, int sign, int last, int reach) =>
            sign > 0 ? Math.Clamp(value, 0, last - reach) : sign < 0 ? Math.Clamp(value, reach, last) : value;
        return (Fit(x, dx, last, reach), Fit(y, dy, last, reach));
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
        if (target < 0 || ClampLampTarget(target) != target || target == LampTarget) return false;
        LampTarget = target;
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
        var target = (X: LampTarget % GridSize, Y: LampTarget / GridSize);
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
        LampTarget = y * GridSize + x;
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
            double slice = remaining;
            double nextX = _lampX;
            double nextY = _lampY;
            int targetX = LampTarget % GridSize;
            int targetY = LampTarget / GridSize;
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
                if (next == null) Die(i, plant);
                else _slots[i] = next;
            }
            if (_vines[i] is { } vine)
            {
                var next = AdvancePlant(vine, LightTier.None, seconds, IsFogged(i), false, i, vine: true);
                if (next == null)
                {
                    _vines[i] = null;
                    _deaths.Add((vine.Species, vine.Day));
                    _events.Add(new LevelEvent(LevelEventKind.Died, i, vine.Species));
                }
                else _vines[i] = next;
            }
        }
        AfterGrowth();
    }

    private void Die(int anchor, LevelPlant plant)
    {
        var def = Campaign.Get(plant.Species);
        Occupy(anchor, def.Width, def.Height, false);
        _slots[anchor] = null;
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
        LightTier.Direct => (Rules.DirectGrowthPerSecond, Rules.DirectDarkPerSecond),
        LightTier.Standard => (Rules.LightGrowthPerSecond, Rules.LightDarkPerSecond),
        LightTier.Weak => (Rules.WeakGrowthPerSecond, Rules.WeakDarkPerSecond),
        _ => (0, 0),
    };

    private LevelPlant? AdvancePlant(LevelPlant plant, LightTier tier, double seconds, bool fogged, bool glowing, int slot, bool vine)
    {
        if (plant.Column) return plant;   // a column has broken through: no darkness, no growth
        var def = Campaign.Get(plant.Species);
        plant = Charge(plant, def, tier, seconds, fogged, glowing);
        if (tier == LightTier.None)
        {
            double rate = def.Dark(Rules, plant.Stage) * (1 - Rules.RootAgeDarkRelief * plant.RootAge);
            double dark = plant.Darkness + seconds * rate;
            var stage = Rules.Stages[(int)plant.Stage];
            if (dark >= stage.DieAt - Epsilon) return null;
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
        return Grow(grown, seconds * growthRate * def.GrowthRate, slot, vine);
    }

    /// <summary>storeLight: charge under standard or direct light from FromStage; drain while glowing (more in fog).</summary>
    private static LevelPlant Charge(LevelPlant plant, SpeciesDefinition def, LightTier tier, double seconds, bool fogged, bool glowing)
    {
        var trait = def.Trait(TraitTypes.StoreLight);
        if (trait == null || (int)plant.Stage < (int)trait["fromStage", 2]) return plant;
        double charge = plant.Charge;
        if (tier == LightTier.Standard) charge += trait["chargeStandard", 1] * seconds;
        else if (tier == LightTier.Direct) charge += trait["chargeDirect", 2] * seconds;
        if (glowing) charge -= (fogged ? trait["fogDrain", 2] : trait["drain", 1]) * seconds;
        return plant with { Charge = Math.Clamp(charge, 0, trait["capacity", 60]) };
    }

    /// <summary>Add growth: stages, then at the top stage seeds, buds or nodes.</summary>
    private LevelPlant Grow(LevelPlant plant, double amount, int slot, bool vine)
    {
        var def = Campaign.Get(plant.Species);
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
                _events.Add(new LevelEvent(vine ? LevelEventKind.VineClimbed : LevelEventKind.NodeGrown, slot, plant.Species, nodes));
            }
            if (nodes >= cap) growth = Math.Min(growth, per);
            return plant with { Growth = growth, Nodes = nodes };
        }
        if (stage == GrowthStage.Mother && (def.SeedsPerSet ?? Rules.SeedsPerHarvest) is var perSet && perSet > 0)
        {
            int produced = plant.SeedsProduced;
            double threshold = Rules.FirstSeedGrowth + produced * Rules.SeedGrowthIncrement;
            if (Level.Phase != LevelPhases.Experiment) return plant with { Growth = Math.Min(growth, threshold) };
            while (growth + Epsilon >= threshold)
            {
                growth = Math.Max(0, growth - threshold);
                produced++;
                _seeds[plant.Species] = SeedCount(plant.Species) + perSet;
                _events.Add(new LevelEvent(LevelEventKind.SeedMade, slot, plant.Species, perSet));
                threshold = Rules.FirstSeedGrowth + produced * Rules.SeedGrowthIncrement;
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

    /// <summary>A vine winds up its column, then ExtraNodes more around the lamp.</summary>
    public int VineCap(int column)
    {
        var vine = _vines[column];
        var trait = vine == null ? null : Campaign.Get(vine.Species).Trait(TraitTypes.Climb);
        return (_slots[column]?.Nodes ?? 0) + (int)(trait?["extraNodes", 3] ?? 3);
    }

    public double Vitality => _slots.Concat(_vines).Sum(p => p == null ? 0 : VitalityOf(p));

    public double VitalityOf(LevelPlant p) =>
        Campaign.Get(p.Species).StageVitality(Rules, p.Stage) * (p.Wilted ? Rules.WiltMultiplier : 1) *
        (1 + Rules.RootAgeVitality * p.RootAge);

    // ---- Judging -----------------------------------------------------------------------------

    private void Judge(bool timeUp)
    {
        if (Status != LevelRunStatus.Playing) return;
        if (Level.Fail.Any(c => Conditions.Holds(c, this))) { Finish(won: false); return; }
        var goal = Level.Goal;
        bool met = goal.All.All(c => Conditions.Holds(c, this));
        if (goal.Immediate && met) Finish(won: true);
        else if (timeUp) Finish(won: !goal.Immediate && met);
    }

    private void Finish(bool won)
    {
        Status = won ? LevelRunStatus.Won : LevelRunStatus.Lost;
        _earned.Clear();
        if (won && Level.Rewards is { } r)
        {
            if (r.Pass > 0) _earned.Add(("通关", r.Pass));
            foreach (var task in r.Tasks)
                if (Conditions.Holds(task, this)) _earned.Add((Conditions.Describe(task, this), task.Points));
            foreach (var (text, points) in _earned)
            {
                RewardPoints += points;
                _events.Add(new LevelEvent(LevelEventKind.RewardEarned, Value: points, Text: text));
            }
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
        if (Level.Fog.Count > 0) _pressures.Add(new FogPressure(Level, GridSize));
    }

    public bool TryStartNext(LevelDefinition next)
    {
        if (Status != LevelRunStatus.Won || next == null || next.Number != Level.Number + 1 ||
            !next.IsValidFor(GridSize)) return false;
        Level = next;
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
        if (next.ClearField) ClearAll();
        AddSeeds(next);
        BeginDay();
        return true;
    }

    /// <summary>A plant that lived through the night: darkness cleared, one more year of root.</summary>
    private LevelPlant Survived(LevelPlant p) => p with
    {
        Darkness = 0, Wilted = false, BudsToday = 0, RootAge = Math.Min(Rules.MaxRootAge, p.RootAge + 1)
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
        foreach (var at in Level.PlantAt) PlantAtStart(at);
        if (Level.LampOver != null) StopLampOver(Level.LampOver);
        int x = Snap(_lampX), y = Snap(_lampY);
        var anchor = ClampAnchor(x, y, Direction);
        if (anchor != (x, y)) (_lampX, _lampY) = anchor;
        LampTarget = ClampLampTarget(LampTarget);
        BuildPressures();
        _entry = Snapshot();
        ResetDayState();
    }

    /// <summary>
    /// 二阶段: a seed goes onto a pane's marker. If something stands there, the first free spot under
    /// the same pane is used; if there is none, what stands on the marker is cleared away.
    /// </summary>
    private void PlantAtStart(PlantAtDefinition at)
    {
        var def = Campaign.Get(at.Species);
        var pane = Campaign.Panes.FirstOrDefault(p => p.Id == at.Pane);
        int[] cell = at.Cell ?? pane?.Marker ?? Array.Empty<int>();
        if (cell.Length < 2) return;
        int marker = cell[1] * GridSize + cell[0];
        int spot = Fits(def, marker) ? marker : -1;
        if (spot < 0 && pane != null)
            for (int y = pane.Y; y + def.Height <= pane.Y + pane.Size && spot < 0; y++)
                for (int x = pane.X; x + def.Width <= pane.X + pane.Size && spot < 0; x++)
                    if (x < GridSize && y < GridSize && Fits(def, y * GridSize + x)) spot = y * GridSize + x;
        if (spot < 0)
        {
            for (int y = cell[1]; y < cell[1] + def.Height && y < GridSize; y++)
                for (int x = cell[0]; x < cell[0] + def.Width && x < GridSize; x++)
                    {
                        int a = AnchorOf(y * GridSize + x);
                        if (a < 0 || _slots[a] is { Species: SpeciesIds.Sun } or { Column: true }) continue;
                        string? species = _slots[a]?.Species ?? _remains[a]?.Species;
                        _events.Add(new LevelEvent(_slots[a] == null ? LevelEventKind.RemainsCleared : LevelEventKind.Displaced, a, species));
                        Clear(a);
                    }
            if (!Fits(def, marker))
            {
                _events.Add(new LevelEvent(LevelEventKind.Displaced, Species: def.Id, Text: "blocked"));
                return;
            }
            spot = marker;
        }
        int goalPane = Level.Goal.All.Any(c => c.Type == Conditions.BreakPane && c.Pane == at.Pane) ? at.Pane : 0;
        Place(spot, new LevelPlant(Species: def.Id, Day: Level.Number, Pane: goalPane));
        _events.Add(new LevelEvent(LevelEventKind.Planted, spot, def.Id));
    }

    /// <summary>
    /// Debug (跳到第 N 天): start <paramref name="day"/> on its expected opening field instead of
    /// whatever the days before left.
    /// </summary>
    public void StartDay(LevelDefinition day)
    {
        if (day == null || !day.IsValidFor(GridSize)) throw new ArgumentException("Invalid level.", nameof(day));
        ValidateOpening(day);
        (_lampX, _lampY) = (0, 0);
        LampTarget = 0;
        Direction = BeamDirection.East;
        Level = day;
        ClearAll();
        _broken.Clear();
        VineReachedLamp = false;
        var opening = day.Opening ?? new DayOpening();
        foreach (var id in opening.BrokenPanes) _broken.Add(id);
        foreach (var s in opening.Plants)
        {
            int slot = s.Y * GridSize + s.X;
            var def = Campaign.Get(s.Species);
            Place(slot, new LevelPlant(s.Stage, s.Growth, 0, false, 0, def.Id, s.RootAge, s.Charge, s.Nodes, s.Buds, 0, s.Column, day.Number - 1));
        }
        foreach (var s in opening.Vines)
        {
            int slot = AnchorOf(s.Y * GridSize + s.X);
            if (slot >= 0 && _slots[slot] is { Column: true })
                _vines[slot] = new LevelPlant(s.Stage, s.Growth, 0, false, 0, s.Species, s.RootAge, 0, s.Nodes, 0, 0, false, day.Number - 1);
        }
        foreach (var (species, count) in opening.Seeds) _seeds[species] = count;
        RewardPoints = opening.Points;
        AddSeeds(day);
        BeginDay();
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
        RewardPoints, (_lampX, _lampY), LampTarget, Direction);

    public void RestartCurrent()
    {
        Array.Copy(_entry.Plants, _slots, SlotCount);
        Array.Copy(_entry.Remains, _remains, SlotCount);
        Array.Copy(_entry.Owner, _owner, SlotCount);
        Array.Copy(_entry.Vines, _vines, SlotCount);
        _seeds.Clear();
        foreach (var (k, v) in _entry.Seeds) _seeds[k] = v;
        _broken.Clear();
        _broken.UnionWith(_entry.Broken);
        RewardPoints = _entry.Points;
        (_lampX, _lampY) = _entry.Lamp;
        LampTarget = _entry.LampTarget;
        Direction = _entry.Direction;
        _events.Clear();
        ResetDayState();
    }

    private void ResetDayState()
    {
        ElapsedSeconds = 0;
        Status = LevelRunStatus.Playing;
        BudsMadeToday = 0;
        VineReachedLamp = false;
        _deaths.Clear();
        _earned.Clear();
        foreach (var p in _pressures) p.Reset();
        Changed();
    }
}
