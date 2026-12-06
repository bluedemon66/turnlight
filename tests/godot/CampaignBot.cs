using System.Linq;
using Godot;
using OneBeam.Levels.Domain;
using OneBeam.Levels.Presentation.Chamber;

/// <summary>
/// Tests only (tests/campaign_days.gd): the planning bot of CampaignChecks playing the day that the
/// chamber scene shows, on the scene's own simulation. Compiled into OneBeam only in Debug.
/// </summary>
public partial class CampaignBot : Node
{
    private double _time, _next;

    private AuxiliaryLamp[]? _daySixLamps;
    public void LoadLateOpening(ChamberGame game, int day) => game.LoadOpening(day, false, _daySixLamps);

    public void Begin() => _time = _next = 0;

    /// <summary>Think and let <paramref name="seconds"/> of game time pass, in 0.05 s steps.</summary>
    public void Play(ChamberGame game, double seconds)
    {
        var sim = game.Simulation;
        for (double t = 0; t < seconds && sim.Status == OneBeam.Levels.Domain.LevelRunStatus.Playing; t += .05)
        {
            CampaignChecks.Think(sim, CampaignChecks.Cap(sim.Level.Number), _time, ref _next);
            sim.Advance(.05);
            _time += .05;
        }
        if (sim.Level.Number == 6 && sim.Status == LevelRunStatus.Won)
            _daySixLamps = sim.Auxiliary.ToArray();
    }
}
