using System;
using System.Collections.Generic;
using System.Linq;

namespace OneBeam.Levels.Domain;

public sealed partial class LevelSimulation
{
    public static readonly IReadOnlyList<BeamDirection> CardinalDirections =
        Array.AsReadOnly(new[] { BeamDirection.East, BeamDirection.South, BeamDirection.West, BeamDirection.North });

    public bool CanDirectFern(int slot) => slot >= 0 && slot < SlotCount && _slots[slot] is { } plant &&
        Campaign.Get(plant.Species).Trait("refract") is { } trait && (int)plant.Stage >= trait["fromStage", 2];

    public bool DirectFern(int slot, BeamDirection direction)
    {
        if (TurningActive || Status != LevelRunStatus.Playing || !CanDirectFern(slot) || !CardinalDirections.Contains(direction)) return false;
        _slots[slot] = _slots[slot]! with { FernDirection = direction };
        Changed();
        return true;
    }

    public IEnumerable<int> Ray(int from, BeamDirection direction, int length)
    {
        var (dx, dy) = Step(direction);
        for (int k = 1; k <= length; k++)
        {
            int x = from % GridSize + k * dx, y = from / GridSize + k * dy;
            if (x < 0 || y < 0 || x >= GridSize || y >= GridSize) yield break;
            yield return y * GridSize + x;
        }
    }

    /// <summary>
    /// 折光蕨: a fern in normal or strong light sends that light on along its direction, to the edge
    /// of the field (or Length cells). The light leaves undimmed and loses DropPerPlant tiers behind
    /// every living plant it passes; a fern on the way counts as a plant and sends on what it receives.
    /// </summary>
    private void EmitPlantLight(LightField field)
    {
        var sent = new LightTier[SlotCount];
        for (bool again = true; again;)
        {
            again = false;
            for (int i = 0; i < SlotCount; i++)
            {
                if (_slots[i] is not { Wilted: false, FernDirection: { } direction } plant) continue;
                var trait = Campaign.Get(plant.Species).Trait("refract")!;
                var input = field.Tier[i];
                if ((int)input < (int)trait["minInputTier", 2] || input <= sent[i]) continue;
                sent[i] = input;
                again = true;
                int tier = (int)input - (int)trait["tierDrop", 0];
                int length = (int)trait["length", 0], drop = (int)trait["dropPerPlant", 1];
                bool empty = trait["countEmpty", 0] > 0, remains = trait["countRemains", 0] > 0;
                int end = i;
                foreach (int cell in Ray(i, direction, length > 0 ? length : GridSize))
                {
                    if (tier <= 0) break;
                    // 传出去的光带在雾里降不降档: fogProof (占位：不降).
                    var given = (LightTier)tier;
                    if (trait["fogProof", 1] <= 0 && !IsShielded(cell))
                        foreach (var p in _pressures) given = p.Filter(cell, given);
                    field.Raise(cell, given);
                    end = cell;
                    int anchor = _owner[cell];
                    bool passes = anchor < 0 ? empty : _slots[anchor] != null || remains;
                    if (passes) tier -= drop;
                }
                field.FernBands.RemoveAll(band => band.From == i);
                if (end != i) field.FernBands.Add((i, end, (LightTier)Math.Max(0, (int)input - (int)trait["tierDrop", 0])));
            }
        }
    }

    public int OpeningDeaths { get; private set; }
    public bool TurningActive { get; private set; }
    public bool TurningReady { get; private set; }

    public void StartTurning()
    {
        if (Level.TurningSpeed <= 0 || TurningActive || _turningSeen) return;
        TurningActive = true;
        _turningSeen = true;
    }
    private bool _turningSeen;

    public void AdvanceTurning(double realSeconds)
    {
        if (!TurningActive || TurningReady) return;
        double limit = Level.TurningSpeed * Level.TurningTimeout;
        double remaining = Math.Min(realSeconds * Level.TurningSpeed, limit - ElapsedSeconds);
        while (remaining > Epsilon && !TurningReady)
        {
            double slice = Math.Min(SweepSlice, remaining);
            Advance(slice);
            remaining -= slice;
            TurningReady = _deaths.Count > 0 || ElapsedSeconds >= limit - Epsilon || Status != LevelRunStatus.Playing;
        }
    }

    public void FinishTurning()
    {
        if (!TurningActive || !TurningReady) return;
        TurningActive = TurningReady = false;
        for (int i = 0; i < SlotCount; i++)
        {
            if (_slots[i] is { } p) _slots[i] = p with { Darkness = 0, Wilted = false };
            if (_vines[i] is { } v) _vines[i] = v with { Darkness = 0, Wilted = false };
        }
        OpeningDeaths = _deaths.Count;
        _events.Clear();
        ResetDayState();
        _entry = Snapshot();
    }
}
