using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OneBeam.Levels.Domain;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>
/// 12-08 三段 CG (落雪 12-08；art/cg，CutscenePlayer):
/// CG1 第 6 天开头 — entering day 6 (from day 5's result, a jump, the title's 继续), before the day's opening line and
///     first hints; 「重来」 does not play it again (Restart never comes here).
/// CG3 首次破顶之后 — the day the first pane breaks (day 8), after the pane's breaking and the seed show, before the
///     result card. Days 10 and 11 break later panes: not played.
/// CG4 大结局之后 — day 12, after 「这里是一间实验室。」 and the black, before the two black lines and the name. A step of
///     the ending's StoryScene, so clicking through the ending still arrives at it.
/// While one plays the day's time stands (TimeRuns), the game takes no input (CutscenePlayer takes it all), the music is
/// faded out (SoundDirector.SetCutscene) and comes back after. Each CG plays at most once per day entered.
/// Switch: interface.cutscenes (false = as before). Scripted runs (--script) never play them unless a test asks.
/// </summary>
public partial class ChamberGame
{
    private CutscenePlayer _cutscene = null!;
    private bool? _cutscenesForTest;
    private bool _cg3Pending;
    /// <summary>The CGs already played on the day entered last (a restart keeps it; entering a day clears it).</summary>
    private readonly HashSet<string> _cgSeen = new();

    private bool CutscenesOn => _cutscenesForTest ?? (Ui.Cutscenes && _guided);
    private bool CutscenePlaying => _cutscene.Playing;

    public void SetCutscenesForTest(bool on) => _cutscenesForTest = on;
    public bool CutscenePlayingForTest() => _cutscene.Playing;
    public string CutsceneForTest() => _cutscene.Current;
    public void SkipCutsceneForTest() => _cutscene.SkipForTest();

    private void BuildCutscenes()
    {
        _cutscene = new CutscenePlayer();
        AddChild(_cutscene);   // the last child: its _Input comes before the game's
    }

    /// <summary>Play one CG with the music faded out; <paramref name="done"/> runs once when it ends, is skipped or cannot load.</summary>
    private void PlayCutscene(string path, Action done)
    {
        _cgSeen.Add(path);
        CloseAllCards();
        _sound.SetCutscene(true);
        _cutscene.Play(path, () =>
        {
            _sound.SetCutscene(false);
            done();
        });
    }

    /// <summary>The day is being left some other way (ResetInterface): stop a CG without its done action.</summary>
    private void DropCutscene()
    {
        _cg3Pending = false;
        if (!_cutscene.Playing) return;
        _cutscene.Abort();
        _sound.SetCutscene(false);
    }

    /// <summary>A day was entered (NextDay, LoadOpening — not a restart): CG1 if it is day 6.</summary>
    private void CutsceneOnEnter()
    {
        _cgSeen.Clear();
        if (!CutscenesOn || _game.Level.Number != 6) return;
        PlayCutscene(CutscenePlayer.Cg1, () => _view.Arrive(Ui.CameraArriveSeconds, Ui.CameraArriveZoom));
    }

    /// <summary>
    /// DayOver, a won day that goes to the plain result: if this win broke the first pane, hold the result for CG3.
    /// It starts in <see cref="UpdateCutscenes"/> once the pane's breaking and the seed show are over.
    /// </summary>
    private void CutsceneAfterBreak()
    {
        if (!CutscenesOn || _cgSeen.Contains(CutscenePlayer.Cg3)) return;
        bool breakDay = _game.Level.Goal.All.Any(c => c.Type == Conditions.BreakPane);
        if (!breakDay || _game.Campaign.Panes.Count(p => _game.IsPaneBroken(p.Id)) != 1) return;
        _cg3Pending = true;
        _resultHeld = true;
    }

    private void UpdateCutscenes()
    {
        if (!_cg3Pending || _cutscene.Playing || _overlay.SeedShowRunning || _clock.Flashing || _story.Running) return;
        _cg3Pending = false;
        PlayCutscene(CutscenePlayer.Cg3, () => _resultHeld = false);
    }

    /// <summary>The ending's step for CG4 (null when CGs are off): it waits on black until the CG is over.</summary>
    private StoryScene.Step? EndingCutsceneStep() => !CutscenesOn ? null
        : new StoryScene.Step(1e9, "", Colors.Black, NoSkip: true, Enter: () => PlayCutscene(CutscenePlayer.Cg4, _story.Advance));
}
