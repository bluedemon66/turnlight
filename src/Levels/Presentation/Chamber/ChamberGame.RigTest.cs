using System.Linq;
using OneBeam.Levels.Domain;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>Tests only (tests/capture_bamboo_vine.gd): set 窜天竹 and 菩提藤 to a given state without playing the rules.</summary>
public partial class ChamberGame
{
    /// <summary>迭代 4（tests/perf_iterate04.gd）：PerfProbe 各段每帧平均毫秒，打印后清零。</summary>
    public string PerfReportForTest() => PerfProbe.Report();
    public void PerfResetForTest() => PerfProbe.Reset();

    /// <summary>迭代 13（tests/capture_iterate13.gd）: every plant's darkness back to 0, so nobody dies (a day with its task met).</summary>
    public void KeepAliveForTest()
    {
        var slots = Field<LevelPlant?>("_slots");
        for (int i = 0; i < slots.Length; i++)
            if (slots[i] is { } p) slots[i] = p with { Darkness = 0, Wilted = false };
    }

    /// <summary>A bamboo at <paramref name="slot"/> (planted today, under the day's pane if the slot is its marker).</summary>
    public void SetBambooForTest(int slot, int nodes, double growth)
    {
        var slots = Field<LevelPlant?>("_slots");
        var old = slots[slot];
        int pane = _game.IsReserved(slot) ? _game.GoalPane : old?.Pane ?? 0;
        slots[slot] = old is { Species: SpeciesIds.Bamboo }
            ? old with { Stage = GrowthStage.Normal, Nodes = nodes, Growth = growth, Pane = pane }
            : new LevelPlant(GrowthStage.Normal, growth, 0, false, 0, SpeciesIds.Bamboo, Nodes: nodes, Day: _game.Level.Number, Pane: pane);
        Field<LevelRemains?>("_remains")[slot] = null;
        Field<int>("_owner")[slot] = slot;
        Changed();
    }

    /// <summary>A vine on the column at <paramref name="slot"/>: <paramref name="stage"/>, nodes climbed and growth toward the next.</summary>
    public void SetVineForTest(int slot, int stage, int nodes, double growth)
    {
        var vines = Field<LevelPlant?>("_vines");
        vines[slot] = stage < 0 ? null : new LevelPlant((GrowthStage)stage, growth, 0, false, 0, SpeciesIds.Bodhi, Nodes: nodes, Day: _game.Level.Number);
        Changed();
    }

    /// <summary>The front-most column on the field (highest slot), or -1.</summary>
    public int ColumnForTest() =>
        Enumerable.Range(0, _game.SlotCount).LastOrDefault(i => _game.Slots[i] is { Column: true }, -1);

    public int VineCapForTest(int slot) => _game.VineCap(slot);
    public int GridForTest() => _game.GridSize;

    /// <summary>Look up at the glass over <paramref name="slot"/> (<paramref name="rise"/> above it, 0 = at the glass).</summary>
    public void GazeAtGlassForTest(int slot, float weight, float rise)
    {
        var c = _view.CellCenter(slot);
        c.Y = _view.GlassHeightAt(c) + rise;
        _view.Gaze(c, weight);
    }

    public void RestoreCameraForTest() => _view.RestoreCamera();
    public string EndingDebugForTest() => _overlay.EndingRig is { } rig ? rig.DebugText : "none";
    public int NodesAtForTest(int slot) => _game.Slots[slot]?.Nodes ?? 0;
}
