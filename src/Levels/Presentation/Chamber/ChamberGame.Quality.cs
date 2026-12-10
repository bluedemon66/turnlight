using Godot;
using OneBeam.Levels.Domain;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>迭代 4：画质档位（GraphicsQuality）和自动降档。</summary>
public partial class ChamberGame
{
    private double _slowSeconds;

    private void SetQuality(GraphicsQuality.Level level)
    {
        GraphicsQuality.Set(level);
        _view.ApplyQuality();
        _overlay.ApplyQuality();
    }

    /// <summary>
    /// 迭代 10: 画面方案 (ChamberLook; interface.look, or the settings' 「画面方案」). Switches at once, the interface
    /// colours included (ChamberStyle.UsePalette repaints what is already built).
    /// </summary>
    private void SetLook(ChamberLook.Kind kind)
    {
        ChamberLook.Set(kind);
        ChamberStyle.UsePalette(ChamberStyle.PaletteFor(kind), this);
        _view.ApplyLook();
        _overlay.ApplyQuality();
    }

    /// <summary>Tests and captures (tests/capture_iterate10.gd): default / paper / dawn / feed.</summary>
    public void SetLookForTest(string name) => SetLook(ChamberLook.Parse(name));

    /// <summary>Tests only (素描地板截图): the stored light of a plant (灯笼草 glows with it).</summary>
    public void SetChargeForTest(int slot, double charge)
    {
        var plants = Field<LevelPlant?>("_slots");
        plants[slot] = plants[slot]! with { Charge = charge };
        Changed();
    }

    /// <summary>Tests and captures (tests/capture_sketch.gd): 12-09 钢笔素描 on / off, overriding interface.sketchFloor.</summary>
    public void SetSketchForTest(bool on)
    {
        ChamberLook.SketchOverride = on;
        _view.ApplyLook();
    }

    /// <summary>Tests and captures (tests/capture_photo_floor.gd): 12-10 贴图地面 on / off, overriding interface.photoFloor.</summary>
    public void SetPhotoFloorForTest(bool on)
    {
        ChamberLook.PhotoOverride = on;
        _view.ApplyLook();
    }

    /// <summary>Tests and captures: 12-10 贴图地面 第二版, the field's frame in metal (true) or wood (false).</summary>
    public void SetPhotoRimForTest(bool metal)
    {
        ChamberLook.MetalRimOverride = metal;
        _view.ApplyLook();
    }

    /// <summary>
    /// interface.qualityAutoLower: while the day runs (no story, no pause), a frame rate under
    /// GraphicsQuality.LowerBelowFps for LowerAfterSeconds in a row drops one step, once per step, never back up.
    /// 迭代 5: the hint line says so (「画面有点吃力，已经调低画质。」).
    /// </summary>
    private void UpdateAutoQuality(double delta)
    {
        if (!AutoLowerOn || _autoQualityOffForTest || GraphicsQuality.Current == GraphicsQuality.Level.Low || !TimeRuns || delta <= 0)
        {
            _slowSeconds = 0;
            return;
        }
        // A fast frame takes back as much time as it lasted, so one quick frame among slow ones does not reset the count.
        _slowSeconds = 1 / delta < GraphicsQuality.LowerBelowFps ? _slowSeconds + delta : Mathf.Max(0, _slowSeconds - delta);
        if (_slowSeconds < GraphicsQuality.LowerAfterSeconds) return;
        _slowSeconds = 0;
        var lower = GraphicsQuality.Current - 1;
        SetQuality(lower);
        GD.Print($"画质自动降到「{GraphicsQuality.Name(lower)}」");
        // 迭代 5: said on the hint line, not done silently (the wording follows 文案定稿's record voice).
        // 迭代 9: was `!_guided` (never said in a normal run); 「引导进行中不说」 is the tutorial step.
        if (_step < 0) Notify("画面有点吃力，已经调低画质。");
    }

    /// <summary>Tests (tests/perf_iterate05.gd): the auto-lower off while measuring.</summary>
    public void SetAutoQualityForTest(bool on) => _autoQualityOffForTest = !on;
    private bool _autoQualityOffForTest;

    /// <summary>Tests: the hint line's current text.</summary>
    public string HintForTest() => _message ?? "";

    /// <summary>Tests: run the auto-lower as if the frame rate had stayed low for long enough.</summary>
    public void ForceAutoLowerForTest() { _slowSeconds = GraphicsQuality.LowerAfterSeconds; UpdateAutoQuality(1.0 / 10); }

    /// <summary>Tests (tests/perf_iterate04.gd): high / medium / low.</summary>
    public void SetQualityForTest(string name) => SetQuality(GraphicsQuality.Parse(name));
}
