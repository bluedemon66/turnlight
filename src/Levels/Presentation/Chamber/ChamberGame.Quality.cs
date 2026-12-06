using Godot;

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
    /// interface.qualityAutoLower: while the day runs (no story, no pause), a frame rate under
    /// GraphicsQuality.LowerBelowFps for LowerAfterSeconds in a row drops one step, once per step, never back up.
    /// </summary>
    private void UpdateAutoQuality(double delta)
    {
        if (!Ui.QualityAutoLower || GraphicsQuality.Current == GraphicsQuality.Level.Low || !TimeRuns || delta <= 0)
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
    }

    /// <summary>Tests (tests/perf_iterate04.gd): high / medium / low.</summary>
    public void SetQualityForTest(string name) => SetQuality(GraphicsQuality.Parse(name));
}
