using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace OneBeam.Levels.Domain;

/// <summary>迭代 8: a plant (or vine) and the slot it stands in.</summary>
public sealed record SavedPlant(int Slot, LevelPlant Plant);
/// <summary>迭代 8: remains and their slot.</summary>
public sealed record SavedRemains(int Slot, LevelRemains Remains);
/// <summary>迭代 8: an auxiliary lamp (position and target cell).</summary>
public sealed record SavedLamp(float X, float Y, float TargetX, float TargetY);
/// <summary>迭代 8: where a broken pane's light lands.</summary>
public sealed record SavedLanding(int Pane, int X, int Y);

/// <summary>
/// 迭代 8: the field as the day opened (the same state 「重开这一天」 goes back to): what grows where, seeds, points,
/// broken panes, lamps. Saved at each day's start so 「继续」 opens that day again as it was. Plain data for JSON.
/// </summary>
public sealed record DayStartSave(int Day, int GridSize, int CampaignSeed, SavedPlant[] Plants, SavedRemains[] Remains,
    SavedPlant[] Vines, int[] Owner, Dictionary<string, int> Seeds, int[] Broken, int Points, double LampX, double LampY,
    float TargetX, float TargetY, BeamDirection Direction, SavedLamp[] Auxiliary, SavedLanding[] Landings);

public sealed partial class LevelSimulation
{
    /// <summary>迭代 8: the state this day opened with (the restart point), whatever has happened since.</summary>
    public DayStartSave ExportDayStart()
    {
        var e = _entry;
        SavedPlant[] Plants(LevelPlant?[] cells) => cells.Select((p, i) => (p, i)).Where(t => t.p != null).Select(t => new SavedPlant(t.i, t.p!)).ToArray();
        return new DayStartSave(Level.Number, GridSize, CampaignSeed, Plants(e.Plants),
            e.Remains.Select((r, i) => (r, i)).Where(t => t.r != null).Select(t => new SavedRemains(t.i, t.r!)).ToArray(),
            Plants(e.Vines), (int[])e.Owner.Clone(), new Dictionary<string, int>(e.Seeds), (int[])e.Broken.Clone(), e.Points,
            e.Lamp.X, e.Lamp.Y, e.MainTarget.X, e.MainTarget.Y, e.Direction,
            e.Auxiliary.Select(a => new SavedLamp(a.Position.X, a.Position.Y, a.Target.X, a.Target.Y)).ToArray(),
            _landings.Where(l => e.Broken.Contains(l.Key)).Select(l => new SavedLanding(l.Key, l.Value.X, l.Value.Y)).ToArray());
    }

    /// <summary>
    /// 迭代 8: a simulation standing at the opening of a saved day. Throws (ArgumentException / InvalidOperationException)
    /// when the save does not fit the day or the field; the caller treats that as no save.
    /// </summary>
    public static LevelSimulation ResumeDay(GrowthRules rules, LevelDefinition day, CampaignRules campaign, DayStartSave save)
    {
        ArgumentNullException.ThrowIfNull(save);
        ArgumentNullException.ThrowIfNull(day);
        if (save.Day != day.Number) throw new ArgumentException("The save is of another day.", nameof(save));
        int size = save.GridSize;
        if (size <= 0 || size > 16 || (day.GridSize is { } g && g != size)) throw new ArgumentException("The save's field does not fit the day.", nameof(save));
        var sim = new LevelSimulation(rules, day, size, campaign, save.CampaignSeed);
        sim.ApplyDayStart(save);
        return sim;
    }

    private void ApplyDayStart(DayStartSave s)
    {
        int count = GridSize * GridSize;
        bool InField(int slot) => slot >= 0 && slot < count;
        void Known(string species) { if (!Campaign.Knows(species)) throw new InvalidOperationException($"Unknown species {species}."); }
        ClearAll();
        _broken.Clear();
        _landings.Clear();
        _auxiliary.Clear();
        foreach (var p in s.Plants ?? Array.Empty<SavedPlant>())
        {
            if (!InField(p.Slot) || p.Plant == null) throw new InvalidOperationException("A saved plant is outside the field.");
            Known(p.Plant.Species);
            _slots[p.Slot] = p.Plant;
        }
        foreach (var r in s.Remains ?? Array.Empty<SavedRemains>())
        {
            if (!InField(r.Slot) || r.Remains == null || _slots[r.Slot] != null) throw new InvalidOperationException("Saved remains do not fit.");
            _remains[r.Slot] = r.Remains;
        }
        foreach (var v in s.Vines ?? Array.Empty<SavedPlant>())
        {
            if (!InField(v.Slot) || v.Plant == null) throw new InvalidOperationException("A saved vine is outside the field.");
            Known(v.Plant.Species);
            _vines[v.Slot] = v.Plant;
        }
        if (s.Owner is { } owner && owner.Length == count && owner.All(o => o == -1 || InField(o))) Array.Copy(owner, _owner, count);
        else for (int i = 0; i < count; i++) _owner[i] = _slots[i] != null || _remains[i] != null ? i : -1;
        foreach (var (species, n) in s.Seeds ?? new Dictionary<string, int>())
        {
            Known(species);
            if (n > 0) _seeds[species] = n;
        }
        foreach (int pane in s.Broken ?? Array.Empty<int>()) _broken.Add(pane);
        foreach (var l in s.Landings ?? Array.Empty<SavedLanding>())
            if (l.X >= 0 && l.Y >= 0 && l.X < GridSize && l.Y < GridSize) _landings[l.Pane] = (l.X, l.Y);
        RewardPoints = Math.Max(0, s.Points);
        if (!double.IsFinite(s.LampX) || !double.IsFinite(s.LampY)) throw new InvalidOperationException("Bad lamp.");
        (_lampX, _lampY) = (s.LampX, s.LampY);
        _mainTarget = new Vector2(s.TargetX, s.TargetY);
        Direction = s.Direction;
        foreach (var a in s.Auxiliary ?? Array.Empty<SavedLamp>())
            _auxiliary.Add(new AuxiliaryLamp(new Vector2(a.X, a.Y), new Vector2(a.TargetX, a.TargetY)));
        TurningActive = TurningReady = _turningSeen = false;
        OpeningDeaths = 0;
        VineReachedLamp = false;
        _light = null;
        ChooseLandings();
        BuildPressures();
        _entry = Snapshot();
        _events.Clear();
        ResetDayState();
    }
}
