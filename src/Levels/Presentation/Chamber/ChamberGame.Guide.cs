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
    // 最终版（最后修补）：_lampFree = BQ 做完了，之后不锁 W A S D Q E；_litBeforeTurn = BQ 出来时照着的植株；
    // _returnTo = 因为 BQ 那一转有植株离开了光，先回到「把光挪回来」那一步，做完接着走的那一步；_number = 已经显示过的最大步数。
    private bool _lampFree;
    private readonly List<int> _litBeforeTurn = new();
    private string? _returnTo;
    private int _number;
    private double _stepTime, _stepWait, _idle;
    private int _tracked = -1, _planted, _harvests, _sownOwn;
    private bool _tutorialRan, _goalLine, _resultSignalled, _lampOfferSeen;
    private readonly HashSet<string> _speciesSeen = new();

    // 迭代 7: a step with no text is a silent wait (the player watches what happens, nothing is locked).
    private bool StepSilent => _step >= 0 && _tutorial.Steps[_step].Text.Length == 0;
    private bool TutorialBlocking => _step >= 0 && _stepShown && !StepSilent;
    private bool TutorialHolding => TutorialBlocking && (_asking || (_tutorial.Steps[_step].Pause && !_released));

    // ---- For scripted checks ---------------------------------------------------------------------

    /// <summary>Tests only: turn the tutorial, hints and codex cards on (nothing is saved) and start day 1 again.</summary>
    public void EnableGuideForTest()
    {
        _guided = true;
        _progress = new GuideProgress(false);
        _tutorialRan = false;
        JumpToDay(1, fresh: true);
        _messageTime = 0;
    }

    public string TutorialStepForTest() => _step >= 0 ? _tutorial.Steps[_step].Id : "";
    public bool TutorialShownForTest() => TutorialBlocking;
    public bool TutorialHoldingForTest() => TutorialHolding;
    public bool TutorialAskingForTest() => _asking;
    public string TutorialTextForTest() => _tutorialLayer.Visible ? _tutorialLayer.TextForTest : "";
    public void TutorialClickForTest() => TutorialClicked();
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
        _tutorialLayer = new TutorialLayer();
        root.AddChild(_tutorialLayer);
        _tutorialLayer.Clicked += TutorialClicked;
        _tutorialLayer.Chosen += TutorialChosen;
        _tutorialLayer.Skipped += () => { _sound.Play(Sfx.F3); EndTutorial(); };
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

    private void StartTutorial()
    {
        _step = 0;
        _stepShown = _asking = false;
        _stepWait = 0;
        _tracked = -1;
        _planted = _harvests = _sownOwn = 0;
        _tutorialRan = true;
        _lampFree = false;
        _litBeforeTurn.Clear();
        _returnTo = null;
        _number = 0;
    }

    /// <summary>Tutorial over (finished, skipped, or the day ended under it): never asked again by itself.</summary>
    private void EndTutorial()
    {
        if (_step < 0) return;
        _step = -1;
        _asking = false;
        _tutorialLayer.Dismiss();
        _progress.Mark("tutorial");
        // 12-09 策划案：走完（或跳过）引导就在设置里把「新手引导」关掉，玩家在设置里再打开就能重新进入，不是让它再也找不到。
        if (_settings.Tutorial)
        {
            _settings.Tutorial = false;
            if (_keepFiles) SaveFiles.Write(SaveFiles.SettingsPath, _settings);
        }
    }

    /// <summary>设置里「重新打开引导」的替身（调试键 tutorial.json restartKey）：回到第 1 天，重新问一遍。</summary>
    private void ReopenTutorial()
    {
        _progress.Forget("tutorial");
        _tutorialRan = false;
        JumpToDay(_tutorial.Day, fresh: true);
        _messageTime = 0;
    }

    private void TutorialClicked()
    {
        _idle = 0;
        if (TutorialBlocking && !_asking) _clicked = true;
    }

    private void TutorialChosen(int index)
    {
        if (!TutorialBlocking) return;
        _idle = 0;
        _sound.Play(Sfx.F2);
        if (_asking)
        {
            _asking = false;
            if (index == 1) EndTutorial();
            return;
        }
        var step = _tutorial.Steps[_step];
        if (index < step.Choices.Length && step.Choices[index].Go == "quit") EndTutorial();
        else { _progress.Mark("tutorial"); NextStep(null); }
    }

    // 最终版（最后修补）：BQ 做完以后，引导余下的步骤里 W A S D Q E 都不再锁，玩家随时能把光转回来 / 挪回来。
    private static readonly Key[] LampKeys = { Key.W, Key.A, Key.S, Key.D, Key.Q, Key.E };

    private bool GuideAllowsKey(Key key) =>
        !TutorialBlocking || (_lampFree && LampKeys.Contains(key))
        || (!_asking && _tutorial.Steps[_step].Keys.Contains(key.ToString()));

    /// <summary>A lamp key was taken while a step showed: time runs again so the light can travel.</summary>
    private void GuideLampMoved()
    {
        _idle = 0;
        if (!TutorialBlocking) return;
        _lampMoved = _released = true;
        if (_lampFree) _asking = false;   // 「还要继续引导吗」问着时动了灯：就是在继续
    }

    /// <summary>最终版 (引导 BQ): the main light turned (Q / E) while a step showed.</summary>
    private void GuideLampTurned()
    {
        _idle = 0;
        if (!TutorialBlocking) return;
        _lampTurned = _released = true;
        if (_lampFree) _asking = false;
    }

    /// <summary>最终版（最后修补）：BQ 那一转让哪一株离开了光（转之前照着、现在没照着），没有是 -1。先看跟着的那一株。</summary>
    private int LeftLightByTurn()
    {
        foreach (int slot in _litBeforeTurn.OrderBy(s => s == _tracked ? 0 : 1))
            if (_game.Slots[slot] != null && !Lit(slot)) return slot;
        return -1;
    }

    private void NextStep(string? id)
    {
        int next = id == null ? _step + 1 : Array.FindIndex(_tutorial.Steps, s => s.Id == id);
        if (next < 0 || next >= _tutorial.Steps.Length) { EndTutorial(); return; }
        _step = next;
        _stepShown = false;
        _stepWait = 0;
        _tutorialLayer.Dismiss();
    }

    private int FirstAtStage(int stage)
    {
        for (int i = 0; i < _game.SlotCount; i++)
            if (_game.Slots[i] is { } p && (int)p.Stage >= stage) return i;
        return -1;
    }

    private bool Lit(int slot) => slot >= 0 && _game.Slots[slot] != null && _game.CellsOf(slot).Any(_game.IsLit);

    private void UpdateTutorial(double delta)
    {
        if (_step < 0) return;
        if (_game.Status != LevelRunStatus.Playing || _story.Running || _game.Level.Number != _tutorial.Day) { EndTutorial(); return; }
        var step = _tutorial.Steps[_step];
        if (!_stepShown)
        {
            _stepWait += delta;
            bool ready = step.When switch
            {
                "delay" => _stepWait >= step.Delay,
                "stage" => (_tracked = FirstAtStage(step.Stage)) >= 0,
                _ => true,
            };
            if (!ready) return;
            _stepShown = true;
            _stepTime = _idle = 0;
            _released = _clicked = _lampMoved = _lampTurned = _asking = false;
            if (step.ResetSpeed) _speedIndex = 1;
            if (step.Advance is not ("planted" or "sownOwn")) _sowing = false;
            _shoveling = _picking = false;
            _shopRow.Visible = false;
            if (step.OpenCard && _tracked >= 0) Pin(_tracked);
            // 迭代 7: a card left open earlier (引导 B4) must not cover the plant this step points at.
            if (step.Highlight.Contains("plant") && PlantBox() is { } aim)
                _pinned.RemoveAll(s => s != _tracked && _cards.TryGetValue(s, out var c) && c.GetGlobalRect().Intersects(aim));
            if (step.Advance == "card") _pinned.Remove(_tracked);   // the step is to open it
            if (step.Advance == "turn")
            {
                _litBeforeTurn.Clear();
                for (int i = 0; i < _game.SlotCount; i++)
                    if (Lit(i)) _litBeforeTurn.Add(i);
            }
            if (!StepSilent) _sound.Play(Sfx.F1);
        }
        _stepTime += delta;
        _idle += delta;
        // 迭代 7 (A3 and A4 are one step): the step's own clock starts at the first seed in the ground.
        if (step.Advance == "planted" && _planted == 0) _stepTime = 0;

        bool gone = _tracked >= 0 && _game.Slots[_tracked] == null;
        bool done = step.Advance switch
        {
            "click" => _clicked,
            "sowing" => _sowing,
            "planted" => _planted >= step.Count || SowableSeeds == 0,
            "lamp" => _lampMoved,
            "turn" => _lampTurned,
            "darkness" => (_tracked = Array.FindIndex(_game.Slots.ToArray(), p => p is { } plant && plant.Darkness >= step.Darkness)) >= 0,
            "lit" => gone || (_released && Lit(_tracked)),
            "card" => gone || _open.Contains(_tracked),
            "speed" => Math.Abs(Speeds[_speedIndex] - step.Speed) < 1e-6,
            "harvested" => _harvests > 0 || gone,
            "sownOwn" => _sownOwn > 0 || SowableSeeds == 0,
            _ => false,
        };
        if (done)
        {
            if (step.Advance == "harvested") _pinned.Remove(_tracked);
            if (step.Advance == "turn")
            {
                // 最终版（最后修补）：转过以后不再锁灯；这一转让哪株离开了光，就先回到「把光挪回来」那一步（同一句），指着它。
                _lampFree = true;
                int left = LeftLightByTurn();
                int back = Array.FindIndex(_tutorial.Steps, s => s.Advance == "lit");
                if (left >= 0 && back >= 0 && _step + 1 < _tutorial.Steps.Length)
                {
                    _tracked = left;
                    _returnTo = _tutorial.Steps[_step + 1].Id;
                    NextStep(_tutorial.Steps[back].Id);
                    return;
                }
            }
            if (step.Advance == "lit" && _returnTo != null)
            {
                string go = _returnTo;
                _returnTo = null;
                NextStep(go);
                return;
            }
            NextStep(null);
            return;
        }
        if (step.AutoSeconds > 0 && _stepTime >= step.AutoSeconds) { NextStep(step.TimeoutGo); return; }
        if (StepSilent) { _tutorialLayer.Dismiss(); return; }
        bool waits = step.Advance is "darkness" or "choice" || (step.Advance == "lit" && _released);
        if (!_asking && !waits && _idle >= _tutorial.IdleSeconds) { _asking = true; _sound.Play(Sfx.F1); }

        var quads = step.Highlight.SelectMany(GuideQuads).ToList();
        if (_asking)
            _tutorialLayer.Present("", _tutorial.IdleText, quads, false, new[] { _tutorial.IdleContinue, _tutorial.IdleQuit }, "", "");
        else
        {
            bool choice = step.Advance == "choice", click = step.Advance == "click";
            int shown = _tutorial.Steps.Count(s => s.Advance != "choice" && s.Text.Length > 0);
            // 最终版（最后修补）：BQ 之后回到「把光挪回来」时步数不往回跳（仍显示 BQ 那一步的数）。
            int number = _number = Math.Max(_number, _tutorial.Steps.Take(_step + 1).Count(s => s.Advance != "choice" && s.Text.Length > 0));
            _tutorialLayer.Present(choice ? "" : $"引导 {number:00} / {shown:00}", step.Text, quads,
                passThrough: !click && !choice && step.Keys.Length == 0 && step.Advance != "darkness",
                choice ? step.Choices.Select(c => c.Text).ToArray() : null,
                click ? _tutorial.ClickText : "", choice ? "" : _tutorial.SkipText);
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
