using System;
using System.Linq;
using System.Text.Json;
using Godot;
using OneBeam.Levels.Domain;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>
/// 迭代 8：游戏的外壳。标题（就在实验舱的实景上，一束光慢慢扫过空的试验田）、Esc 菜单、设置、存档。
/// 画面在 ShellViews.cs，文件在 SaveFiles.cs，存的田在规则层 DaySave.cs。
/// Scripted runs (tests) never see the title and keep nothing on disk; `-- --day=N` also skips the title.
/// </summary>
public partial class ChamberGame
{
    private CanvasLayer _hudLayer = null!;
    private TitleScreen _titleScreen = null!;
    private PauseMenu _pauseMenu = null!;
    private SettingsPanel _settingsPanel = null!;
    private ColorRect _shellCover = null!;
    private Tween? _shellFade;
    private bool _titleMode;
    private GameSettings _settings = new();
    private GameSave _save = new();

    private bool ShellOpen => _titleMode || _pauseMenu.Visible || _settingsPanel.Visible;
    /// <summary>The clock waits while the menu is open — only on days that can be paused (第 7 天起不能暂停).</summary>
    private bool ShellHolds => _titleMode || ((_pauseMenu.Visible || _settingsPanel.Visible) && _game.Level.CanPause);
    private bool AutoLowerOn => _settings.Quality == "auto" && Ui.QualityAutoLower;

    // ---- For scripted checks and captures ---------------------------------------------------------

    public void ShowTitleForTest() => ShowTitle(firstTime: false, fadeSeconds: 0.01f);
    public bool TitleShownForTest() => _titleMode && _titleScreen.Visible;
    public string TitleContinueForTest() => _titleScreen.ContinueTextForTest;
    public void PressEscapeForTest() => PressKeyForTest("Escape");
    public bool MenuShownForTest() => _pauseMenu.Visible;
    public string MenuStateForTest() => _pauseMenu.StateForTest;
    public bool SettingsShownForTest() => _settingsPanel.Visible;
    public void OpenSettingsForTest() => OpenSettings();
    public bool ClockRunsForTest() => TimeRuns;
    /// <summary>Tests: the day's opening as the save holds it (JSON).</summary>
    public string DayStartJsonForTest() => JsonSerializer.Serialize(_game.ExportDayStart(), CampaignData.Options);
    /// <summary>Tests: put a save in memory (null or broken JSON included) and press 「继续」 on the title.</summary>
    public string ContinueFromJsonForTest(string json)
    {
        _save = new GameSave();
        try { _save.DayStart = JsonSerializer.Deserialize<DayStartSave>(json, CampaignData.Options); } catch (Exception) { }
        _save.Day = _save.DayStart?.Day ?? 4;
        return ContinueSaved() ? "resumed" : "opening";
    }
    public void ContinueForTest() => ContinueSaved();
    /// <summary>Tests: play the ending as if day 12 had just been won.</summary>
    public void EndingForTest() => Ending();

    // ---- Files ------------------------------------------------------------------------------------

    private void LoadShellFiles()
    {
        var read = _keepFiles ? SaveFiles.Read<GameSettings>(SaveFiles.SettingsPath) : null;
        string? readLook = read?.Look;
        _settings = read?.Checked() ?? new GameSettings();
        // 12-08: scripted runs (tests) play 难 — the numbers as they were, so their checks stay as written.
        if (!_keepFiles) _settings.Difficulty = "hard";
        // 最终版: a 画面方案 the settings no longer offer (paper / feed, put away 12-07) is read as 默认 and written back,
        // so the row has its choice and the picture matches it.
        if (_keepFiles && read != null && readLook != _settings.Look) SaveFiles.Write(SaveFiles.SettingsPath, _settings);
        _save = (_keepFiles ? SaveFiles.Read<GameSave>(SaveFiles.SavePath) : null) ?? new GameSave();
        _save.Best ??= new();
        ApplySettings(first: true);
    }

    private void WriteSave() { if (_keepFiles) SaveFiles.Write(SaveFiles.SavePath, _save); }

    /// <summary>Each day's opening (a new day, a jump, 「继续」): the field as it stands now, before the clock runs.</summary>
    private void SaveDayStart()
    {
        if (_titleMode) return;
        try
        {
            _save.DayStart = _game.ExportDayStart();
            _save.Day = _game.Level.Number;
            _save.Reached = Math.Max(_save.Reached, _save.Day);
            _save.SavedAt = Time.GetDatetimeStringFromSystem();
            WriteSave();
        }
        catch (Exception e) { GD.Print($"存档没写成：{e.GetType().Name}"); }
    }

    private void RecordBest(int day)
    {
        int vitality = (int)Math.Floor(_game.Vitality + 1e-9);
        string key = day.ToString();
        if (_save.Best.TryGetValue(key, out int old) && old >= vitality) return;
        _save.Best[key] = vitality;
        WriteSave();
    }

    private void RecordFinished()
    {
        _save.Finished = true;
        WriteSave();
    }

    // ---- Settings ---------------------------------------------------------------------------------

    /// <summary>12-08 难度: the darkness-gathering factor of the chosen difficulty (camera-levels.json interface).</summary>
    private double DarkScale => _settings.Difficulty == "hard" ? Ui.DarkScaleHard : Ui.DarkScaleNormal;

    /// <summary>Every simulation the game makes or resumes takes the difficulty here.</summary>
    private LevelSimulation WithDifficulty(LevelSimulation sim)
    {
        sim.DarkScale = DarkScale;
        return sim;
    }

    private void ApplySettings(bool first = false)
    {
        _game.DarkScale = DarkScale;   // 12-08 难度: takes effect at once, on the day being played too
        ChamberAudio.SetVolumes(_settings.Master, _settings.Music, _settings.Effects);
        SetQuality(GraphicsQuality.Parse(_settings.Quality == "auto" ? Ui.Quality : _settings.Quality));
        SetLook(ChamberLook.Parse(_settings.Look is { Length: > 0 } look ? look : Ui.Look));   // 迭代 10
        if (_keepFiles && DisplayServer.GetName() != "headless")
        {
            var mode = DisplayServer.WindowGetMode();
            bool full = mode is DisplayServer.WindowMode.Fullscreen or DisplayServer.WindowMode.ExclusiveFullscreen;
            if (full != _settings.Fullscreen)
                DisplayServer.WindowSetMode(_settings.Fullscreen ? DisplayServer.WindowMode.Fullscreen : DisplayServer.WindowMode.Windowed);
        }
        if (!first && !_settings.Tutorial) EndTutorial();
    }

    private void SettingsChanged(GameSettings settings)
    {
        _settings = settings.Checked();
        ApplySettings();
        if (_keepFiles) SaveFiles.Write(SaveFiles.SettingsPath, _settings);
        _sound.Play(Sfx.F1);   // 最终版: a key, not a page (F2 is opening the settings)
    }

    /// <summary>
    /// 12-09: 设置里「新手引导」从关切到开。引导走完或跳过时设置会自己关掉它（EndTutorial），玩家在这里再打开就能重新进入：
    /// 只忘掉「已完成」，不动当前这一局（不跳天、不碰存档）；下一次进第 1 天（新开一局、从标题「开始」）时再问一遍。
    /// </summary>
    private void TutorialSwitchedOn() => _progress.Forget("tutorial");

    public bool TutorialSettingForTest() => _settings.Tutorial;
    /// <summary>Tests: the 新手引导 row of the settings, switched.</summary>
    public void SwitchTutorialSettingForTest(bool on)
    {
        bool was = _settings.Tutorial;
        _settings.Tutorial = on;
        if (on && !was) TutorialSwitchedOn();
    }

    private void OpenSettings()
    {
        _settingsPanel.Open(_settings);
        _sound.Play(Sfx.F2);
    }

    // ---- Building ---------------------------------------------------------------------------------

    private void BuildShell()
    {
        var layer = new CanvasLayer { Name = "Shell", Layer = 3 };
        AddChild(layer);
        var root = new Control { Name = "Root", MouseFilter = Control.MouseFilterEnum.Ignore };
        root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(root);

        _titleScreen = new TitleScreen { Visible = false };
        root.AddChild(_titleScreen);
        _titleScreen.ContinuePressed += () => { _sound.Play(Sfx.F1); _titleScreen.FadeOut(.7f, () => { ContinueSaved(); LiftCover(); }); };
        _titleScreen.StartPressed += () => { _sound.Play(Sfx.F1); _titleScreen.FadeOut(.7f, () => { StartNew(); LiftCover(); }); };
        _titleScreen.SettingsPressed += OpenSettings;
        _titleScreen.QuitPressed += () => GetTree().Quit();
        // 最终版: 「从第 1 天开始」 with a save asks a second click; that first click gets the key sound too.
        if (_titleScreen.FindChild("Start", true, false) is Button start) start.Pressed += () => _sound.Play(Sfx.F1);

        _pauseMenu = new PauseMenu();
        root.AddChild(_pauseMenu);
        _pauseMenu.ResumePressed += CloseMenu;
        _pauseMenu.RestartPressed += () => { CloseMenu(); Restart(); };
        _pauseMenu.SettingsPressed += OpenSettings;
        _pauseMenu.TitlePressed += () => { CloseMenu(); ShowTitle(firstTime: false); };

        _settingsPanel = new SettingsPanel();
        root.AddChild(_settingsPanel);
        _settingsPanel.Changed += SettingsChanged;
        _settingsPanel.TutorialEnabled += TutorialSwitchedOn;
        _settingsPanel.BackPressed += () => { _settingsPanel.Visible = false; _sound.Play(Sfx.F3); };

        _shellCover = new ColorRect { Name = "Cover", Color = Colors.Black with { A = 0 }, MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        _shellCover.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(_shellCover);
    }

    /// <summary>The day has started behind black: the black lifts.</summary>
    private void LiftCover()
    {
        _shellFade?.Kill();
        _shellCover.Visible = true;
        _shellCover.Color = Colors.Black;
        _shellFade = CreateTween();
        _shellFade.TweenProperty(_shellCover, "color:a", 0f, .9f).SetTrans(Tween.TransitionType.Sine);
        _shellFade.TweenCallback(Callable.From(() => _shellCover.Visible = false));
    }

    // ---- Title ------------------------------------------------------------------------------------

    /// <summary>The empty field the title shows: day 6's 5×5 with nothing planted, no fog, nothing running.</summary>
    private LevelDefinition TitleDay => Days[Math.Min(5, Days.Length - 1)] with { Opening = null, Fog = Array.Empty<FogDefinition>() };

    /// <summary>迭代 9: where the title's camera looks, in cells from the field's middle (negative x = the field sits right).</summary>
    private static readonly Vector2 TitleFieldShift = new(-1.6f, 0);

    private void ShowTitle(bool firstTime, float fadeSeconds = 0)
    {
        _pauseMenu.Visible = _settingsPanel.Visible = false;
        CancelShow();
        _story.Cancel();
        _tutorialRan = false;
        _wrapNext = -1;
        _guidedDay = false;
        _titleMode = true;
        _overlay.HideLabels = true;
        _game = WithDifficulty(new LevelSimulation(_config.Rules, TitleDay, _config.GridSize, _config.Campaign));
        _game.TakeEvents();
        _view.ResizeField(_game.GridSize);
        ResetInterface();
        _sound.Resume();
        _sound.SetStage(1);
        _hudLayer.Visible = false;
        // 迭代 9: the field a little to the right, so the menu's dark third on the left does not cover its columns.
        _overlay.SweepLight = true;
        _view.TitleFocus(TitleFieldShift);
        int day = _save.DayStart?.Day ?? _save.Day;
        string? saved = day >= 1 && day <= Days.Length ? Days[day - 1].Name ?? $"第 {day} 天" : null;
        string status = _save.Finished ? $"12 天全都走完啦！" : "";
        _titleScreen.Setup(saved, status);
        _titleScreen.Visible = true;
        _titleScreen.FadeIn(fadeSeconds > 0 ? fadeSeconds : firstTime ? 2.5f : 1.5f);
    }

    private void LeaveTitle()
    {
        if (!_titleMode) return;
        _titleMode = false;
        _overlay.HideLabels = false;
        _overlay.SweepLight = false;
        _view.TitleFocus(Vector2.Zero);
        _titleScreen.Visible = false;
        _hudLayer.Visible = true;
    }

    /// <summary>A slow sweep over the empty field, the light drifting and turning a little (only the picture; the rules stay still).</summary>
    private void TitleBeam()
    {
        float t = (float)_uiSeconds;
        var center = new Vector2(Mathf.Sin(t * .17f) * 1.5f, Mathf.Sin(t * .11f + 1.3f) * 1.1f);
        float angle = Mathf.Sin(t * .05f) * 1.2f;
        var (major, minor) = LevelSimulation.BeamAxes(BeamDirection.East, _game.Level.LightRange);
        _view.LampsFixed = false;
        _view.SetAuxiliaryBeams(_game.Auxiliary);
        _view.SetBeam(center, angle, new Vector2((float)major, (float)minor));
    }

    private void StartNew()
    {
        // A new run from day 1: the field and the day are new; the best of each day and the seen ending stay.
        _save = new GameSave { Best = _save.Best, Finished = _save.Finished, Reached = _save.Reached };
        _tutorialRan = false;
        LoadOpening(1, fresh: true, null, announce: false);
        _view.Arrive(Ui.CameraArriveSeconds, Ui.CameraArriveZoom);
    }

    /// <summary>
    /// 「继续」: the saved day as it opened. A save that cannot be read or does not fit the rules is not an error:
    /// the day opens on its expected field (days.json "opening") instead. True when the saved field was used.
    /// </summary>
    private bool ContinueSaved()
    {
        int day = Math.Clamp(_save.DayStart?.Day ?? _save.Day, 1, Days.Length);
        if (_save.DayStart is { } start)
        {
            try
            {
                var sim = WithDifficulty(LevelSimulation.ResumeDay(_config.Rules, Days[start.Day - 1], _config.Campaign, start));
                CancelShow();
                LeaveTitle();
                _seenFeedback.Clear();
                _game = sim;
                _game.TakeEvents();
                if (!PrepareShow(full: false)) _game.StartTurning();   // 追加版: 读档到第 7 天 skips the show's first three parts
                _view.ResizeField(_game.GridSize);
                ResetInterface();
                _sound.Resume();
                _sound.SetStage(MusicStage);
                _view.Arrive(Ui.CameraArriveSeconds, Ui.CameraArriveZoom);
                ShowMarker();
                SaveDayStart();
                return true;
            }
            catch (Exception e) { GD.Print($"存档的田读不出来，改从第 {day} 天的默认开局：{e.GetType().Name} {e.Message}"); }
        }
        LoadOpening(day, fresh: true, null, announce: false);
        _view.Arrive(Ui.CameraArriveSeconds, Ui.CameraArriveZoom);
        return false;
    }

    // ---- Esc menu ---------------------------------------------------------------------------------

    /// <summary>Esc and the keys while a shell screen is open. True when the key is taken.</summary>
    private bool ShellKey(Key key)
    {
        if (key != Key.Escape) return ShellOpen;
        if (_settingsPanel.Visible) { _settingsPanel.Visible = false; _sound.Play(Sfx.F3); return true; }
        if (_titleMode) return true;
        // Esc skips a scene, as before — except while the plants wither in the day-7 show (追加版): the menu opens then.
        if (_story.Running && _show != ShowPart.Wither) return false;
        if (_pauseMenu.Visible) { CloseMenu(); return true; }
        OpenMenu();
        return true;
    }

    /// <summary>From day 7 (no pause): the Esc menu's line, also the greyed pause button's tooltip and its refusal (最终版).</summary>
    private const string NoPauseLine = "没有人会来按下暂停，时间照常在走。";

    private void OpenMenu()
    {
        int day = _game.Level.Number;
        bool canPause = CanPauseLooks;   // 追加版: the day-7 show's first parts still read as days 1–6
        string state = !canPause ? NoPauseLine
            : _game.Status != LevelRunStatus.Playing ? "今天已经结束啦。"
            : _readyToStart ? "时间还没开始走。"
            : "已暂停。";
        bool vitalityGoal = _game.Level.Goal.All.Any(c => c.Type == Conditions.Vitality);
        string best = vitalityGoal && _save.Best.TryGetValue(day.ToString(), out int v) ? $"这一天最好　生机 {v}" : "";
        _pauseMenu.Open($"{_texts.JournalNameOn(_masked ? _texts.LaterFromDay - 1 : day)} · {Days[day - 1].Name ?? $"第 {day} 天"}", state, best);
        if (canPause) _sound.SetPaused(true);
        _sound.Play(Sfx.F2);
    }

    private void CloseMenu()
    {
        _pauseMenu.Visible = false;
        _settingsPanel.Visible = false;
        if (CanPauseLooks) _sound.SetPaused(_paused);
        _sound.Play(Sfx.F3);
    }
}

/// <summary>迭代 8: the Music and Effects buses (both send to Master), and the three volumes of the settings.</summary>
public static class ChamberAudio
{
    /// <summary>12-08: Score carries the game's music into Music; a CG fades Score alone (SoundDirector.SetCutscene).</summary>
    public const string Music = "Music", Effects = "Effects", Score = "Score";

    public static void EnsureBuses()
    {
        Bus(Music);
        Bus(Effects);
        Bus(Score, Music);
    }

    private static int Bus(string name, string send = "Master")
    {
        int index = AudioServer.GetBusIndex(name);
        if (index >= 0) return index;
        AudioServer.AddBus();
        index = AudioServer.BusCount - 1;
        AudioServer.SetBusName(index, name);
        AudioServer.SetBusSend(index, send);
        return index;
    }

    public static void SetVolumes(float master, float music, float effects)
    {
        EnsureBuses();
        Set(0, master);
        Set(Bus(Music), music);
        Set(Bus(Effects), effects);
    }

    private static void Set(int bus, float linear)
    {
        AudioServer.SetBusMute(bus, linear <= .001f);
        AudioServer.SetBusVolumeDb(bus, Mathf.LinearToDb(Mathf.Max(linear, .001f)));
    }
}
