using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OneBeam.Levels.Domain;

namespace OneBeam.Levels.Presentation.Chamber;

// 引导、首次提示、每天的开局和结算文字、图鉴 (12-07；文字在 data/tutorial.json、data/texts.json，
// 来源是 落雪/文案定稿_一束光线.md)。画面在 GuideViews.cs、JournalPanel.cs；这里是它们和游戏之间的那一层。
public partial class ChamberGame
{
    private TutorialData _tutorial = new();
    private TextData _texts = new();
    private GuideProgress _progress = new(false);
    private TutorialLayer _tutorialLayer = null!;
    private HintLine _firstHint = null!;
    private CodexCard _codexCard = null!;
    private JournalPanel _journalPanel = null!;
    private Label _opening = null!, _resultLine = null!;

    // Scripted runs (godot -s tests/…) start without the tutorial, the hints and the codex cards, and keep
    // nothing on disk; a test that wants them calls EnableGuideForTest.
    private bool _guided;
    // 迭代 9: whether save.json / settings.json are read and written. Fixed at start (a normal run), so a test that
    // calls EnableGuideForTest no longer writes a save into the player's user:// folder.
    private bool _keepFiles;
    private int _step = -1;                 // the tutorial step, -1 when no tutorial runs
    private bool _stepShown, _asking, _released, _clicked, _lampMoved, _lampTurned;
    private int _number;
    private double _stepTime, _stepWait, _idle;
    private int _tracked = -1, _planted, _harvests, _sownOwn;
    private double _shownFor;                // 12-10: seconds the current step has been on screen (a held key cannot skip a reading step)
    private bool _tutorialRan, _goalLine, _resultSignalled, _lampOfferSeen;
    private readonly HashSet<string> _speciesSeen = new();
    // 12-10 受控引导（《关卡引导》三）：
    private int _wrapNext = -1;              // 收尾环节（步骤 27 起）里下一个等着出场的步骤，-1 = 没有
    private bool _guidedDay;                 // 屏上是引导版第 1 天（Days[0] 的变体，LoadOpening 的 levelOverride）
    private int _bought;
    private bool _fogSeen, _nextPressed;
    private Label _guideClock = null!;
    private readonly List<ActiveRamp> _ramps = new();

    private sealed class ActiveRamp
    {
        public int Slot;
        public string Kind = "";
        public double Seconds, Elapsed, Start, To, Rate;
        public int Stage;
        public bool Done;
    }

    // 受控：只要有步骤在，键盘、鼠标、镜头都只放行这一步要的那一个；没有字的步骤、步骤之间的等待也一样（引导层留着，只是不画）。
    private bool StepSilent => _step >= 0 && _tutorial.Steps[_step].Text.Length == 0;
    private bool TutorialBlocking => _step >= 0;
    private bool TutorialHolding => _step >= 0 && _stepShown && (_asking || (_tutorial.Steps[_step].Pause && !_released));
    /// <summary>The day clock is replaced by 「引导中」 from the question to the hand-back.</summary>
    private bool GuideClockHidden => _guidedDay && _step >= 0 && _tutorial.Steps[_step].Wrap.Length == 0;

    // ---- For scripted checks ---------------------------------------------------------------------

    /// <summary>Tests only: turn the tutorial, hints and codex cards on (nothing is saved) and start day 1 again.</summary>
    public void EnableGuideForTest()
    {
        _guided = true;
        _progress = new GuideProgress(false);
        _tutorialRan = false;
        _wrapNext = -1;
        JumpToDay(1, fresh: true);
        _messageTime = 0;
    }

    public string TutorialStepForTest() => _step >= 0 ? _tutorial.Steps[_step].Id : "";
    public bool TutorialShownForTest() => _step >= 0 && _stepShown && !StepSilent;
    public bool TutorialBlockingForTest() => TutorialBlocking;
    public double RemainingForTest() => _game.RemainingSeconds;
    public string FormAtForTest(int slot) => _game.FormOf(slot)?.ToString() ?? "";
    public bool FogActiveForTest() => _game.ScriptFogActive;
    public bool GuidedDayForTest() => _guidedDay;
    public int WrapNextForTest() => _wrapNext;
    public string GuideClockTextForTest() => _guideClock.Visible ? _guideClock.Text : "";
    public bool TutorialHoldingForTest() => TutorialHolding;
    public bool TutorialAskingForTest() => _asking;
    public string TutorialTextForTest() => _tutorialLayer.Visible ? _tutorialLayer.TextForTest : "";
    public void TutorialClickForTest() => TutorialContinueForTest();
    public bool TutorialReadingForTest() => _step >= 0 && _stepShown && KindOf(_tutorial.Steps[_step]) == TutorialLayer.GuideKind.Read;
    public string TutorialKindForTest() => _step >= 0 ? KindOf(_tutorial.Steps[_step]).ToString() : "";
    public string TutorialFootForTest() => _tutorialLayer.ClickTextForTest;
    public string TutorialActionForTest() => _tutorialLayer.ActionForTest;
    public bool TutorialBreathingForTest() => _tutorialLayer.BreathingForTest;
    public void TutorialChooseForTest(int index) => TutorialChosen(index);
    public void TutorialIdleForTest(double seconds) => _idle = seconds;
    public int TrackedSlotForTest() => _tracked;
    public string FirstHintForTest() => _firstHint.Current;
    public int FirstHintsShownForTest() => _firstHint.Shown;
    public bool CodexUnlockedForTest(string id) => CodexUnlocked(id);
    public string CodexCardForTest() => _codexCard.CurrentId;
    public string OpeningLineForTest() => _opening.Visible ? _opening.Text : "";
    public string ResultLineForTest() => _resultLine.Text;
    public void OpenCodexForTest(string id) => _journalPanel.OpenEntry(id);
    public bool PressKeyForTest(string key)
    {
        var k = Enum.Parse<Key>(key);
        _UnhandledKeyInput(new InputEventKey { Pressed = true, PhysicalKeycode = k, Keycode = k });
        return true;
    }

    // ---- Setup ------------------------------------------------------------------------------------

    private void LoadGuide()
    {
        _tutorial = GuideFiles.Tutorial();
        _texts = GuideFiles.Texts();
        _guided = !OS.GetCmdlineArgs().Any(a => a is "-s" or "--script");
        _keepFiles = _guided;
        _progress = new GuideProgress(_guided);
    }

    private JournalPanel BuildJournal()
    {
        _journalPanel = new JournalPanel
        {
            Unlocked = CodexUnlocked,
            IconOf = species => species == null ? null : PlantCatalog.Get(PlantInfo.ArtOf(_game, species)).Icon,
        };
        JournalPanel.DayReached = day => !_guided || day <= 1 || Enumerable.Range(day, 20).Any(d => _progress.Has("day:" + d));
        // 文案 0.6（星彤）：第 1～6 天叫「光源母体」，第 7 天起叫「阳光花」（species.json 的 name / laterName）。
        JournalPanel.Words = s => s.Contains("{sun}") && _game?.Level != null ? s.Replace("{sun}", PlantInfo.Name(_game, SpeciesIds.Sun)) : s;
        _journalPanel.Setup(_texts);
        _journalPanel.PageChanged += () => _sound.Play(Sfx.F2);
        return _journalPanel;
    }

    /// <summary>The opening line under the day, then (on top of everything but the story) the tutorial, the hint line, the codex card.</summary>
    private void BuildGuide(Control root, Vector2 size)
    {
        _opening = Add(root, ChamberStyle.Text("Opening", "", 15, ChamberStyle.Cream with { A = .82f }), 40, 104, 620, 22);
        root.MoveChild(_opening, _level.GetIndex() + 1);
        _guideClock = Add(root, ChamberStyle.Text("GuideClock", "引导中", 30, ChamberStyle.Cream), 212, 42, 172, 52);
        _guideClock.Visible = false;
        _tutorialLayer = new TutorialLayer();
        root.AddChild(_tutorialLayer);
        _tutorialLayer.Clicked += TutorialClicked;
        _tutorialLayer.Chosen += TutorialChosen;
        _tutorialLayer.Skipped += () => { _sound.Play(Sfx.F3); SkipTutorial(); };
        _firstHint = new HintLine();
        root.AddChild(_firstHint);
        _codexCard = new CodexCard(_texts.PopupTitle, _texts.CodexName) { Seconds = _texts.PopupSeconds };
        root.AddChild(_codexCard);
        _codexCard.OpenRequested += id => { _journalPanel.OpenEntry(id); _sound.Play(Sfx.F1); };
        BuildUnlocks(root);   // 12-08 过关解锁卡, over the cards and hints
    }

    // ---- Signals: what unlocks a codex entry or shows a first-time hint ---------------------------

    private bool CodexUnlocked(string id) => !_guided || _progress.Has("codex:" + id);

    private void Signal(string type, string? kind = null, string? species = null, int value = 0, bool won = false, bool seedsLeft = false, int slot = -1)
    {
        if (!_guided || _titleMode) return;
        if (_guidedDay && kind is nameof(LevelEventKind.FogWarning) or nameof(LevelEventKind.FogStarted) or nameof(LevelEventKind.FogCleared)) return;   // 12-10: the scripted fog is the tutorial's own; day 3 still meets its first fog fresh
        var signal = new GuideSignal(type, _game.Level.Number, kind, species, value, won, seedsLeft, slot);
        foreach (var entry in _texts.Codex)
            if (signal.Fits(entry.When) && _progress.Mark("codex:" + entry.Id) && _texts.CodexPopup && _settings.CodexPopup && entry.Popup
                && !UnlockIntroduced(entry.Id))   // 12-08: an unlock card already introduced it
                _codexCard.Offer(entry, entry.Species == null ? null : PlantCatalog.Get(PlantInfo.ArtOf(_game, entry.Species)).Icon);
        foreach (var hint in _tutorial.Hints)
        {
            if (!_settings.Hints) break;   // 迭代 8: 设置里关掉首次提示（不记成看过，打开后照常出）
            if (!signal.Fits(hint.When) || (!_progress.Mark("hint:" + hint.Id) && !hint.Repeat)) continue;
            string text = hint.Text
                .Replace("{sun}", PlantInfo.Name(_game, SpeciesIds.Sun))   // 12-08: 光源母体 on days 1–6, 阳光花 from day 7
                .Replace("{格子}", slot >= 0 ? Plot(slot) : "")
                .Replace("{植物}", species == null ? "" : PlantInfo.Name(_game, species) + (kind == nameof(LevelEventKind.Unblocked) && value == 1 ? "残骸" : ""));
            _firstHint.Say(text, hint.Seconds > 0 ? hint.Seconds : _tutorial.HintSeconds);
        }
    }

    private void GuideEvent(LevelEvent e)
    {
        Signal("event", e.Kind.ToString(), e.Species, e.Value, slot: e.Slot);
        if (_step < 0) return;
        if (e.Kind == LevelEventKind.Planted) { _planted++; if (_harvests > 0) _sownOwn++; }
        if (e.Kind == LevelEventKind.Harvested) _harvests++;
        if (e.Kind == LevelEventKind.SeedBought)
        {
            _bought++;
            // 12-10: 引导里的这次购买是演示，花掉的奖励点还给玩家。
            if (_tutorial.Steps[_step].Advance == "bought") _game.ScriptAddPoints(e.Value);
        }
    }

    /// <summary>What no event reports: a seed of a new kind in hand, an affordable lamp, a bamboo left in the dark.</summary>
    private void PollGuide()
    {
        if (!_guided || _game.Status != LevelRunStatus.Playing || _game.TurningActive || _show != ShowPart.None) return;
        foreach (var def in _game.Campaign.Species)
            if (!_speciesSeen.Contains(def.Id) && (_game.SeedCount(def.Id) > 0 || _game.Slots.Concat(_game.Vines).Any(p => p?.Species == def.Id)))
            {
                _speciesSeen.Add(def.Id);
                Signal("seed", species: def.Id);
            }
        if (!_lampOfferSeen && _game.NextLampOffer is { } offer && _game.Level.Number >= offer.Day && _game.RewardPoints >= offer.Price)
        {
            _lampOfferSeen = true;
            Signal("lampOffer");
        }
        if (!Experiment && !_readyToStart && !_progress.Has("hint:bambooDark"))
            for (int i = 0; i < _game.SlotCount; i++)
                if (_game.Slots[i] is { Species: SpeciesIds.Bamboo, Column: false } b && b.Day == _game.Level.Number && _game.LightAt(i) == LightTier.None)
                {
                    Signal("bambooDark", species: b.Species, slot: i);
                    break;
                }
    }

    // ---- The day's lines ---------------------------------------------------------------------------

    /// <summary>A new day, a restart, or the lamp has just stuck: the day's signals, and on day 1 the tutorial.</summary>
    private void GuideDayStarted()
    {
        _resultSignalled = false;
        // 12-10 收尾环节步骤 29「进入第 2 天」本身换了天：接着等第 2 天布置阶段的那一步，不当成引导被打断。
        if (_step >= 0 && _tutorial.Steps[_step].Wrap.Length > 0)
            _wrapNext = _step + 1 < _tutorial.Steps.Length ? _step + 1 : -1;
        _step = -1;
        _tutorialLayer.Dismiss();
        if (_game.TurningActive || _titleMode || _show != ShowPart.None) return;   // 追加版: the day-7 show starts the day when it ends
        int day = _game.Level.Number;
        if (_guided) _progress.Mark("day:" + day);
        Signal("always");
        Signal("dayStart");
        if (day != _tutorial.Day) { _tutorialRan = _goalLine = false; return; }
        // 第 1 天引导过后没过关、重来：不再出引导，只留一行目标。
        _goalLine = _tutorialRan;
        if (_guided && _tutorial.Enabled && _settings.Tutorial && _tutorial.Steps.Length > 0 && !_tutorialRan && (_tutorial.ForceAsk || !_progress.Has("tutorial")))
            StartTutorial();
    }

    private void RefreshGuide(bool over)
    {
        PollGuide();
        var day = _texts.Day(_game.Level.Number);
        bool quiet = over || _story.Running || _game.TurningActive || CutscenePlaying;   // 12-08: nothing opens under CG1
        if (_show != ShowPart.None)
        {
            // 追加版: the day-7 show's own opening line (「第 7 天。和昨天一样……」, then 「操作无响应。」), none once the plants wither.
            _opening.Text = ShowOpeningLine;
            _opening.Visible = _opening.Text.Length > 0 && !_story.Running;
            _opening.Modulate = Colors.White;
        }
        else if (_goalLine)
        {
            var target = _game.Level.Goal.All.FirstOrDefault(c => c.Type == Conditions.Vitality);
            _opening.Text = _tutorial.GoalLine.Replace("{target}", $"{target?.Min ?? 0:0}");
            _opening.Visible = !quiet && _opening.Text.Length > 0;
            _opening.Modulate = Colors.White;
        }
        else
        {
            // The opening line stays while the day is being set up and a few seconds into it.
            double since = _readyToStart ? 0 : _game.ElapsedSeconds;
            _opening.Text = day.Opening;
            _opening.Visible = !quiet && day.Opening.Length > 0 && since < 8;
            _opening.Modulate = new Color(1, 1, 1, (float)Math.Clamp((8 - since) / 2, 0, 1));
        }
        string name = _texts.JournalNameOn(_masked ? _texts.LaterFromDay - 1 : _game.Level.Number);
        _journalTab.Text = string.Join("\n", name.Select(c => c.ToString())) + "\n›";
        _journalPanel.SetJournalName(name);
        _journalPanel.Rebuild();
        _firstHint.Held = _codexCard.Held = _step >= 0 || _story.Running || _show != ShowPart.None || CutscenePlaying;
        if (over && _result.Visible && !_resultSignalled)
        {
            _resultSignalled = true;
            bool won = _game.Status == LevelRunStatus.Won;
            Signal("result", won: won, seedsLeft: _game.Campaign.SeedsPerPoint.Keys.Any(id => _game.SeedCount(id) > 0));
        }
    }

    // 12-08: lost after the pane broke (the sun flower or the column's bamboo died): 「窜天竹没顶到。」 would be wrong; the card's ✗ lines say why.
    private string ResultLine(bool won) => won ? _texts.Day(_game.Level.Number).Pass
        : _game.BreakSeconds >= 0 ? "" : _texts.Day(_game.Level.Number).Fail;

    // ---- 第 1 天新手引导 ---------------------------------------------------------------------------
    // 12-10 受控引导（飞书《关卡引导》第三章）：步骤在 data/tutorial.json；第 1 天走一份单独的当天数据（LoadOpening 的 levelOverride），
    // 步骤里的「脚本」只给植物加生长、黑暗值、转形进度和放一次雾（规则层 LevelSimulation.Script.cs）；步骤 27 起的收尾环节
    // 在第 1 天结算卡和第 2 天布置阶段出场（GuideStep.Wrap）。

    private void StartTutorial()
    {
        _step = 0;
        _stepShown = _asking = false;
        _stepWait = 0;
        _tracked = -1;
        _planted = _harvests = _sownOwn = _bought = 0;
        _tutorialRan = true;
        _number = 0;
        _wrapNext = -1;
        _ramps.Clear();
    }

    /// <summary>Tutorial over (finished, skipped, or the day ended under it): never asked again by itself.</summary>
    private void EndTutorial()
    {
        bool running = _step >= 0 || _wrapNext >= 0;
        _step = -1;
        _wrapNext = -1;
        _asking = false;
        _ramps.Clear();
        _tutorialLayer.Dismiss();
        ReleaseControl();
        if (!running) return;
        _progress.Mark("tutorial");
        // 12-09 策划案：走完（或跳过）引导就在设置里把「新手引导」关掉，玩家在设置里再打开就能重新进入，不是让它再也找不到。
        if (_settings.Tutorial)
        {
            _settings.Tutorial = false;
            if (_keepFiles) SaveFiles.Write(SaveFiles.SettingsPath, _settings);
        }
    }

    /// <summary>「跳过引导」、重来、90 秒后选退出：第 1 天回到普通版的初始布置（空田、2 颗种子、无雾），脚本留下的一切不保留。</summary>
    private void SkipTutorial()
    {
        bool guided = _guidedDay;
        EndTutorial();
        if (guided && _game.Level.Number == _tutorial.Day) { JumpToDay(_tutorial.Day, fresh: true); _messageTime = 0; }
    }

    /// <summary>The hand-back, or the end: the lamp keys, camera, difficulty and the clock are the player's again.</summary>
    private void ReleaseControl()
    {
        _overlay.CameraLocked = false;
        _game.ScriptProtect = false;
        if (_guidedDay) _game.DarkScale = DarkScale;
        if (_guideClock.Visible) { _guideClock.Visible = false; _clock.Visible = true; _seenHour = ClockMinutes() / 60; }
        _speedIndex = 1;
    }

    /// <summary>设置里「重新打开引导」的替身（调试键 tutorial.json restartKey）：回到第 1 天，重新问一遍。</summary>
    private void ReopenTutorial()
    {
        _progress.Forget("tutorial");
        _tutorialRan = false;
        _wrapNext = -1;
        JumpToDay(_tutorial.Day, fresh: true);
        _messageTime = 0;
    }

    /// <summary>
    /// 12-10 引导文字框三类步骤：阅读步（click）按任意键继续；观察步（等植物长、转形、雾过去）只看；其余是操作步。
    /// </summary>
    private static TutorialLayer.GuideKind KindOf(GuideStep step) => step.Advance switch
    {
        "click" => TutorialLayer.GuideKind.Read,
        "stage" or "form" or "fogEnd" or "auto" => TutorialLayer.GuideKind.Watch,
        _ => TutorialLayer.GuideKind.Act,
    };

    /// <summary>A left click on the box or anywhere on the screen continues a reading step, like a key (after the same 0.4 s guard).</summary>
    private void TutorialClicked()
    {
        _idle = 0;
        if (_step >= 0 && _stepShown && !_asking && KindOf(_tutorial.Steps[_step]) == TutorialLayer.GuideKind.Read && _shownFor >= .4)
        {
            _clicked = true;
            _sound.Play(Sfx.F2);
        }
    }

    /// <summary>Any key (not Esc, not a bare modifier) on a reading step: the step goes on. True = the key was taken (it never reaches the game).</summary>
    private bool GuideContinueKey(Key key)
    {
        if (_step < 0 || !_stepShown || _asking || KindOf(_tutorial.Steps[_step]) != TutorialLayer.GuideKind.Read) return false;
        if (key is Key.Escape or Key.Shift or Key.Ctrl or Key.Alt or Key.Meta or Key.Capslock) return false;
        if (_shownFor >= .4) { _idle = 0; _clicked = true; _sound.Play(Sfx.F2); }
        return true;
    }

    /// <summary>The same as pressing a key on a reading step (tests).</summary>
    public void TutorialContinueForTest() { if (_step >= 0 && _stepShown) _clicked = true; }

    private void TutorialChosen(int index)
    {
        if (_step < 0 || !_stepShown || StepSilent) return;
        _idle = 0;
        _sound.Play(Sfx.F2);
        if (_asking)
        {
            _asking = false;
            if (index == 1) SkipTutorial();
            return;
        }
        var step = _tutorial.Steps[_step];
        if (index < step.Choices.Length && step.Choices[index].Go == "quit") { SkipTutorial(); return; }
        // 「带我走一遍流程」：第 1 天换成引导版（长一些、没有目标以外的限制），从问询的下一步开始。
        int next = _step + 1;
        var guided = Days[_tutorial.Day - 1] with { DurationSeconds = _tutorial.GuidedSeconds, ClockHours = 24 };
        LoadOpening(_tutorial.Day, fresh: true, null, announce: false, levelOverride: guided);
        _tutorialRan = true;
        _goalLine = false;
        _messageTime = 0;
        _game.ScriptProtect = true;
        _game.DarkScale = Ui.DarkScaleNormal;   // 引导期间难度最低
        _planted = _harvests = _sownOwn = _bought = 0;
        _step = next - 1;
        NextStep(null);
    }

    private bool GuideAllowsKey(Key key) =>
        !TutorialBlocking || (!_asking && _stepShown && _tutorial.Steps[_step].Keys.Contains(key.ToString()));

    /// <summary>The cell a step names ("B1" = column B, row 1) on today's field, -1 when it does not fit.</summary>
    private int SlotOf(string name)
    {
        if (name.Length < 2 || !int.TryParse(name[1..], out int row)) return -1;
        int x = char.ToUpperInvariant(name[0]) - 'A', y = row - 1, n = _game.GridSize;
        return x >= 0 && x < n && y >= 0 && y < n ? y * n + x : -1;
    }

    /// <summary>A click on this cell reaches the game only when the step names it (or its plant).</summary>
    private bool GuideAllowsCell(int cell)
    {
        if (!TutorialBlocking) return true;
        if (!_stepShown || _asking) return false;
        int anchor = _game.AnchorOf(cell);
        return _tutorial.Steps[_step].Cells.Any(name => SlotOf(name) is var s && s >= 0 && (s == cell || s == anchor));
    }

    /// <summary>A lamp key was taken while a step showed: time runs again so the light can travel.</summary>
    private void GuideLampMoved()
    {
        _idle = 0;
        if (!TutorialBlocking) return;
        _lampMoved = _released = true;
    }

    /// <summary>The main light turned (Q / E) while a step showed.</summary>
    private void GuideLampTurned()
    {
        _idle = 0;
        if (!TutorialBlocking) return;
        _lampTurned = _released = true;
    }

    private void NextStep(string? id)
    {
        int next = id == null ? _step + 1 : Array.FindIndex(_tutorial.Steps, s => s.Id == id);
        _ramps.Clear();
        if (next < 0 || next >= _tutorial.Steps.Length) { EndTutorial(); return; }
        // 收尾环节：下一步要等一个时刻（第 2 天布置阶段）就先回到「没有步骤」，到点再出场。
        if (_step >= 0 && _tutorial.Steps[next].Wrap.Length > 0 && _tutorial.Steps[next].Wrap != _tutorial.Steps[_step].Wrap)
        {
            _wrapNext = next;
            _step = -1;
            _tutorialLayer.Dismiss();
            return;
        }
        _step = next;
        _stepShown = false;
        _stepWait = 0;
    }

    /// <summary>收尾环节的下一步，到了它等的时刻就出场：「result」= 第 1 天过关的结算卡出来，「day2」= 第 2 天布置阶段。</summary>
    private void TryStartWrap()
    {
        if (_wrapNext < 0 || _step >= 0 || _titleMode || !_guided || _unlockCard.Showing || CutscenePlaying || _story.Running || ShellOpen) return;
        var step = _tutorial.Steps[_wrapNext];
        bool ready = step.Wrap switch
        {
            "result" => _game.Level.Number == _tutorial.Day && _result.Visible && _game.Status == LevelRunStatus.Won,
            "day2" => _game.Level.Number == _tutorial.Day + 1 && _readyToStart && _game.Status == LevelRunStatus.Playing,
            _ => true,
        };
        if (!ready) return;
        _step = _wrapNext;
        _wrapNext = -1;
        _stepShown = false;
        _stepWait = 0;
    }

    private int FirstAtStage(int stage)
    {
        for (int i = 0; i < _game.SlotCount; i++)
            if (_game.Slots[i] is { } p && (int)p.Stage >= stage) return i;
        return -1;
    }

    private bool PlantsAtLeast(int stage)
    {
        bool any = false;
        for (int i = 0; i < _game.SlotCount; i++)
            if (_game.Slots[i] is { } p) { any = true; if ((int)p.Stage < stage) return false; }
        return any;
    }

    private void BeginStep(GuideStep step)
    {
        _stepTime = _idle = _shownFor = 0;
        _released = _clicked = _lampMoved = _lampTurned = _asking = false;
        _nextPressed = false;
        _fogSeen = false;
        _bought = 0;
        if (step.ResetSpeed) _speedIndex = 1;
        if (step.Advance is not ("planted" or "sownOwn")) _sowing = false;
        _shoveling = _picking = false;
        if (!step.KeepShop) _shopRow.Visible = false;
        if (step.Track.Length > 0) _tracked = SlotOf(step.Track);
        if (step.OpenCard && _tracked >= 0) Pin(_tracked);
        // 迭代 7: a card left open earlier must not cover the plant this step points at.
        if (step.Highlight.Contains("plant") && PlantBox() is { } aim)
            _pinned.RemoveAll(s => s != _tracked && _cards.TryGetValue(s, out var c) && c.GetGlobalRect().Intersects(aim));
        if (step.Advance == "card") _pinned.Remove(_tracked);   // the step is to open it
        // 脚本：生长、黑暗值、转形进度的平滑推进，和这一天唯一的一场雾。
        _ramps.Clear();
        foreach (var r in step.Ramps)
        {
            int slot = SlotOf(r.Cell);
            if (slot < 0 || _game.Slots[slot] is not { } plant) continue;
            var ramp = new ActiveRamp { Slot = slot, Kind = r.Kind, Seconds = Math.Max(.05, r.Seconds), To = r.To, Stage = r.Stage };
            if (r.Kind == "stage") ramp.Rate = _game.ScriptGrowthNeeded(slot, (GrowthStage)r.Stage) / ramp.Seconds;
            else if (r.Kind == "dark") ramp.Start = plant.Darkness;
            else if (r.Kind == "turn") ramp.Start = _game.TurnProgress(slot);
            _ramps.Add(ramp);
        }
        if (step.Fog)
        {
            _game.ScriptFog("left", 5, 6);
            _game.Advance(.01);   // the warning's arrow and countdown are drawn from the first moment it is in the rules
        }
        if (step.Text.Length > 0) _sound.Play(Sfx.F1);
    }

    /// <summary>Called with the game seconds that just passed (speed included): moves the step's ramps.</summary>
    private void GuideRamps(double dt)
    {
        if (_ramps.Count == 0) return;
        foreach (var r in _ramps)
        {
            if (r.Done || _game.Slots[r.Slot] is not { } plant) { r.Done = true; continue; }
            r.Elapsed += dt;
            double t = Math.Min(1, r.Elapsed / r.Seconds);
            switch (r.Kind)
            {
                case "stage":
                    if ((int)plant.Stage >= r.Stage) { r.Done = true; break; }
                    _game.ScriptGrow(r.Slot, r.Rate * dt);
                    if (t >= 1) { _game.ScriptGrow(r.Slot, _game.ScriptGrowthNeeded(r.Slot, (GrowthStage)r.Stage) + .01); r.Done = true; }
                    break;
                case "dark":
                    _game.ScriptDarkness(r.Slot, r.Start + (r.To - r.Start) * t);
                    r.Done = t >= 1;
                    break;
                case "turn":
                    _game.ScriptTurn(r.Slot, r.Start + (1 - r.Start) * t);
                    r.Done = t >= 1;
                    break;
            }
        }
    }

    /// <summary>The hand-back (the last main step): the day has {@link FreeSeconds} left, everything is the player's again.</summary>
    private void HandBack(GuideStep step)
    {
        _game.ScriptEndIn(120, step.EndIn);
        ReleaseControl();
        _stepShown = false;
        int firstWrap = Array.FindIndex(_tutorial.Steps, s => s.Wrap.Length > 0);
        _wrapNext = firstWrap;
        _step = -1;
        _ramps.Clear();
        _tutorialLayer.Dismiss();
    }

    private void UpdateTutorial(double delta)
    {
        _overlay.CameraLocked = _step >= 0;
        if (_step < 0) { TryStartWrap(); return; }
        var step = _tutorial.Steps[_step];
        bool wrap = step.Wrap.Length > 0;
        if (!wrap && (_game.Status != LevelRunStatus.Playing || _story.Running || _game.Level.Number != _tutorial.Day)) { EndTutorial(); return; }
        if (wrap && _game.Level.Number < _tutorial.Day) { EndTutorial(); return; }
        if (!_stepShown)
        {
            _stepWait += delta;
            bool ready = step.When switch
            {
                "delay" => _stepWait >= step.Delay,
                "stage" => (_tracked = FirstAtStage(step.Stage)) >= 0,
                _ => true,
            };
            if (!ready) { _tutorialLayer.Watch(); return; }
            _stepShown = true;
            BeginStep(step);
        }
        if (TimeRuns) _stepTime += delta;
        _shownFor += delta;
        // 阅读步停多久都是玩家在读，不计空闲；只有操作步 90 秒没动静才问。
        if (KindOf(step) != TutorialLayer.GuideKind.Read) _idle += delta;
        // 迭代 7 (A3 and A4 are one step): the step's own clock starts at the first seed in the ground.
        if (step.Advance == "planted" && _planted == 0) _stepTime = 0;
        _fogSeen |= _game.ScriptFogActive;

        bool gone = _tracked >= 0 && _game.Slots[_tracked] == null;
        bool done = step.Advance switch
        {
            "click" => _clicked,
            "sowing" => _sowing,
            "planted" => _planted >= step.Count || SowableSeeds == 0,
            "lamp" => _lampMoved,
            "turn" => _lampTurned,
            "darkness" => (_tracked = Array.FindIndex(_game.Slots.ToArray(), p => p is { } plant && plant.Darkness >= step.Darkness)) >= 0,
            "card" => gone || _open.Contains(_tracked),
            "speed" => Math.Abs(Speeds[_speedIndex] - step.Speed) < 1e-6,
            "harvested" => _harvests > 0 || gone,
            "sownOwn" => _sownOwn > 0 || SowableSeeds == 0,
            "stage" => PlantsAtLeast(step.AllStage),
            "form" => _tracked >= 0 && _game.FormOf(_tracked)?.ToString() == step.Form,
            "fogEnd" => _fogSeen && !_game.ScriptFogActive,
            "shop" => _shopRow.Visible,
            "bought" => _bought > 0,
            "nextDay" => _nextPressed,
            _ => false,
        };
        if (done)
        {
            if (step.Advance == "harvested") _pinned.Remove(_tracked);
            if (step.CloseCard) _pinned.Remove(_tracked);
            if (step.EndIn > 0) { HandBack(step); return; }
            NextStep(null);
            return;
        }
        if (step.AutoSeconds > 0 && _stepTime >= step.AutoSeconds) { NextStep(step.TimeoutGo); return; }
        if (StepSilent) { _tutorialLayer.Watch(); return; }
        bool waits = step.Advance is "choice" or "stage" or "form" or "fogEnd" or "auto" or "click" || step.AutoSeconds > 0;
        if (!_asking && !waits && _idle >= _tutorial.IdleSeconds) { _asking = true; _sound.Play(Sfx.F1); }

        var quads = step.Highlight.SelectMany(GuideQuads).ToList();
        if (_asking)
            _tutorialLayer.Present("", _tutorial.IdleText, quads, false, new[] { _tutorial.IdleContinue, _tutorial.IdleQuit }, "", "");
        else
        {
            var kind = KindOf(step);
            bool choice = step.Advance == "choice";
            int shown = _tutorial.Steps.Count(s => s.Advance != "choice" && s.Text.Length > 0 && !s.NoCount);
            int number = _number = Math.Max(_number, _tutorial.Steps.Take(_step + 1).Count(s => s.Advance != "choice" && s.Text.Length > 0 && !s.NoCount));
            string foot = kind switch
            {
                TutorialLayer.GuideKind.Read => step.ContinueText.Length > 0 ? step.ContinueText : _tutorial.ClickText,
                TutorialLayer.GuideKind.Watch => _tutorial.ObserveText,
                _ => "",
            };
            // 要按的键：移光步画出 W A S D Q E，当前要按的那个呼吸，Q、E 只做说明；别的按键步只画自己。
            bool lampKeys = step.Keys.Any(k => k is "W" or "A" or "S" or "D");
            var caps = step.Keys.Length == 0 ? null : lampKeys ? new[] { "W", "A", "S", "D", "Q", "E" } : step.Keys;
            _tutorialLayer.Present(choice || step.NoCount ? "" : $"引导 {number:00} / {shown:00}", step.Text.Replace("{n}", $"{_game.Earned.Sum(e => e.Points)}"), quads,
                passThrough: kind == TutorialLayer.GuideKind.Act && !choice && step.Keys.Length == 0 && step.Advance != "darkness",
                choice ? step.Choices.Select(c => c.Text).ToArray() : null,
                foot, choice ? "" : _tutorial.SkipText, kind, caps, step.Keys);
        }
    }

    /// <summary>The followed plant on screen: its pit, its body up to the anchor, its bar.</summary>
    private Rect2? PlantBox()
    {
        if (_tracked < 0 || _game.Slots[_tracked] == null) return null;
        var pit = _view.PitOutline(_tracked, .04f);
        var box = new Rect2(pit[0], Vector2.Zero);
        foreach (var p in pit) box = box.Expand(p);
        box = box.Expand(_overlay.PlantAnchor(_tracked));
        if (_overlay.BarAt(_tracked) is { Visible: true } own)
            box = box.Merge(new Rect2(own.GlobalPosition, new Vector2(PlantStatusBar.Width, PlantStatusBar.Height)).Grow(4));
        return box.Grow(6);
    }

    private static Vector2[] Quad(Rect2 r) => new[] { r.Position, new Vector2(r.End.X, r.Position.Y), r.End, new Vector2(r.Position.X, r.End.Y) };

    /// <summary>Where a highlight is on screen now (tutorial.json 「highlight」): four corners each.</summary>
    private IEnumerable<Vector2[]> GuideQuads(string what)
    {
        switch (what)
        {
            case "vitality":
                float width = ChamberStyle.Serif.GetStringSize(_score.Text, HorizontalAlignment.Left, -1, 28).X;
                float right = _score.Position.X + _score.Size.X;
                yield return Quad(new Rect2(right - Mathf.Max(width, 322) - 10, 40, Mathf.Max(width, 322) + 20, 62));
                break;
            case "seeds": yield return Quad(_seeds.GetGlobalRect().Grow(5)); break;
            case "pause": yield return Quad(_pause.GetGlobalRect().Grow(5)); break;
            case "speed": yield return Quad(_speed.GetGlobalRect().Grow(5)); break;
            case "journalTab": yield return Quad(_journalTab.GetGlobalRect().Grow(5)); break;
            case "tasks":   // 最终版 (引导 C4): the day's task lines at the top right, as wide as their longest line
                if (_tasks.Visible && _tasks.GetChildCount() > 0)
                {
                    float w = _tasks.GetChildren().OfType<Label>().Max(l => ChamberStyle.Serif.GetStringSize(l.Text, HorizontalAlignment.Left, -1, ChamberStyle.SmallSize).X);
                    var r = _tasks.GetGlobalRect();
                    float h = _tasks.GetChildCount() * TaskLines.RowHeight;
                    yield return Quad(new Rect2(r.End.X - w - 8, r.Position.Y - 3, w + 16, h + 6));
                }
                else yield return Quad(_journalTab.GetGlobalRect().Grow(5));
                break;
            case "litEmpty":
                for (int i = 0; i < _game.SlotCount; i++)
                    if (_game.IsPitEmpty(i) && _game.IsLit(i)) yield return _view.PitOutline(i, .04f);
                break;
            case "bars":
                for (int i = 0; i < _game.SlotCount; i++)
                    if (_game.Slots[i] != null && _overlay.BarAt(i) is { Visible: true } bar)
                        yield return Quad(new Rect2(bar.GlobalPosition, new Vector2(PlantStatusBar.Width, PlantStatusBar.Height)).Grow(7));
                break;
            case "plant":
                if (PlantBox() is { } box) yield return Quad(box);
                break;
            case "cells":   // 12-10: the cells the step names
                foreach (var name in _tutorial.Steps[_step].Cells)
                    if (SlotOf(name) is var named and >= 0) yield return _view.PitOutline(named, .04f);
                break;
            case "points": yield return Quad(_points.GetGlobalRect().Grow(6)); break;
            case "next": yield return Quad(_next.GetGlobalRect().Grow(5)); break;
            case "shop": yield return Quad(_shop.GetGlobalRect().Grow(5)); break;
            case "shelf":
                if (_shopRow.Visible) yield return Quad(_shopRow.GetGlobalRect().Grow(5));
                break;
            case "ware":   // the pansy's button on the shelf
                if (_shopRow.Visible && _shopRow.GetNodeOrNull<Button>("Buy_pansy") is { } ware) yield return Quad(ware.GetGlobalRect().Grow(5));
                break;
            case "resultCard": yield return Quad(_resultCard.GetGlobalRect().Grow(4)); break;
            case "beam":
                var lit = Enumerable.Range(0, _game.SlotCount).Where(_game.IsLit).ToList();
                if (lit.Count == 0) break;
                int n = _game.GridSize;
                float x0 = lit.Min(i => i % n) - .5f, x1 = lit.Max(i => i % n) + .5f, y0 = lit.Min(i => i / n) - .5f, y1 = lit.Max(i => i / n) + .5f;
                float half = (n - 1) * .5f;
                yield return new[]
                {
                    _view.Screen(new Vector3(x0 - half, 0, y0 - half)), _view.Screen(new Vector3(x1 - half, 0, y0 - half)),
                    _view.Screen(new Vector3(x1 - half, 0, y1 - half)), _view.Screen(new Vector3(x0 - half, 0, y1 - half)),
                };
                break;
            case "card":
                if (_cards.TryGetValue(_tracked, out var card)) yield return Quad(card.GetGlobalRect().Grow(5));
                break;
            case "harvest":
                if (_cards.TryGetValue(_tracked, out var mother) && mother.FindChild("Harvest", true, false) is Button { Visible: true } harvest)
                    yield return Quad(harvest.GetGlobalRect().Grow(5));
                break;
        }
    }
}
