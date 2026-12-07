using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OneBeam.Levels.Domain;

namespace OneBeam.Levels.Presentation.Chamber;

// 追加版 (12-07)：第 7 天开局的演出。落雪：「玩家以为和之前一样的正常操作》开始操作》操作失效了》眼睁睁看着植物枯死》
// 植物活了》阳光花提出可以靠自己传递阳光》玩家开始操作」。方案和文案是总策划对话定的（文案定稿 0.9，文字在
// data/texts.json 第 7 天的 "show"；它的 enabled 是总开关，false = 最终版的转灯演出）。
//
// 整段只是画面：规则层的第 7 天照 BeginDay 摆好（灯固定在阳光花头顶），演出期间一秒都不走，演出结束时原样开始。
// 最终版里那段规则层的「转灯」（4 倍速走最多 10 秒、第一株死了就停、那一株留成残骸）在演出开着时不跑，所以不会因为
// 演出死任何一株。
//   第 1 段 Normal  ：看起来和前六天一样（实验日志、光源母体、REC、灯在第 6 天结束的位置、键盘能挪），等「开始」。
//   第 2 段 Failing ：时钟照走，约 2 秒后失效，三步递进（移光键 → 按钮 → REC 闪两下变 AUTO、「操作无响应。」），最长 7 秒。
//   第 3 段 Wither  ：约 9 秒，没有字。灯偏开变暗，植物从离光最远的开始一株株蔫，生机掉到很低，画面压暗去色，配乐淡出。
//   第 4 段 Wake    ：停 1 秒；阳光花亮起来；灯被它牵着转过来停在它头顶（「灯慢慢停住了。」）；光一圈圈传开，植物直起来，
//                     日志翻成植物日记、名字换成阳光花，PlantAwakening.Awaken；配乐淡入阶段二，镜头沉到破顶期的视角。
//   第 5 段 Speak   ：阳光花四句（画面下方带名字），每句 PlantAwakening.Speak；说完第 7 天正式开始。
// 只有第 6 天过关进第 7 天（NextDay）时整段播；重来不播；跳天、读档到第 7 天只播第 4（从灯停住起）、5 段，
// 和最终版跳天时也播转灯一样。第 3～5 段连点两下跳到结束。
public partial class ChamberGame
{
    private enum ShowPart { None, Normal, Failing, Wither, Wake, Speak }

    private ShowPart _show;
    private DayShow? _showText;
    /// <summary>The day still looks like days 1–6 (实验日志, 光源母体, REC, the lamp free, the pause button).</summary>
    private bool _masked;
    private bool _awakened;
    private int _sunCell = -1;
    // The show's own lamp (parts 1–2), and the beam's picture laid over everything (the drift, the swing).
    private bool _showLampOn;
    private int _showX, _showY;
    private BeamDirection _showDir;
    private (Vector2 Center, float Angle, float Scale)? _showAim;
    private (Vector2 Center, float Angle, float Scale) _driftFrom, _driftTo;
    // Part 2.
    private double _showTime, _showClockSeconds, _failStageAt;
    private int _failStage, _deadPresses;
    private bool _showAuto;
    private double _recFlash;
    // Parts 3–4: how far each plant droops (picture only), the vitality shown, the shade over the field.
    private readonly Dictionary<int, float> _wilt = new();
    private readonly List<int> _witherOrder = new();
    private double? _showVitality;
    private double _vitalityLow;
    private bool _showWarnBar;
    private int _ringsHeard;
    private ColorRect? _showShade;
    private ShaderMaterial? _shadeMaterial;
    private float _shadeAmount;
    private SunGlow? _glow;
    private double _lastShowClick = -10;
    private readonly HashSet<Control> _shaking = new();
    private int _awakenCalls, _speakCalls, _asleepCalls;

    private const double FailFrom = 2, FailStep = 1.5, FailLongest = 7, AfterLastFail = 2, WitherSeconds = 9, RingSeconds = .35;
    private const string StopCaption = "灯慢慢停住了。";

    private bool ShowMasked => _masked;
    private bool LampLooksFree => _game.Level.LampControl || _masked;
    private bool CanPauseLooks => _game.Level.CanPause || _masked;
    private bool ShowClockRuns => _show is ShowPart.Failing or ShowPart.Wither or ShowPart.Wake && _masked && !ShellOpen;
    private bool ShowHidesLabels => _show is ShowPart.Wither or ShowPart.Wake;

    private string ShowOpeningLine => _showText == null ? ""
        : _show == ShowPart.Normal || (_show == ShowPart.Failing && _failStage < 3) ? _showText.Opening
        : _show == ShowPart.Failing ? _showText.Unresponsive : "";

    // ---- For scripted checks (tests/day7_show.gd) ---------------------------------------------------

    public string Day7ShowPartForTest() => _show == ShowPart.None ? "" : _show.ToString().ToLowerInvariant();
    public int Day7FailStageForTest() => _failStage;
    public bool Day7MaskedForTest() => _masked;
    public int AwakenCallsForTest() => _awakenCalls;
    public int SpeakCallsForTest() => _speakCalls;
    public int AsleepCallsForTest() => _asleepCalls;
    public string RecTextForTest() => _rec.Text;
    public string JournalTitleForTest() => JournalText().Split('\n')[0];
    public string JournalTabForTest() => _journalTab.Text.Replace("\n", "").Replace("›", "");
    public string PlantNameForTest(string species) => PlantInfo.Name(_game, species);
    public string ScoreTextForTest() => _score.Text;
    public string HintTextForTest() => _hint.Text;
    public string StorySpeakerForTest() => _story.Speaker;
    public float PretendWiltForTest(int slot) => _wilt.GetValueOrDefault(slot);
    public Vector2 BeamCenterForTest() => _beamCenter;
    public Vector2 ShowLampForTest() => new(_showX, _showY);
    public float ButtonOffsetForTest(string name) => _shaking.FirstOrDefault(c => c.Name == name) is { } c ? 1 : 0;
    public void SkipDay7ShowForTest() => SkipShow();
    /// <summary>Tests: day 7 opened on its expected field with the whole show, its false lamp at (x, y) facing east.</summary>
    public void StartDay7ShowForTest(int x, int y) => LoadOpening(7, false, null, announce: false, fullShowLamp: (x, y, BeamDirection.East));

    /// <summary>Tests: the rules' state now, one line per part (plants, remains, vines, seeds, points, lamps, clock).</summary>
    public string RuleStateForTest()
    {
        var lines = new List<string> { $"day {_game.Level.Number} {_game.Status} elapsed {_game.ElapsedSeconds:0.###} points {_game.RewardPoints}" };
        for (int i = 0; i < _game.SlotCount; i++)
        {
            if (_game.Slots[i] is { } p) lines.Add($"plant {i} {p}");
            if (_game.Remains[i] is { } r) lines.Add($"remains {i} {r}");
            if (_game.Vines[i] is { } v) lines.Add($"vine {i} {v}");
        }
        lines.Add("seeds " + string.Join(",", _game.Campaign.Species.Select(s => $"{s.Id}:{_game.SeedCount(s.Id)}")));
        lines.Add($"lamp {_game.LampPosition.X:0.###},{_game.LampPosition.Y:0.###} {_game.Direction} target {_game.LampTarget}");
        lines.Add("aux " + string.Join(";", _game.Auxiliary.Select(a => $"{a.Position.X:0.##},{a.Position.Y:0.##}")));
        return string.Join("\n", lines);
    }

    // ---- Starting and ending -------------------------------------------------------------------------

    private DayShow? ShowFor(LevelDefinition level) =>
        level.TurningSpeed > 0 && _texts.Day(level.Number).Show is { Enabled: true } show && show.Lines.Length > 0 ? show : null;

    /// <summary>
    /// The day just set up is the one the lamp sticks on and the show is on: get the show ready (call before
    /// ResetInterface, it reads <see cref="_masked"/>). <paramref name="full"/> plays all five parts (a won day 6),
    /// otherwise only from the lamp stopping (a jump or a save). False = no show here (the old turning, or none).
    /// </summary>
    private bool PrepareShow(bool full, (int X, int Y, BeamDirection Direction)? lamp = null)
    {
        var text = ShowFor(_game.Level);
        if (text == null) return false;
        _showText = text;
        _sunCell = Enumerable.Range(0, _game.SlotCount).FirstOrDefault(i => _game.Slots[i]?.Species == SpeciesIds.Sun, -1);
        _wilt.Clear();
        _witherOrder.Clear();
        _showVitality = null;
        _showWarnBar = false;
        _showAuto = false;
        _recFlash = 0;
        _failStage = _deadPresses = 0;
        _showTime = _showClockSeconds = 0;
        _ringsHeard = 0;
        _awakened = false;
        _showAim = null;
        _turnPending = true;
        Asleep();
        if (full)
        {
            _show = ShowPart.Normal;
            _masked = true;
            PlantInfo.PhaseOverride = LevelPhases.Experiment;
            // The lamp stands where day 6 left it (if its beam still fits the field; else where the rules put it).
            var at = lamp ?? (Mathf.RoundToInt(_game.LampPosition.X), Mathf.RoundToInt(_game.LampPosition.Y), _game.Direction);
            if (!_game.BeamFits(at.X, at.Y, at.Direction)) at = (Mathf.RoundToInt(_game.LampPosition.X), Mathf.RoundToInt(_game.LampPosition.Y), _game.Direction);
            (_showX, _showY, _showDir) = at;
            _showLampOn = true;
            _overlay.SweepLight = true;           // the ground's pools follow the show's beam, not the rules' lamp
            _overlay.PretendLight = PretendLightAt;
            _overlay.PretendWilt = slot => _wilt.GetValueOrDefault(slot);
        }
        else
        {
            _show = ShowPart.Wake;
            _masked = false;
            _showLampOn = false;
            Callable.From(StartShortWake).CallDeferred();
        }
        return true;
    }

    /// <summary>The show is cut off (重来, a jump, the title, the next day): everything it laid over the day is lifted.</summary>
    private void CancelShow()
    {
        if (_show == ShowPart.None) return;
        _story.Cancel();
        Lift();
    }

    /// <summary>Two clicks (parts 3–5), or a test: straight to the day as the show leaves it.</summary>
    private void SkipShow()
    {
        if (_show == ShowPart.None) return;
        _story.Cancel();
        Lift();
        StartDaySeven();
    }

    private void Lift()
    {
        // However the show ends (finished, two clicks, 重来, a jump, the title, the next day), the rules' opening turn runs
        // exactly once: still owed here means it has not run yet.
        if (_turnPending) RunOpeningTurn();
        _show = ShowPart.None;
        _masked = false;
        PlantInfo.PhaseOverride = null;
        if (!_awakened) Awaken(0);
        _showLampOn = false;
        _showAim = null;
        _overlay.SweepLight = _titleMode;
        _overlay.PretendLight = null;
        _overlay.PretendWilt = null;
        _overlay.HideBars = false;
        _wilt.Clear();
        _showVitality = null;
        _showWarnBar = false;
        _showAuto = false;
        _recFlash = 0;
        _story.Held = false;
        SetShade(0);
        if (_glow != null) _glow.Amount = 0;
    }

    /// <summary>The show is over: the rules' day 7 begins as the old turning left it (先 「开始」, the stuck-lamp hint).</summary>
    private void StartDaySeven()
    {
        _readyToStart = true;
        _paused = false;
        _speedIndex = 1;
        _selectedLamp = 0;
        _sowing = _shoveling = _picking = false;
        _movingFrom = _givingFrom = -1;
        _shopRow.Visible = false;
        _clock.Calm();
        _seenHour = 0;
        _message = "";
        _messageTime = 0;
        CloseAllCards();
        _sound.Resume();
        _sound.Experiment = false;
        _sound.SetLoop(Sfx.A3, true);
        _sound.SetStage(MusicStage);
        _overlay.ShowPanes = true;
        _view.Stance = 1;
        _overlay.SetFeedLive(Ui.BreakthroughLive);
        _seenLampCell = LampCell();
        GuideDayStarted();
        Signal("turningDone");
        Refresh();
    }

    /// <summary>
    /// 追加版（测试收尾）: the rules' opening of the lamp-stick day exactly as the final version ran it — the lamp fixed over the
    /// sun flower, four times speed for at most ten seconds or until the first plant dies, then darkness cleared and the day
    /// set up again — only all at once and unseen. Owed from the day's setup (after the day-start save, as before) and run
    /// in the darkest held second of part 4, before the sun flower lights (开局转灯挪到最暗那一刻): parts 1–3 keep the day's
    /// opening as it was, and a plant the turn kills is remains when the light comes back. A jump or a save (parts 4–5
    /// only) runs it as the short show starts; anything that ends the show sooner runs it in Lift. Without it day 7 started without those 40 game seconds of growth and was harder
    /// for the bot (campaign_days now and then 287 / 300).
    /// </summary>
    private void RunOpeningTurn()
    {
        if (!_turnPending) return;
        _turnPending = false;
        _game.StartTurning();
        for (int i = 0; i < 100 && _game.TurningActive && !_game.TurningReady; i++) _game.AdvanceTurning(.1);
        _game.FinishTurning();
        _openingDeaths = _game.OpeningDeaths;
    }

    private bool _turnPending;
    private int _openingDeaths;
    public int OpeningDeathsForTest() => _openingDeaths;

    private void Asleep() { _asleepCalls++; PlantAwakening.Asleep(); }

    private void Awaken(float ringSeconds)
    {
        _awakened = true;
        _awakenCalls++;
        PlantAwakening.Awaken(_sunCell, ringSeconds);
    }

    // ---- Every frame ----------------------------------------------------------------------------------

    private void UpdateDay7Show(double delta)
    {
        if (_show == ShowPart.None) return;
        _story.Held = ShellOpen;
        if (ShellOpen) return;
        if (_recFlash > 0) { _recFlash -= delta; if (_recFlash <= 0) _showAuto = true; }
        if (ShowClockRuns) _showClockSeconds += delta * Speeds[_speedIndex];
        if (_show != ShowPart.Failing) return;
        _showTime += delta;
        if (_failStage < 1 && _showTime >= FailFrom) FailStage(1);
        if (_failStage < 2 && _showTime >= FailFrom + FailStep) FailStage(2);
        if (_failStage < 3 && _showTime >= FailFrom + FailStep * 2) FailStage(3);
        if (_showTime >= FailLongest || (_failStage >= 3 && _showTime - _failStageAt >= AfterLastFail)) StartWither();
    }

    private void RefreshShowRec()
    {
        // Two flashes (0.2 s off, 0.2 s on, twice), then 「AUTO」 where 「REC」 was.
        if (_recFlash > 0) _rec.Modulate = new Color(1, 1, 1, (int)(_recFlash / .2) % 2 == 1 ? .08f : 1);
        _rec.Text = _show != ShowPart.None && _showAuto ? "● AUTO" : "● REC";
    }

    // ---- Part 1: the lamp still moves (the show's own lamp, the rules' stays put) ---------------------

    private static readonly BeamDirection[] Eighths =
    {
        BeamDirection.East, BeamDirection.SouthEast, BeamDirection.South, BeamDirection.SouthWest,
        BeamDirection.West, BeamDirection.NorthWest, BeamDirection.North, BeamDirection.NorthEast,
    };

    private static readonly Key[] ShowLampKeys = { Key.W, Key.A, Key.S, Key.D, Key.Q, Key.E };

    /// <summary>A key in the show. True when the show took it (every key but Esc and the debug keys, until part 4).</summary>
    private bool ShowKey(Key key)
    {
        if (_show is ShowPart.None or ShowPart.Wake or ShowPart.Speak) return false;
        if (_show == ShowPart.Wither || !ShowLampKeys.Contains(key)) return true;   // nothing answers
        if (_show == ShowPart.Normal || _failStage == 0) FalseLampKey(key);
        else DeadKey(key);
        return true;
    }

    private void FalseLampKey(Key key)
    {
        if (key is Key.Q or Key.E)
        {
            int turn = key == Key.E ? 1 : -1;
            var next = _game.Rules.EllipseBeam
                ? Eighths[(Array.IndexOf(Eighths, _showDir) + turn + 8) % 8]
                : (BeamDirection)(((int)_showDir + turn + 4) % 4);
            if (_game.BeamFits(_showX, _showY, next)) { _showDir = next; _sound.Play(Sfx.B2); }
            else LampRefused(0, 0, turn);
            return;
        }
        var (x, y) = key switch { Key.W => (0, -1), Key.A => (-1, 0), Key.S => (0, 1), _ => (1, 0) };
        if (x == 0) x = Held(Key.D) - Held(Key.A);
        else y = Held(Key.S) - Held(Key.W);
        if (x == 0 && y == 0) return;
        int nx = _showX + x, ny = _showY + y;
        if (nx >= 0 && ny >= 0 && nx < _game.GridSize && ny < _game.GridSize && _game.BeamFits(nx, ny, _showDir))
        {
            (_showX, _showY) = (nx, ny);
            _sound.Play(Sfx.B1);
        }
        else LampRefused(x, y, 0);
    }

    // ---- Part 2: nothing answers any more --------------------------------------------------------------

    private void StartFailing()
    {
        _show = ShowPart.Failing;
        _showTime = 0;
        _readyToStart = false;
        _messageTime = 0;
        _clock.Play(ClockFace.Beat.Start);
        _sound.Play(Sfx.E1);   // the recording's beep, as on days 1–6
        Refresh();
    }

    private void FailStage(int stage)
    {
        if (stage <= _failStage) return;
        _failStage = stage;
        _failStageAt = _showTime;
        if (stage == 3)
        {
            _recFlash = .8;
            _sound.Play(Sfx.N2);
        }
    }

    /// <summary>A failed key or button press brings the next step on, no sooner than 0.6 s after the last.</summary>
    private void PressedDead()
    {
        if (_show != ShowPart.Failing) return;
        if (_failStage == 0) { FailStage(1); return; }
        if (_failStage < 3 && _showTime - _failStageAt >= .6) FailStage(_failStage + 1);
    }

    /// <summary>
    /// A lamp key that no longer works: the light leans a third of a step that way and springs back (UpdateBeam eases it
    /// home) with a dull click; less each time, then only the click, then nothing.
    /// </summary>
    private void DeadKey(Key key)
    {
        _deadPresses++;
        float reach = _deadPresses switch { 1 => .33f, 2 => .2f, 3 => .1f, _ => 0 };
        if (key is Key.Q or Key.E) _beamAngle += (key == Key.E ? 1 : -1) * .5f * reach;
        else
        {
            var (x, y) = key switch { Key.W => (0, -1), Key.A => (-1, 0), Key.S => (0, 1), _ => (1, 0) };
            _beamCenter += new Vector2(x, y) * reach;
        }
        if (_deadPresses <= 5) _sound.Play(Sfx.N1, db: -2.5f * (_deadPresses - 1));
        PressedDead();
    }

    /// <summary>
    /// A bottom-bar button in the show. True when the show took the press: from part 2 on it only shakes a little
    /// (no sound, no words); <paramref name="inNormal"/> false lets part 1 have it as on days 1–6 (重来, speed).
    /// </summary>
    private bool ShowTakesButton(Control button, bool inNormal = true)
    {
        if (_show == ShowPart.None) return false;
        if (_show == ShowPart.Normal && !inNormal) return false;
        Shake(button);
        PressedDead();
        return true;
    }

    private void Shake(Control control)
    {
        if (!_shaking.Add(control)) return;
        float x = control.Position.X;
        var tween = control.CreateTween();
        foreach (var (dx, s) in new[] { (3f, .035), (-3f, .045), (2f, .035), (0f, .035) })
            tween.TweenProperty(control, "position:x", x + dx, s);
        tween.TweenCallback(Callable.From(() => _shaking.Remove(control)));
    }

    /// <summary>A click on the field in the show: a plant's card still opens (parts 1–2); nothing else happens.</summary>
    private bool ShowPit(int cell)
    {
        if (_show == ShowPart.None) return false;
        int anchor = _game.AnchorOf(cell);
        if (anchor >= 0 && _show is ShowPart.Normal or ShowPart.Failing) Pin(anchor);
        else if (_show == ShowPart.Failing) PressedDead();
        Refresh();
        return true;
    }

    private bool ShowDoubleClick(InputEvent input)
    {
        if (_show is not (ShowPart.Wither or ShowPart.Wake or ShowPart.Speak)) return false;
        if (input is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) return false;
        double now = Time.GetTicksMsec() / 1000.0;
        bool second = now - _lastShowClick < .4;
        _lastShowClick = second ? -10 : now;
        if (second) SkipShow();
        return second;
    }

    // ---- Part 3: the plants wither in front of the player ---------------------------------------------

    private void StartWither()
    {
        _show = ShowPart.Wither;
        CloseAllCards();
        _shopRow.Visible = false;
        _messageTime = 0;
        _overlay.HideBars = true;
        _sound.SilenceMusic(5);           // the music fades to nothing; the plant-sized room stays
        _sound.Experiment = false;
        _sound.SetLoop(Sfx.A3, true);
        // From the plant farthest from the light to the nearest.
        var center = _view.BeamCenter;
        int n = _game.GridSize;
        float half = (n - 1) * .5f;
        _witherOrder.AddRange(Enumerable.Range(0, _game.SlotCount)
            .Where(i => _game.Slots[i] is { Column: false })
            .OrderByDescending(i => (new Vector2(i % n - half, i / n - half) - center).LengthSquared()));
        _vitalityLow = Math.Min(_game.Vitality, (_game.Level.Goal.All.FirstOrDefault(c => c.Type == Conditions.Vitality)?.Min ?? 100) * .08);
        // The lamp drifts off the field, the far way from the middle, and fades to a third of its size.
        var from = (_view.BeamCenter, _beamAngle, 1f);
        var away = center.LengthSquared() > .25f ? center.Normalized() : new Vector2(.7f, .7f);
        _driftFrom = from;
        _driftTo = (away * (half + 1.6f), _beamAngle + .5f, .35f);
        _story.Play(new[] { new StoryScene.Step(WitherSeconds, "", new Color(0, 0, 0, 0), NoSkip: true, Animate: WitherAt) }, StartWake);
    }

    private static float Smooth(float t) { t = Mathf.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }

    private void WitherAt(float t)
    {
        float drift = Smooth(t / .8f);
        _showLampOn = false;
        _showAim = (_driftFrom.Center.Lerp(_driftTo.Center, drift), Mathf.Lerp(_driftFrom.Angle, _driftTo.Angle, drift), Mathf.Lerp(_driftFrom.Scale, _driftTo.Scale, drift));
        int count = _witherOrder.Count;
        for (int i = 0; i < count; i++)
        {
            float start = .1f + .6f * i / Math.Max(1, count - 1);
            _wilt[_witherOrder[i]] = Smooth((t - start) / .22f);
        }
        double v0 = _game.Vitality;
        _showVitality = v0 - (v0 - _vitalityLow) * Smooth((t - .08f) / .82f);
        _showWarnBar = t > .3f;
        SetShade(.9f * Smooth(t / .9f));
    }

    // ---- Part 4: alive --------------------------------------------------------------------------------

    private void StartWake()
    {
        _show = ShowPart.Wake;
        EnsureGlow();
        var drifted = _showAim ?? _driftTo;
        var rest = BeamAim(_game.LampPosition.X, _game.LampPosition.Y, _game.Direction);
        var steps = new List<StoryScene.Step>
        {
            new(1, "", new Color(0, 0, 0, 0), Enter: RunOpeningTurn),   // the darkest moment, held: the rules' opening turn runs here
            new(1.6, "", new Color(0, 0, 0, 0), Enter: () => _sound.Play(Sfx.N3), Animate: t => _glow!.Amount = Smooth(t)),
            new(2.4, "", new Color(0, 0, 0, 0), Animate: t =>
            {
                // The lamp is drawn round to the glow and stops over it (the rules' lamp has been there all along).
                float k = Smooth(t);
                _showAim = (drifted.Center.Lerp(rest.Center, k), Mathf.LerpAngle(drifted.Angle, rest.Angle, k), Mathf.Lerp(drifted.Scale, 1, k));
            }),
        };
        steps.AddRange(StopAndRings(fromDark: true));
        steps.AddRange(SpeakSteps());
        _story.Play(steps, () => { Lift(); StartDaySeven(); });
    }

    /// <summary>A jump or a save into day 7: no false day, no withering — the lamp stops, the plants wake, the sun flower talks.</summary>
    private void StartShortWake()
    {
        if (_show != ShowPart.Wake || _story.Running) return;
        if (_turnPending) RunOpeningTurn();
        EnsureGlow();
        _glow!.Amount = 1;
        var steps = new List<StoryScene.Step>(StopAndRings(fromDark: false));
        steps.AddRange(SpeakSteps());
        _story.Play(steps, () => { Lift(); StartDaySeven(); });
    }

    /// <summary>「灯慢慢停住了。」 — the picture turns into day 7's, and the light goes out from the sun flower ring by ring.</summary>
    private IEnumerable<StoryScene.Step> StopAndRings(bool fromDark)
    {
        const double seconds = 3.2;
        int n = _game.GridSize;
        int Ring(int slot) => _sunCell < 0 ? 0 : Math.Max(Math.Abs(slot % n - _sunCell % n), Math.Abs(slot / n - _sunCell / n));
        int rings = Enumerable.Range(0, _game.SlotCount).Where(i => _game.Slots[i] != null).Select(Ring).DefaultIfEmpty(0).Max();
        var wilted = new Dictionary<int, float>();
        double low = 0;
        float shade = 0;
        yield return new StoryScene.Step(seconds, StopCaption, new Color(0, 0, 0, 0), Enter: () =>
        {
            _sound.Play(Sfx.H2);
            foreach (var (slot, w) in _wilt) wilted[slot] = w;
            low = _showVitality ?? _game.Vitality;
            shade = _shadeAmount;
            Unmask();
            Awaken((float)RingSeconds);
            _sound.SetStage(SoundDirector.StageOf(_game.Level));   // stage two comes in
            _sound.Play(Sfx.M5);
            _ringsHeard = 0;
        }, Animate: t =>
        {
            double at = t * seconds;
            foreach (var (slot, w) in wilted) _wilt[slot] = w * (1 - Smooth((float)((at - Ring(slot) * RingSeconds) / RingSeconds)));
            int ring = (int)(at / RingSeconds);
            // One quiet sound per ring as it starts (at most six; a ring is 0.35 s, far over the 0.1 s limit).
            while (_ringsHeard <= Math.Min(ring, rings) && _ringsHeard < 6) _sound.Play(Sfx.N4, 1 + .06f * _ringsHeard++);
            float back = Smooth((float)(at / ((rings + 1) * RingSeconds)));
            _showVitality = fromDark ? low + (_game.Vitality - low) * back : null;
            _showWarnBar = fromDark && back < .6f;
            SetShade(shade * (1 - Smooth(t / .85f)));
            if (_glow != null) _glow.Amount = 1 - Smooth((t - .35f) / .65f);
            // Out of the experiment's view into the breakthrough's, as 「现在，轮到你了」 used to lead into.
            float stance = Smooth(t);
            _view.Stance = Mathf.Max(_view.Stance, stance);
            _overlay.SetFeedLive(_view.Stance * Ui.BreakthroughLive);
        });
    }

    private IEnumerable<StoryScene.Step> SpeakSteps()
    {
        var text = _showText!;
        bool first = true;
        foreach (string line in text.Lines)
        {
            bool opening = first;
            first = false;
            yield return new StoryScene.Step(text.LineSeconds, line, new Color(0, 0, 0, 0), Speaker: _game.Campaign.Get(SpeciesIds.Sun).NameIn(_game.Level.Phase), Enter: () =>
            {
                if (opening) { _show = ShowPart.Speak; _overlay.HideBars = false; _overlay.PretendWilt = null; _wilt.Clear(); _showVitality = null; _showWarnBar = false; }
                _speakCalls++;
                PlantAwakening.Speak(_sunCell, (float)text.LineSeconds);
            });
        }
    }

    /// <summary>From here the picture is day 7's: 植物日记, 阳光花, the panes, the rules' lamp and light.</summary>
    private void Unmask()
    {
        _masked = false;
        PlantInfo.PhaseOverride = null;
        _showLampOn = false;
        _showAim = null;
        _overlay.SweepLight = false;
        _overlay.PretendLight = null;
        _overlay.ShowPanes = true;
        _sound.Experiment = false;
        _sound.SetLoop(Sfx.A3, true);
    }

    // ---- The pictures the show adds --------------------------------------------------------------------

    /// <summary>The show's light on a plant (parts 1–4, while the pools follow its beam): bright inside the footprint.</summary>
    private float PretendLightAt(int slot)
    {
        int n = _game.GridSize;
        float half = (n - 1) * .5f;
        var axis = _view.BeamAxis;
        var across = new Vector2(-axis.Y, axis.X);
        var size = new Vector2(Mathf.Max(_view.BeamHalf.X, .1f), Mathf.Max(_view.BeamHalf.Y, .1f));
        var p = new Vector2(slot % n - half, slot / n - half) - _view.BeamCenter;
        float d = new Vector2(p.Dot(axis) / size.X, p.Dot(across) / size.Y).Length();
        float light = FieldOverlay.LightFactor(LightTier.Strong) * (1 - Mathf.SmoothStep(.75f, 1.25f, d));
        return Mathf.Pow(Mathf.Max(light, FieldOverlay.LightFactor(LightTier.None)), 1.7f);
    }

    private const string ShadeShader = @"shader_type canvas_item;
uniform sampler2D screen_tex : hint_screen_texture, filter_linear;
uniform float amount = 0.0;
void fragment() {
    vec3 c = texture(screen_tex, SCREEN_UV).rgb;
    float g = dot(c, vec3(0.299, 0.587, 0.114));
    c = mix(c, vec3(g), 0.65 * amount);
    c *= 1.0 - 0.5 * amount;
    c *= mix(vec3(1.0), vec3(0.92, 0.96, 1.06), amount);
    COLOR = vec4(c, 1.0);
}";

    /// <summary>The field (not the bars at the top and bottom) darkened and drained of colour, 0..1.</summary>
    private void SetShade(float amount)
    {
        _shadeAmount = amount;
        if (amount <= .001f) { if (_showShade != null) _showShade.Visible = false; return; }
        if (_showShade == null)
        {
            _shadeMaterial = new ShaderMaterial { Shader = new Shader { Code = ShadeShader } };
            _showShade = new ColorRect { Name = "Day7Shade", MouseFilter = Control.MouseFilterEnum.Ignore, Material = _shadeMaterial };
            _showShade.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            _overlay.GetParent().AddChild(_showShade);
            if (_glow != null) _overlay.GetParent().MoveChild(_glow, -1);
        }
        _showShade.Visible = true;
        _shadeMaterial!.SetShaderParameter("amount", amount);
    }

    private void EnsureGlow()
    {
        if (_glow != null) return;
        _glow = new SunGlow { Name = "SunGlow", Where = () => _sunCell >= 0 ? _overlay.PlantAnchor(_sunCell) : null };
        _glow.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _overlay.GetParent().AddChild(_glow);
    }

    // ---- The false log -----------------------------------------------------------------------------------

    /// <summary>「实验日志 · 第 7 天　复测」 with a head as on days 1–6 (目标、时限、光照、雾气释放时间) and its 批注.</summary>
    private string ShowJournalText(DayShow show)
    {
        var level = _game.Level;
        var lines = new List<string> { $"{_texts.JournalName} · 第 {level.Number} 天{(show.Title.Length > 0 ? "　" + show.Title : "")}", "" };
        var vitality = level.Goal.All.Where(c => c.Type == Conditions.Vitality).Select(c => Conditions.Describe(c, _game)).ToList();
        if (vitality.Count > 0) lines.Add("目标　" + string.Join("，", vitality));
        lines.Add(level.Unlimited ? "时限　不限时" : $"时限　{(level.ClockHours ?? Ui.HoursPerDay):0} 小时");
        lines.Add($"光照　主光 {level.LightRange} 格，副光 {_game.Auxiliary.Count} 束");
        if (level.Fog.Count > 0)
            lines.Add("雾气释放时间　" + string.Join(" / ", level.Fog.Select(f => f.Every is { } e ? $"{f.AtHour:00}:00 起每 {e:0} 秒一次" : $"{f.AtHour:00}:00")));
        if (show.Note.Length > 0)
        {
            lines.Add("");
            lines.AddRange(show.Note);
        }
        return string.Join("\n", lines);
    }
}

/// <summary>追加版: the sun flower lighting up — its heart first, then soft rings of light round it (Amount 0..1).</summary>
public partial class SunGlow : Control
{
    public Func<Vector2?> Where { get; set; } = () => null;
    private float _amount;
    public float Amount { get => _amount; set { _amount = value; Visible = value > .001f; QueueRedraw(); } }

    public SunGlow()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
    }

    public override void _Process(double delta) { if (Visible) QueueRedraw(); }

    public override void _Draw()
    {
        if (Where() is not { } at) return;
        float a = _amount;
        float pulse = 1 + .05f * Mathf.Sin((float)Time.GetTicksMsec() / 260f);
        var warm = new Color(1f, .9f, .62f);
        // The rings: three soft circles going out as the light grows.
        for (int k = 3; k >= 1; k--)
        {
            float r = (18 + 26 * k * Mathf.Clamp(a * 1.4f - .25f * (k - 1), 0, 1)) * pulse;
            DrawCircle(at, r, warm with { A = .10f * a });
        }
        // The heart.
        float heart = Mathf.Clamp(a * 2, 0, 1);
        DrawCircle(at, 11 * heart * pulse, new Color(1f, .97f, .85f, .75f * heart));
        DrawCircle(at, 5 * heart, new Color(1, 1, 1, .9f * heart));
    }
}
