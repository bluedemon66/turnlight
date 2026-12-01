using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OneBeam.Levels.Domain;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>
/// The ten days seen through the chamber camera (<see cref="LevelSimulation"/>; rules in
/// data/camera-levels.json, plants in data/species.json, days in data/days.json). The light is moved
/// only with the keyboard (WASD one cell, two keys at once go diagonally; Q/E turn 45 degrees); seeds
/// are sown, the shovel used and buds given by clicking pits. Each day has a 24-hour clock.
/// The rules report what happens as events (<see cref="LevelSimulation.TakeEvents"/>); sounds,
/// messages and the story scenes follow them here.
/// Debug builds: Ctrl+1 … Ctrl+0 jump to day 1 … 10 on its expected opening field (also
/// <c>-- --day=N</c> on the command line); F3 draws every plant as the next art set.
/// </summary>
public partial class ChamberGame : Node
{
    private const string ConfigPath = "res://data/camera-levels.json";
    private static readonly double[] Speeds = { .5, 1, 2 };

    private LevelDemoConfig _config = null!;
    private LevelSimulation _game = null!;
    private ChamberView _view = null!;
    private FieldOverlay _overlay = null!;
    private CameraFrame _frame = null!;
    private SoundDirector _sound = null!;
    private StoryScene _story = null!;

    private Label _rec = null!, _cam = null!, _day = null!, _level = null!, _score = null!, _goal = null!, _points = null!, _hint = null!;
    private MeterBar _scoreBar = null!;
    private ClockFace _clock = null!;
    private int _seenHour;
    private Button _seeds = null!, _shovel = null!, _pause = null!, _speed = null!, _restart = null!, _journalTab = null!;
    private HBoxContainer _seedPicker = null!;
    private PanelContainer _journal = null!;
    private Label _journalText = null!;
    private Control _cardLayer = null!;
    private Control _result = null!;
    private Label _resultTitle = null!, _resultSummary = null!, _resultNote = null!;
    private Button _next = null!, _retry = null!;

    // Info cards (监控画面案 ⑤): pinned by a click, shown while hovered, or shown for lit plants
    // while time runs. _open keeps the order they appeared in; the last one is drawn on top.
    private readonly Dictionary<int, PlantCard> _cards = new();
    private readonly List<int> _open = new();
    private readonly List<int> _pinned = new();
    private readonly HashSet<int> _closedByHand = new();

    private bool _readyToStart, _paused, _sowing, _shoveling, _picking;
    private string _sowSpecies = SpeciesIds.Base;
    private int _givingFrom = -1;              // the sun flower whose bud is being given
    private bool _resultHeld;                  // a story scene runs before (or instead of) the result
    private bool _ended;                       // the last day was won: the end card
    private int _speedIndex = 1;
    private string _message = "";
    private double _messageTime;
    private Vector2 _beamCenter;
    private float _beamAngle;
    private bool _beamPlaced;
    private (int X, int Y) _seenLampCell;
    private readonly Dictionary<int, double> _hoverUntil = new();
    private double _uiSeconds;
    private int _hoveredCard = -1;
    private string _pickerStock = "";
    private Button _shop = null!;
    private HBoxContainer _shopRow = null!;
    private int _seenHover = -1;
    private readonly List<string> _eventLog = new();

    public LevelSimulation Simulation => _game;
    public ChamberView View => _view;
    private InterfaceSettings Ui => _config.Ui;
    private LevelDefinition[] Days => _config.Levels!;
    private int Selected => _pinned.Count > 0 ? _pinned[^1] : -1;
    private bool TimeRuns => _game.Status == LevelRunStatus.Playing && !_readyToStart && !_paused && !_story.Running;
    private bool Experiment => _game.Level.Phase == LevelPhases.Experiment;

    // ---- For scripted checks (tests/*.gd) ------------------------------------------------------

    public Vector2 CellScreen(int slot) => _view.Screen(_view.CellCenter(slot, -ChamberView.PitDepth));
    public void SetAutoCardsForTest(bool enabled) => _config = _config with { Interface = Ui with { AutoCardsForLitPlants = enabled } };
    public double ElapsedSeconds() => _game.ElapsedSeconds;
    public string ClockTextForTest() => _clock.Text;
    public string ClockBeatForTest() => _clock.LastBeat?.ToString() ?? "";
    public bool IsSlotLit(int slot) => _game.IsLit(slot);
    public int LampTargetSlot() => _game.LampTarget;
    public Vector2 LampPositionForTest() => new(_game.LampPosition.X, _game.LampPosition.Y);
    public void AdvanceForTest(double seconds) => _game.Advance(seconds);
    public int DayForTest() => _game.Level.Number;
    public void JumpToDayForTest(int day) => JumpToDay(day);
    public string StatusForTest() => _game.Status.ToString();
    public int PointsForTest() => _game.RewardPoints;
    public string[] EventLog() => _eventLog.ToArray();
    public string StoryCaptionForTest() => _story.Caption;
    public bool StoryRunningForTest() => _story.Running;
    public void SkipStoryForTest() { if (_story.Running) _story.Skip(); }
    public int StoryStepForTest() => _story.StepIndex;
    public int FogStateForTest() => _game.Pressures.SelectMany(p => p.Areas)
        .Select(a => a.Warning ? 1 : 2).DefaultIfEmpty(0).Max();
    public bool EndedForTest() => _ended;
    public Vector2 BeamHalfForTest() => _view.BeamHalf;
    public void DisplacedForTest(int slot, string species)
    {
        var events = (List<LevelEvent>)typeof(LevelSimulation)
            .GetField("_events", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(_game)!;
        events.Add(new LevelEvent(LevelEventKind.Displaced, slot, species));
        Refresh();
    }

    public void SetSeedCountForTest(string id, int count)
    {
        var store = (Dictionary<string, int>)typeof(LevelSimulation)
            .GetField("_seeds", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(_game)!;
        store[id] = count;
        Changed();
    }

    public void SetBudsForTest(int slot, int buds)
    {
        var plants = Field<LevelPlant?>("_slots");
        plants[slot] = plants[slot]! with { Buds = buds };
        Changed();
    }

    public int SeedCountForTest(string species) => _game.SeedCount(species);
    public bool PaneBrokenForTest(int pane) => _game.IsPaneBroken(pane);
    public string LightAtForTest(int slot) => _game.LightAt(slot).ToString();

    /// <summary>
    /// Tests only: put a plant of a given state in a slot without playing the rules. Reaches into
    /// the simulation by reflection so the rules code has no test back door. Stage -1 empties the slot.
    /// </summary>
    public void SetPlantForTest(int slot, int stage, double growth, double darkness, bool wilted, int seeds)
    {
        Field<LevelPlant?>("_slots")[slot] = stage < 0 ? null : new LevelPlant((GrowthStage)stage, growth, darkness, wilted, seeds, Day: _game.Level.Number);
        Field<LevelRemains?>("_remains")[slot] = null;
        Field<int>("_owner")[slot] = stage < 0 ? -1 : slot;
        Changed();
    }

    /// <summary>Tests only: leave remains of a plant of <paramref name="stage"/> in a slot.</summary>
    public void SetRemainsForTest(int slot, int stage)
    {
        Field<LevelPlant?>("_slots")[slot] = null;
        Field<LevelRemains?>("_remains")[slot] = new LevelRemains((GrowthStage)stage, _game.Level.Number);
        Field<int>("_owner")[slot] = slot;
        Changed();
    }

    /// <summary>Tests only: set the reward points.</summary>
    public void SetPointsForTest(int points) =>
        typeof(LevelSimulation).GetProperty(nameof(LevelSimulation.RewardPoints))!.SetValue(_game, points);

    private void Changed() =>
        typeof(LevelSimulation).GetMethod("Changed", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(_game, null);

    private T[] Field<T>(string name) => (T[])typeof(LevelSimulation)
        .GetField(name, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
        .GetValue(_game)!;

    /// <summary>Tests only: pin a card on a slot as a click would (-1 closes every pinned card).</summary>
    public void SelectForTest(int slot)
    {
        if (slot < 0) _pinned.Clear();
        else Pin(slot);
    }

    public int[] OpenCardSlots() => _open.ToArray();
    public bool HasRemainsForTest(int slot) => _game.Remains[slot] != null;
    public bool IsPitEmptyForTest(int slot) => _game.IsPitEmpty(slot);
    public int SeedsForTest() => _game.AvailableSeeds;
    public string[] SoundLog() => _sound.Log.ToArray();
    public void ClearSoundLogForTest() => _sound.ClearLog();
    public bool SoundExperimentForTest() => _sound.Experiment;
    public int SoundsPlayingForTest(string id) => _sound.Playing(Enum.Parse<Sfx>(id));
    public bool HasRemainsViewForTest(int slot) => _overlay.HasRemainsView(slot);
    public bool BarCelebratingForTest(int slot) => _overlay.BarAt(slot)?.CelebratingStage ?? false;
    public bool VineBarVisibleForTest(int slot) => _overlay.BarAt(slot)?.Visible == true;
    public bool HasBarForTest(int slot) => _overlay.BarAt(slot) != null;
    public Vector2 BarPositionForTest(int slot) => _overlay.BarAt(slot)?.Position ?? Vector2.Zero;

    // ---- Setup ----------------------------------------------------------------------------------

    public override void _Ready()
    {
        int? reloadDay = _cyanoReloadDay;
        _cyanoReloadDay = null;
        if (!reloadDay.HasValue) CyanoLook.On = OS.GetCmdlineUserArgs().Contains("--cyano");
        _config = LevelDemoConfig.Load(ConfigPath);
        _game = new LevelSimulation(_config.Rules, Days[0], _config.GridSize, _config.Campaign);
        PlantStatusBar.NearWiltDarkness = Ui.NearWiltDarkness;

        _sound = new SoundDirector { Name = "Sound" };
        AddChild(_sound);
        _sound.SetLoopVolume(Sfx.A3, (float)Ui.RoomLoopDb);

        _view = new ChamberView { Name = "Chamber" };
        AddChild(_view);
        _view.Build(_config.GridSize);

        var field = new CanvasLayer { Name = "Field", Layer = 1 };
        AddChild(field);
        _overlay = new FieldOverlay { Name = "Overlay" };
        field.AddChild(_overlay);
        _overlay.Setup(_view, ChamberStyle.Serif);
        _overlay.Species = Ui.PlantSpecies is { Length: > 0 } art && PlantCatalog.Has(art) ? art : null;
        _overlay.SlotPressed += PressSlot;

        _paper = new ColorRect
        {
            Name = "CyanoPaper", MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false,
            Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/cyano_paper.gdshader") }
        };
        _paper.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        ((ShaderMaterial)_paper.Material).SetShaderParameter("grain", CyanoLook.Grain);
        field.AddChild(_paper);

        var hud = new CanvasLayer { Name = "Hud", Layer = 2 };
        AddChild(hud);
        var root = new Control { Name = "Root", MouseFilter = Control.MouseFilterEnum.Ignore };
        root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        hud.AddChild(root);
        BuildHud(root);
        _story = new StoryScene();
        root.AddChild(_story);
        ResetInterface();
        _sound.SetStage(SoundDirector.StageOf(_game.Level.Number));

        if (reloadDay is { } resumedDay)
        {
            JumpToDay(resumedDay);
            return;
        }
        foreach (var arg in OS.GetCmdlineUserArgs())
            if (arg.StartsWith("--day=") && int.TryParse(arg[6..], out int day)) JumpToDay(day);
    }

    private ColorRect _paper = null!;
    private static int? _cyanoReloadDay;

    /// <summary>Art-direction trial: the cyanotype look (debug key F4, or <c>-- --cyano</c>).</summary>
    public void SetCyano(bool on)
    {
        if (CyanoLook.On == on || _cyanoReloadDay.HasValue) return;
        _cyanoReloadDay = _game.Level.Number;
        CyanoLook.On = on;
        var error = GetTree().ReloadCurrentScene();
        if (error == Error.Ok) return;
        _cyanoReloadDay = null;
        CyanoLook.On = !on;
        GD.PushError($"Could not reload the chamber: {error}");
    }

    private void BuildHud(Control root)
    {
        _frame = new CameraFrame { Name = "Frame" };
        root.AddChild(_frame);
        Vector2 size = GetViewport().GetVisibleRect().Size;
        float right = size.X - 40;

        _cam = Add(root, ChamberStyle.Text("Cam", "CAM 02", 14, ChamberStyle.Muted, ChamberStyle.Mono), 40, 18, 80, 22);
        _rec = Add(root, ChamberStyle.Text("Rec", "● REC", 16, ChamberStyle.Cream with { A = .8f }, ChamberStyle.Mono), 40, 18, 90, 22);
        _day = Add(root, ChamberStyle.Text("Day", "", 14, ChamberStyle.Muted, ChamberStyle.Mono), right - 220, 18, 220, 22);
        _day.HorizontalAlignment = HorizontalAlignment.Right;
        _level = Add(root, ChamberStyle.Text("Level", "", 32, ChamberStyle.Cream), 40, 44, 150, 48);
        _clock = Add(root, new ClockFace(), 212, 42, 172, 52);
        _score = Add(root, ChamberStyle.Text("Score", "", 28, ChamberStyle.Cream), right - 420, 42, 420, 44);
        _scoreBar = Add(root, new MeterBar { Name = "ScoreBar" }, right - 320, 88, 320, 7);
        _goal = Add(root, ChamberStyle.Text("Goal", "", 16, ChamberStyle.Cream with { A = .85f }), right - 420, 98, 420, 22);
        _goal.HorizontalAlignment = HorizontalAlignment.Right;
        _points = Add(root, ChamberStyle.Text("Points", "", 15, ChamberStyle.Muted), right - 420, 120, 420, 22);
        _points.HorizontalAlignment = HorizontalAlignment.Right;

        _journalTab = Add(root, ChamberStyle.Button("JournalTab", "实\n验\n日\n志\n›", 18), 0, 290, 38, 150);
        _journalTab.Pressed += () => { _journal.Visible = !_journal.Visible; _sound.Play(Sfx.F2); Refresh(); };
        _journal = Add(root, new PanelContainer { Name = "Journal", Visible = false }, 46, 230, 340, 260);
        _journal.AddThemeStyleboxOverride("panel", ChamberStyle.Box(ChamberStyle.Panel, ChamberStyle.Gold));
        _journalText = ChamberStyle.Text("JournalText", "", 17, ChamberStyle.Cream);
        _journalText.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _journal.AddChild(_journalText);

        _seeds = Add(root, ChamberStyle.Button("Seeds", "", 20), 40, size.Y - 74, 190, 42);
        _seeds.AddThemeConstantOverride("icon_max_width", 26);
        _seeds.Pressed += PressSeeds;
        _seedPicker = Add(root, new HBoxContainer { Name = "SeedPicker", Visible = false }, 40, size.Y - 124, 700, 42);
        _seedPicker.AddThemeConstantOverride("separation", 8);
        // The shovel: same use as the seeds (click it, then click a pit). Placement not designed yet.
        _shovel = Add(root, ChamberStyle.Button("Shovel", "", 20), 242, size.Y - 74, 150, 42);
        _shovel.Pressed += () =>
        {
            _shoveling = !_shoveling;
            _sowing = _picking = false;
            _givingFrom = -1;
            _messageTime = 0;
            _sound.Play(Sfx.D7);
            Refresh();
        };
        _shop = Add(root, ChamberStyle.Button("Shop", "商店", 20), 404, size.Y - 74, 82, 42);
        _shopRow = Add(root, new HBoxContainer { Name = "ShopRow", Visible = false }, 40, size.Y - 124, 0, 42);
        _shop.Pressed += () =>
        {
            _sowing = _picking = _shoveling = false;
            _givingFrom = -1;
            _shopRow.Visible = !_shopRow.Visible;
            Refresh();
        };
        foreach (var (id, price) in _game.Campaign.Shop)
        {
            string name = PlantInfo.Name(_game, id);
            var buy = ChamberStyle.Button($"Buy_{id}", $"{name} · {price} 点", 18);
            buy.Icon = PlantCatalog.Get(PlantInfo.ArtOf(_game, id)).Icon;
            buy.AddThemeConstantOverride("icon_max_width", 24);
            buy.Pressed += () =>
            {
                if (_game.TryBuySeed(id))
                {
                    Notify($"买到 1 颗{name}种子");
                    _sound.Play(Sfx.D6);
                }
                else if (_game.RewardPoints < price) Refuse($"奖励点不够，还差 {price - _game.RewardPoints} 点");
                Refresh();
            };
            _shopRow.AddChild(buy);
        }
        _restart = Add(root, ChamberStyle.Button("Restart", "重来"), right - 82, size.Y - 74, 82, 42);
        _speed = Add(root, ChamberStyle.Button("Speed", ""), right - 176, size.Y - 74, 82, 42);
        _pause = Add(root, ChamberStyle.Button("Pause", ""), right - 270, size.Y - 74, 82, 42);
        _pause.Pressed += ToggleClock;
        _speed.Pressed += ChangeSpeed;
        _restart.Pressed += Restart;
        _hint = Add(root, ChamberStyle.Text("Hint", "", 17, ChamberStyle.Cream with { A = .82f }), size.X * .5f - 320, size.Y - 54, 640, 26);
        _hint.HorizontalAlignment = HorizontalAlignment.Center;

        _cardLayer = Add(root, new Control { Name = "Cards", MouseFilter = Control.MouseFilterEnum.Ignore }, 0, 0, size.X, size.Y);
        BuildResult(root, size);
    }

    private void BuildResult(Control root, Vector2 size)
    {
        _result = Add(root, new Control { Name = "Result", Visible = false, MouseFilter = Control.MouseFilterEnum.Stop }, 0, 0, size.X, size.Y);
        var dim = new ColorRect { Color = ChamberStyle.Shade(new Color(0, 0, 0, .45f)), MouseFilter = Control.MouseFilterEnum.Ignore };
        dim.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _result.AddChild(dim);
        var card = Add(_result, new PanelContainer { Name = "ResultCard" }, size.X * .5f - 300, size.Y * .5f - 110, 600, 220);
        var style = ChamberStyle.Box(CyanoLook.On ? ChamberStyle.Panel : new Color(.03f, .04f, .06f, .9f), ChamberStyle.Gold);
        style.ContentMarginTop = style.ContentMarginBottom = 22;
        card.AddThemeStyleboxOverride("panel", style);
        var box = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        box.AddThemeConstantOverride("separation", 12);
        card.AddChild(box);
        _resultTitle = ChamberStyle.Text("ResultTitle", "", 36, ChamberStyle.Cream);
        _resultSummary = ChamberStyle.Text("Summary", "", 22, ChamberStyle.Cream);
        _resultNote = ChamberStyle.Text("ResultNote", "", 17, ChamberStyle.Muted);
        foreach (var l in new[] { _resultTitle, _resultSummary, _resultNote })
        {
            l.HorizontalAlignment = HorizontalAlignment.Center;
            box.AddChild(l);
        }
        var buttons = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        buttons.AddThemeConstantOverride("separation", 28);
        box.AddChild(buttons);
        _next = ChamberStyle.Button("Next", "", 21, primary: true);
        _retry = ChamberStyle.Button("Retry", "重开这一天", 21);
        _next.CustomMinimumSize = _retry.CustomMinimumSize = new Vector2(180, 46);
        buttons.AddChild(_next);
        buttons.AddChild(_retry);
        _next.Pressed += NextDay;
        _retry.Pressed += Restart;
    }

    private static T Add<T>(Control parent, T control, float x, float y, float w, float h) where T : Control
    {
        parent.AddChild(control);
        ChamberStyle.Place(control, x, y, w, h);
        return control;
    }

    public override void _Process(double delta)
    {
        if (TimeRuns)
            _game.Advance(delta * Speeds[_speedIndex]);
        _uiSeconds += delta;
        _messageTime -= delta;
        UpdateBeam((float)delta);
        Refresh();
    }

    private void UpdateBeam(float delta)
    {
        int n = _game.GridSize;
        var (dx, dy) = FieldOverlay.Step(_game.Direction);
        float reach = (_game.Level.LightRange - 1) * .5f;
        var pos = _game.LampPosition;
        var target = new Vector2(pos.X + dx * reach - (n - 1) * .5f, pos.Y + dy * reach - (n - 1) * .5f);
        float angle = Mathf.Atan2(dy, dx);
        if (!_beamPlaced)
        {
            _beamCenter = target;
            _beamAngle = angle;
            _beamPlaced = true;
        }
        float k = 1 - Mathf.Exp(-16 * delta);
        _beamCenter = _beamCenter.Lerp(target, k);
        _beamAngle = Mathf.LerpAngle(_beamAngle, angle, k);
        var (major, minor) = LevelSimulation.BeamAxes(_game.Direction, _game.Level.LightRange);
        _view.SetBeam(_beamCenter, _beamAngle, new Vector2((float)major, (float)minor));
    }

    private void ResetInterface()
    {
        _story.Cancel();
        _view.RestoreCamera();
        _ended = false;
        _shopRow.Visible = false;
        _sound.SetLoop(Sfx.L5, false);
        _overlay.ResetPlants();
        _clock.Calm();
        _seenHour = 0;
        CloseAllCards();
        _message = "";
        _messageTime = 0;
        _readyToStart = true;
        _paused = false;
        _sowing = _shoveling = _picking = false;
        _givingFrom = -1;
        _resultHeld = false;
        _speedIndex = 1;
        _journal.Visible = false;
        _beamPlaced = false;
        UpdateBeam(0);
        _sound.SetPaused(false);
        _sound.SetLoop(Sfx.G2, false);
        _sound.Experiment = Experiment;
        // 音效案 A3: the plant-scale room from day 7 (very quiet); stopped by L5 at the ending.
        _sound.SetLoop(Sfx.A3, !Experiment);
        _seenLampCell = LampCell();
        _overlay.ShowPanes = !Experiment;
        if (CyanoLook.On)
        {
            _view.SetBlueprintStage(Experiment);
            ((ShaderMaterial)_paper.Material).SetShaderParameter("washed_stage", !Experiment);
        }
        _paper.Visible = CyanoLook.On;
        // K1: the day's target pane lights up as the day opens (第 7～9 天).
        _overlay.TargetPane = _game.Level.Goal.All.FirstOrDefault(c => c.Type == Conditions.BreakPane)?.Pane ?? 0;
        if (_overlay.TargetPane > 0) _sound.Play(Sfx.K1);
        Refresh();
    }

    private void Restart()
    {
        if (_ended) { JumpToDay(1, fresh: true); return; }
        _game.RestartCurrent();
        ResetInterface();
        _sound.Resume();   // the music keeps its place; after a result it comes back up
        _sound.Play(Experiment ? Sfx.E7 : Sfx.E7b);   // 录像带倒回 / 一阵风把场面吹回原样
    }

    private void NextDay()
    {
        int day = _game.Level.Number;
        if (day >= Days.Length || !_game.TryStartNext(Days[day])) return;
        ResetInterface();
        _sound.Resume();
        _sound.SetStage(SoundDirector.StageOf(_game.Level.Number));
    }

    /// <summary>
    /// Debug (跳到第 N 天): start a day on its expected opening field (data/days.json "opening").
    /// <paramref name="fresh"/> starts a whole new run from that day (the end card's restart).
    /// </summary>
    public void JumpToDay(int number, bool fresh = false)
    {
        if (number < 1 || number > Days.Length) return;
        if (fresh) _game = new LevelSimulation(_config.Rules, Days[number - 1], _config.GridSize, _config.Campaign);
        _game.TakeEvents();
        _game.StartDay(Days[number - 1]);
        ResetInterface();
        _sound.Resume();
        _sound.SetStage(SoundDirector.StageOf(number));
        if (_messageTime <= 0) Notify($"跳到第 {number} 天");
    }

    private void ToggleClock()
    {
        if (_readyToStart)
        {
            _readyToStart = false;
            _clock.Play(ClockFace.Beat.Start);
            if (Experiment) _sound.Play(Sfx.E1);   // the recording's beep (阶段一)
        }
        else if (!_game.Level.CanPause)
        {
            Refuse("从这一天起不能暂停。");
            return;
        }
        else
        {
            _paused = !_paused;
            _sound.Play(Sfx.E2);
            _sound.SetPaused(_paused);
            // 监控画面案 ⑤: pausing closes every info card.
            if (_paused)
            {
                _givingFrom = -1;
                CloseAllCards();
            }
        }
        _messageTime = 0;
        Refresh();
    }

    /// <summary>Draw the field as the next art set in art/plants/plants.json (debug key F3).</summary>
    public void CycleSpecies()
    {
        var ids = PlantCatalog.Ids;
        int next = _overlay.Species == null ? 0 : (ids.ToList().IndexOf(_overlay.Species) + 1) % (ids.Count + 1);
        SetSpeciesForTest(next < ids.Count ? ids[next] : null);
        Notify(_overlay.Species == null ? "植物按各自种类显示" : $"植物显示为　{PlantCatalog.Get(_overlay.Species).Name}");
    }

    public void SetSpeciesForTest(string? id)
    {
        _overlay.Species = id;
        Refresh();
    }

    private void ChangeSpeed()
    {
        _speedIndex = (_speedIndex + 1) % Speeds.Length;
        _sound.Play(Sfx.E3);
        // 监控画面案 ⑤ setting: changing speed closes the cards, except those of lit plants.
        if (Ui.CloseCardsOnSpeedChange)
        {
            _hoverUntil.Clear();
            _pinned.RemoveAll(slot => !PlantLit(slot));
            _closedByHand.Clear();
        }
        Refresh();
    }

    public override void _UnhandledKeyInput(InputEvent input)
    {
        if (input is not InputEventKey { Pressed: true, Echo: false } key) return;
        Key control = key.PhysicalKeycode == Key.None ? key.Keycode : key.PhysicalKeycode;
        if (OS.IsDebugBuild())
        {
            // F3 draws every plant as the next art set; Ctrl+1 … Ctrl+0 jump to a day.
            if (control == Key.F3) { CycleSpecies(); return; }
            if (control == Key.F4) { SetCyano(!CyanoLook.On); return; }
            if (key.CtrlPressed && control is >= Key.Key0 and <= Key.Key9)
            {
                JumpToDay(control == Key.Key0 ? 10 : (int)(control - Key.Key0));
                GetViewport().SetInputAsHandled();
                return;
            }
        }
        if (_story.Running)
        {
            // 转折: the lamp has stopped; Q/E only make the stuck sound.
            if (control is Key.Q or Key.E) _sound.Play(Sfx.B3h);
            return;
        }
        if (_game.Status != LevelRunStatus.Playing || _paused) return;
        if (control is Key.Q or Key.E)
        {
            if (_game.TryRotateLamp(control == Key.E ? 1 : -1)) _sound.Play(Sfx.B2);
            else if (_game.Level.LampControl)
            {
                Notify("卡住了", Ui.StuckMessageSeconds);
                _sound.Play(Sfx.B3);
            }
        }
        else
        {
            var (x, y) = control switch
            {
                Key.W => (0, -1),
                Key.A => (-1, 0),
                Key.S => (0, 1),
                Key.D => (1, 0),
                _ => (0, 0)
            };
            if (x == 0 && y == 0) return;
            // Two keys at once (W+D, or D pressed while W is held) make one diagonal step;
            // the rules then slide the light straight to the diagonal cell (光照案, 斜向移动).
            if (x == 0) x = Held(Key.D) - Held(Key.A);
            else y = Held(Key.S) - Held(Key.W);
            int n = _game.GridSize;
            int column = Math.Clamp(_game.LampTarget % n + x, 0, n - 1);
            int row = Math.Clamp(_game.LampTarget / n + y, 0, n - 1);
            int target = _game.ClampLampTarget(row * n + column);
            // Into the edge: the target comes back to where it is (a diagonal with one free axis still moves).
            if (target == _game.LampTarget && _game.Level.LampControl)
            {
                Notify("卡住了", Ui.StuckMessageSeconds);
                _sound.Play(Sfx.B3);
            }
            else _game.TryMoveLamp(target);
        }
        GetViewport().SetInputAsHandled();
    }

    private static int Held(Key key) => Input.IsPhysicalKeyPressed(key) ? 1 : 0;

    // ---- Seeds ----------------------------------------------------------------------------------

    /// <summary>
    /// Seeds the player can sow now. From day 7 there is no seed store (关卡具体数值): only the seeds
    /// the day itself hands out (菩提藤) can be sown; what mothers still make is not offered.
    /// </summary>
    private List<string> SeedKinds() =>
        _game.Campaign.Species.Select(s => s.Id)
            .Where(_game.CanSow).ToList();

    private int SowableSeeds => SeedKinds().Sum(_game.SeedCount);

    /// <summary>One kind of seed: the button arms it. Several: the button opens a row to pick one.</summary>
    private void PressSeeds()
    {
        _shopRow.Visible = false;
        var kinds = SeedKinds();
        _shoveling = false;
        _givingFrom = -1;
        _messageTime = 0;
        if (kinds.Count > 1 && !_sowing)
        {
            _picking = !_picking;
            _sound.Play(_picking ? Sfx.F1 : Sfx.F3);   // opening the seed row; D1 waits for the choice
        }
        else
        {
            _sound.Play(Sfx.D1);
            _picking = false;
            _sowing = !_sowing;
            if (_sowing && kinds.Count > 0 && !kinds.Contains(_sowSpecies)) _sowSpecies = kinds[0];
        }
        Refresh();
    }

    private void BuildPicker(List<string> kinds)
    {
        foreach (var child in _seedPicker.GetChildren())
        {
            _seedPicker.RemoveChild(child);
            child.QueueFree();
        }
        foreach (var id in kinds)
        {
            var b = ChamberStyle.Button($"Pick_{id}", $"{PlantInfo.Name(_game, id)} ×{_game.SeedCount(id)}", 18);
            b.Icon = PlantCatalog.Get(PlantInfo.ArtOf(_game, id)).Icon;
            b.AddThemeConstantOverride("icon_max_width", 24);
            b.Pressed += () =>
            {
                _sowSpecies = id;
                _sowing = true;
                _picking = false;
                _sound.Play(Sfx.D1);
                Refresh();
            };
            _seedPicker.AddChild(b);
        }
    }

    /// <summary>Tests only: arm the seeds of a species as the picker would.</summary>
    public void PickSeedsForTest(string species)
    {
        _sowSpecies = species;
        _sowing = true;
        _picking = false;
        Refresh();
    }

    // ---- Pits -----------------------------------------------------------------------------------

    private void PressSlot(int cell)
    {
        if (_game.Status != LevelRunStatus.Playing || _story.Running) return;
        int anchor = _game.AnchorOf(cell);
        int slot = anchor >= 0 ? anchor : cell;
        if (_givingFrom >= 0)
        {
            GiveBud(slot);
            Refresh();
            return;
        }
        if (_shoveling)
        {
            Shovel(cell);
            Refresh();
            return;
        }
        bool onColumn = _game.Slots[slot] is { Column: true } && _game.Campaign.Get(_sowSpecies).OnColumn;
        if (_sowing && _game.IsReserved(cell) && !onColumn)
        {
            Refuse("保留格：这里不能播种");
            Refresh();
            return;
        }
        if (_game.IsPitEmpty(cell) || (_sowing && onColumn))
        {
            bool sown = false;
            if (_paused) Refuse("已暂停。点「继续」后可以播种。");
            else if (!_sowing) Refuse("先点左下角的种子，再点要播种的空坑。");
            else if (_game.TryPlant(cell, _sowSpecies))
            {
                sown = true;
                if (_readyToStart)
                {
                    if (Experiment) _sound.Play(Sfx.E1);
                    _clock.Play(ClockFace.Beat.Start);
                }
                _readyToStart = false;
                _sowing = _game.SeedCount(_sowSpecies) > 0;
                Notify($"已在 {Plot(cell)} 种下{PlantInfo.Name(_game, _sowSpecies)}。");
            }
            else Refuse(_game.SeedCount(_sowSpecies) == 0 ? "没有可用种子。"
                : _game.Campaign.Get(_sowSpecies).OnColumn ? "只能种在竹柱根部。" : "这里放不下。");
            // Sowing does not open a card each time; clicking a pit otherwise does.
            if (!sown && !_game.IsPitEmpty(cell)) Pin(slot);
            else if (!sown) Pin(cell);
        }
        else
        {
            if (_game.Remains[slot] != null && _sowing) Refuse("残骸还在，先用铲子铲掉。");
            else
            {
                _sowing = false;
                _messageTime = 0;
            }
            Pin(slot);
        }
        Refresh();
    }

    private void Shovel(int cell)
    {
        if (_paused) Refuse("已暂停。点「继续」后可以用铲子。");
        else if (_game.IsPitEmpty(cell)) Refuse("这里没有可铲的东西。");
        else if (_game.Slots[_game.AnchorOf(cell)] is { Column: true }) Refuse("竹柱铲不动。");
        else if (_game.TryShovel(cell))
        {
            Notify($"已铲除 {Plot(cell)}。");
            _shoveling = _game.RewardPoints >= _game.Rules.ShovelCost;
        }
        else Refuse($"奖励点不够，铲子要 {_game.Rules.ShovelCost} 点。");
    }

    private void Harvest(int slot)
    {
        if (_paused) Refuse("已暂停。点「继续」后可以收割。");
        else if (_game.TryHarvest(slot)) { }
        Refresh();
    }

    /// <summary>The card's bud button: the next pit clicked receives the bud.</summary>
    private void StartGiving(int sun)
    {
        if (_paused) { Refuse("已暂停。点「继续」后可以送出花苞。"); return; }
        _givingFrom = sun;
        _sowing = _shoveling = _picking = false;
        _sound.Play(Sfx.J2);
        Notify("点一株植物，把花苞送给它（不限距离）");
        Refresh();
    }

    private void GiveBud(int target)
    {
        int from = _givingFrom;
        _givingFrom = -1;
        if (target == from) { _messageTime = 0; return; }
        if (!_game.TryGiveBud(from, target)) Refuse("花苞只能送给植物。");
    }

    /// <summary>Tests only: give a bud from one slot to another, as the card button and a click would.</summary>
    public bool GiveBudForTest(int from, int to) => _game.TryGiveBud(from, to);

    private void Refuse(string message)
    {
        Notify(message);
        _sound.Play(Sfx.D4);
    }

    private void Notify(string message, double? seconds = null)
    {
        _message = message;
        _messageTime = seconds ?? Ui.MessageSeconds;
    }

    private string Plot(int slot) => $"{(char)('A' + slot % _game.GridSize)}{slot / _game.GridSize + 1}";

    // ---- Info cards -------------------------------------------------------------------------

    /// <summary>A click keeps the card open (on top) until it is closed, time speed changes, or pause.</summary>
    private void Pin(int slot)
    {
        bool shown = _open.Contains(slot);
        _pinned.Remove(slot);
        _pinned.Add(slot);
        _closedByHand.Remove(slot);
        _open.Remove(slot);
        _open.Add(slot);
        if (!shown) _sound.Play(Sfx.F1);
    }

    private void CloseCard(int slot)
    {
        _pinned.Remove(slot);
        _closedByHand.Add(slot);
        _sound.Play(Sfx.F3);
        Refresh();
    }

    private bool PlantLit(int slot) => _game.CellsOf(slot).Any(_game.IsLit);

    private void CloseAllCards()
    {
        _hoveredCard = -1;
        _hoverUntil.Clear();
        _pinned.Clear();
        _closedByHand.Clear();
    }

    /// <summary>Which pits show a card now, by the rules of 监控画面案 ⑤.</summary>
    private HashSet<int> WantedCards()
    {
        var wanted = new HashSet<int>();
        if (_game.Status != LevelRunStatus.Playing || _story.Running) return wanted;   // hidden at the result
        wanted.UnionWith(_pinned.Where(s => !_game.IsPitEmpty(s) || _game.AnchorOf(s) < 0));
        Node? control = GetViewport().GuiGetHoveredControl();
        while (control != null && control is not PlantCard) control = control.GetParent();
        _hoveredCard = control is PlantCard card && card.GetParent() == _cardLayer ? card.Slot : -1;
        int hover = _overlay.Hover >= 0 && _game.AnchorOf(_overlay.Hover) >= 0 ? _game.AnchorOf(_overlay.Hover) : -1;
        foreach (int slot in new[] { hover, _hoveredCard })
            if (slot >= 0 && !_closedByHand.Contains(slot))
                _hoverUntil[slot] = _uiSeconds + Ui.CardHoverGraceSeconds;
        foreach (var (slot, until) in _hoverUntil.ToArray())
        {
            if (until < _uiSeconds || _closedByHand.Contains(slot) || _game.AnchorOf(slot) != slot)
                _hoverUntil.Remove(slot);
            else wanted.Add(slot);
        }
        if (_hoveredCard >= 0 && !_closedByHand.Contains(_hoveredCard)) wanted.Add(_hoveredCard);
        if (Ui.AutoCardsForLitPlants && TimeRuns)
            for (int slot = 0; slot < _game.SlotCount; slot++)
                if (_game.Slots[slot] is { Column: false } && PlantLit(slot) && !_closedByHand.Contains(slot)) wanted.Add(slot);
        // A card closed by hand may come back once the plant has left the light and the mouse.
        _closedByHand.RemoveWhere(slot => !PlantLit(slot) && slot != hover);
        return wanted;
    }

    private void RefreshCards()
    {
        var wanted = WantedCards();
        _open.RemoveAll(slot => !wanted.Contains(slot));
        foreach (int slot in wanted.OrderBy(s => s))
            if (!_open.Contains(slot)) _open.Add(slot);
        foreach (int slot in _cards.Keys.Where(s => !_open.Contains(s)).ToList())
        {
            var removed = _cards[slot];
            _cardLayer.RemoveChild(removed);
            removed.QueueFree();
            _cards.Remove(slot);
        }

        _frame.Leaders.Clear();
        _placed.Clear();
        Vector2 screen = GetViewport().GetVisibleRect().Size;
        bool canAct = _game.Status == LevelRunStatus.Playing;
        for (int i = 0; i < _open.Count; i++)
        {
            int slot = _open[i];
            if (!_cards.TryGetValue(slot, out var card))
            {
                card = new PlantCard(slot);
                card.CloseRequested += CloseCard;
                card.HarvestRequested += Harvest;
                card.BudRequested += StartGiving;
                _cards[slot] = card;
                _cardLayer.AddChild(card);
            }
            _cardLayer.MoveChild(card, i);   // later cards on top
            card.Fill(_game, Plot(slot), canAct);
            Place(card, slot, screen);
        }
    }

    /// <summary>Card beside its pit, left if it fits, else right; leader line to the plant.</summary>
    private void Place(PlantCard card, int slot, Vector2 screen)
    {
        Vector2 cardSize = card.GetCombinedMinimumSize();
        cardSize.X = PlantCard.Width;
        Vector2 anchor = _overlay.PlantAnchor(slot);
        var outline = _view.PitOutline(slot);
        float pitLeft = Mathf.Min(outline[0].X, outline[3].X), pitRight = Mathf.Max(outline[1].X, outline[2].X);
        float top = 140, bottom = screen.Y - 96 - cardSize.Y;
        float y0 = Mathf.Clamp(anchor.Y - cardSize.Y * .5f, top, bottom);
        float leftX = pitLeft - 40 - cardSize.X, rightX = pitRight + 40;
        var sides = new List<(float X, bool Left)>();
        if (leftX >= 52) sides.Add((leftX, true));
        if (rightX + cardSize.X <= screen.X - 40) sides.Add((rightX, false));
        if (sides.Count == 0) sides.Add((52, false));

        // Older cards keep their place; this one takes the nearest free spot beside its pit
        // (left first, then right). If nothing is free it overlaps, newest on top.
        (float X, float Y, bool Left)? best = null;
        float bestCost = float.MaxValue;
        foreach (var (x, isLeft) in sides)
        {
            var ys = new List<float> { y0 };
            foreach (var r in _placed) { ys.Add(r.End.Y + 6); ys.Add(r.Position.Y - cardSize.Y - 6); }
            foreach (float y in ys)
            {
                if (y < top - .5f || y > bottom + .5f) continue;
                var rect = new Rect2(x, y, cardSize.X, cardSize.Y);
                if (_placed.Any(r => r.Intersects(rect))) continue;
                float cost = Mathf.Abs(y - y0) + (isLeft == sides[0].Left ? 0 : 60);
                if (cost < bestCost) { bestCost = cost; best = (x, y, isLeft); }
            }
        }
        var (cx, cy, left) = best ?? (sides[0].X, y0, sides[0].Left);
        if (_hoveredCard != slot) card.Position = new Vector2(cx, cy);
        cx = card.Position.X;
        cy = card.Position.Y;
        card.Size = cardSize;
        _placed.Add(new Rect2(card.Position, cardSize));
        _frame.Leaders.Add((new Vector2(left ? cx + cardSize.X : cx, cy + cardSize.Y * .45f), anchor));
    }

    private readonly List<Rect2> _placed = new();

    // ---- Refresh ----------------------------------------------------------------------------

    private void Refresh()
    {
        TakeEvents();
        bool over = _game.Status != LevelRunStatus.Playing;
        var level = _game.Level;
        int number = level.Number;
        bool revealed = number >= 3;
        _cam.Visible = _day.Visible = revealed;
        _rec.Position = new Vector2(revealed ? 112 : 40, 18);
        _rec.Modulate = new Color(1, 1, 1, Time.GetTicksMsec() / 600 % 2 == 0 || over ? 1 : .35f);
        if (revealed)
        {
            int clock = (int)_game.ElapsedSeconds + 42 * 60;
            _day.Text = $"DAY {number:000}   {clock / 3600:00}:{clock / 60 % 60:00}:{clock % 60:00}";
        }
        _level.Text = $"第 {number} 天";
        RefreshClock();
        RefreshGoal();

        var kinds = SeedKinds();
        string seedName = kinds.Count > 1 ? "种子" : kinds.Count == 1 && kinds[0] != SpeciesIds.Base ? PlantInfo.Name(_game, kinds[0]) : "种子";
        _seeds.Text = _sowing
            ? $"已选  {PlantInfo.Name(_game, _sowSpecies)} ×{_game.SeedCount(_sowSpecies)}"
            : $"{seedName} ×{SowableSeeds}{(kinds.Count > 1 ? " ▴" : "")}";
        _seeds.Icon = PlantCatalog.Get(_overlay.Species ?? PlantInfo.ArtOf(_game, _sowing ? _sowSpecies : kinds.FirstOrDefault() ?? SpeciesIds.Base)).Icon;
        _seeds.Disabled = over || _paused || SowableSeeds == 0;
        _seeds.Visible = Experiment || SowableSeeds > 0;
        _seeds.AddThemeStyleboxOverride("normal", ChamberStyle.Box(ChamberStyle.Panel, _sowing ? ChamberStyle.Cream : ChamberStyle.Gold, _sowing ? 2 : 1));
        if (_seeds.Disabled) _sowing = _picking = false;
        _seedPicker.Visible = _picking;
        if (_picking)
        {
            var stock = string.Join(",", kinds.Select(id => $"{id}:{_game.SeedCount(id)}"));
            if (stock != _pickerStock) BuildPicker(kinds);
            _pickerStock = stock;
        }
        _shop.Visible = Experiment;
        _shop.Disabled = over || _paused;
        if (!Experiment || over || _paused || _sowing) _shopRow.Visible = false;
        if (_shopRow.Visible)
            foreach (var (id, price) in _game.Campaign.Shop)
                _shopRow.GetNode<Button>($"Buy_{id}").Modulate = _game.RewardPoints >= price ? Colors.White
                    : CyanoLook.On ? Colors.White with { A = .55f } : Colors.Gray;
        _shovel.Text = _shoveling ? "已选  铲子" : _game.Rules.ShovelCost > 0 ? $"铲子 · {_game.Rules.ShovelCost} 点" : "铲子";
        _shovel.Disabled = over || _paused || _game.RewardPoints < _game.Rules.ShovelCost;
        _shovel.Visible = Experiment;
        _shovel.AddThemeStyleboxOverride("normal", ChamberStyle.Box(ChamberStyle.Panel, _shoveling ? ChamberStyle.Warn : ChamberStyle.Gold, _shoveling ? 2 : 1));
        if (_shovel.Disabled) _shoveling = false;
        _pause.Text = _readyToStart ? "开始" : _paused ? "继续" : "暂停";
        _pause.Disabled = over || (!_readyToStart && !level.CanPause);
        _speed.Disabled = over;
        _speed.Text = $"{Speeds[_speedIndex]:0.#}×";
        _points.Text = Experiment || _game.RewardPoints > 0 ? $"奖励点 {_game.RewardPoints}" : "";
        _journalText.Text = JournalText();

        _overlay.Sowing = _sowing && !_paused && !over;
        _overlay.SowSpecies = _sowSpecies;
        _overlay.Shoveling = _shoveling && !_paused && !over;
        _overlay.Giving = _givingFrom >= 0 && !over;
        RefreshCards();
        _overlay.Marked.Clear();
        _overlay.Marked.UnionWith(_open);
        _overlay.Selected = Selected;
        _overlay.Render(_game);
        RefreshHint(over);
        RefreshResult(over && !_clock.Flashing && !_resultHeld && !_story.Running);   // 24:00 flashes twice first
        PlaySounds();
        _frame.QueueRedraw();
    }

    /// <summary>The top right: vitality against its target, or the day's other goal and how far it is.</summary>
    private void RefreshGoal()
    {
        var goal = _game.Level.Goal.All;
        var vitality = goal.FirstOrDefault(c => c.Type == Conditions.Vitality);
        var other = goal.Where(c => c.Type != Conditions.Vitality).ToList();
        _score.HorizontalAlignment = HorizontalAlignment.Right;
        if (vitality != null)
        {
            _score.Text = $"生机  {_game.Vitality:0.#} / {vitality.Min:0.#}";
            _scoreBar.Value = (float)(_game.Vitality / (vitality.Min * 1.2));
            _scoreBar.Mark = 1 / 1.2f;
        }
        else
        {
            _score.Text = other.Count > 0 ? Progress(other[0]) : $"生机  {_game.Vitality:0.#}";
            _scoreBar.Value = other.Count > 0 ? (float)ProgressShare(other[0]) : 0;
            _scoreBar.Mark = 1;
        }
        _scoreBar.QueueRedraw();
        _goal.Text = string.Join("　", (vitality != null ? other : other.Skip(1)).Select(Progress)) +
            (vitality == null ? $"{(other.Count > 1 ? "　" : "")}生机 {_game.Vitality:0.#}" : "");
    }

    private string Progress(ConditionDefinition c) => c.Type switch
    {
        Conditions.BambooNodes => $"{PlantInfo.Name(_game, c.Species ?? SpeciesIds.Bamboo)} {_game.MostNodes(c.Species ?? SpeciesIds.Bamboo)} / {c.Min:0} 节",
        Conditions.FirstBud => _game.BudsMadeToday > 0 ? "花苞　已结出" : "花苞　还没结出",
        Conditions.BreakPane => $"第 {c.Pane} 块玻璃　{TodayBambooNodes()} / {_game.Campaign.Panes.FirstOrDefault(p => p.Id == c.Pane)?.Nodes ?? 0} 节",
        Conditions.VineReachesLamp => VineProgress(),
        _ => Conditions.Describe(c, _game),
    };

    private double ProgressShare(ConditionDefinition c) => c.Type switch
    {
        Conditions.BreakPane => _game.IsPaneBroken(c.Pane) ? 1 : TodayBambooNodes() / (double)Math.Max(1, _game.Campaign.Panes.FirstOrDefault(p => p.Id == c.Pane)?.Nodes ?? 1),
        Conditions.VineReachesLamp => _game.VineReachedLamp ? 1 : VineShare(),
        Conditions.BambooNodes => _game.MostNodes(c.Species ?? SpeciesIds.Bamboo) / Math.Max(1, c.Min),
        Conditions.FirstBud => _game.BudsMadeToday > 0 ? 1 : 0,
        _ => 0,
    };

    private int TodayBambooNodes() =>
        _game.Slots.Where(p => p is { Species: SpeciesIds.Bamboo } b && b.Day == _game.Level.Number).Select(p => p!.Nodes).DefaultIfEmpty(0).Max();

    private string VineProgress()
    {
        for (int i = 0; i < _game.SlotCount; i++)
            if (_game.Vines[i] is { } v) return $"{PlantInfo.Name(_game, v.Species)}　{v.Nodes} / {_game.VineCap(i)} 节";
        return $"{PlantInfo.Name(_game, SpeciesIds.Bodhi)}　还没种";
    }

    private double VineShare()
    {
        for (int i = 0; i < _game.SlotCount; i++)
            if (_game.Vines[i] is { } v) return v.Nodes / (double)Math.Max(1, _game.VineCap(i));
        return 0;
    }

    private string JournalText()
    {
        var level = _game.Level;
        var lines = new List<string> { $"{(Experiment ? "实验日志" : "监控记录")} · 第 {level.Number} 天{(level.Name != null ? "　" + level.Name : "")}", "" };
        lines.Add("目标　" + string.Join("，", level.Goal.All.Select(c => Conditions.Describe(c, _game))));
        if (level.Fail.Count > 0) lines.Add("失败　" + string.Join("，", level.Fail.Select(c => Conditions.Describe(c, _game))));
        lines.Add(level.Unlimited ? "时限　不限时" : $"时限　{Ui.HoursPerDay:0} 小时");
        lines.Add($"光照　{level.LightRange} 格{(level.LampControl ? "" : "（灯固定）")}");
        var seeds = level.Seeds?.Select(s => $"{PlantInfo.Name(_game, s.Key)}种子 {s.Value}").ToList() ?? new List<string> { $"种子 {level.AddedSeeds}" };
        if (seeds.Count > 0) lines.Add($"新增种子　{string.Join("、", seeds)}");
        if (level.PlantAt.Count > 0) lines.Add("标记格　" + string.Join("、", level.PlantAt.Select(p => $"{PlantInfo.Name(_game, p.Species)}（第 {p.Pane} 块玻璃下）")));
        if (level.Fog.Count > 0)
            lines.Add("迷雾　" + string.Join("、", level.Fog.Select(f => f.Every is { } e ? $"每 {e:0} 秒" : $"{f.AtHour:00}:00")));
        lines.AddRange(level.Journal);
        return string.Join("\n", lines);
    }

    /// <summary>The day's game time mapped onto 24 hours (5 s per hour at 120 s), in minutes.</summary>
    private int ClockMinutes()
    {
        double hours = _game.ElapsedSeconds / _game.Level.DurationSeconds * Ui.HoursPerDay;
        if (_game.Level.Unlimited) hours %= Ui.HoursPerDay;   // 第 10 天：不限时，钟一圈圈走
        else hours = Math.Clamp(hours, 0, Ui.HoursPerDay);
        return (int)Math.Floor(hours * 60 + 1e-6);
    }

    /// <summary>「06:00」 and its beats: each full hour, the milestone hours, the last hours, the end.</summary>
    private void RefreshClock()
    {
        int minutes = ClockMinutes();
        int hour = minutes / 60;
        double lateFrom = _game.Level.Unlimited ? double.PositiveInfinity : Ui.HoursPerDay - Ui.ClockLateHours;
        _clock.Show(minutes, hour >= lateFrom, !_readyToStart, TimeRuns, _paused);
        if (hour > _seenHour)
        {
            ClockFace.Beat beat = hour >= Ui.HoursPerDay ? ClockFace.Beat.End
                : hour >= lateFrom ? ClockFace.Beat.Late
                : Array.IndexOf(Ui.Milestones, hour) >= 0 ? ClockFace.Beat.Milestone
                : ClockFace.Beat.Hour;
            _clock.Play(beat);
            if (beat == ClockFace.Beat.Late) _sound.Play(Sfx.E4);
        }
        _seenHour = hour;
    }

    private void RefreshHint(bool over)
    {
        if (over || _story.Running) _hint.Text = "";
        else if (_messageTime > 0) _hint.Text = _message;
        else if (_paused) _hint.Text = "已暂停　点选植株查看状态";
        else if (_givingFrom >= 0) _hint.Text = "点一株植物，把花苞送给它";
        else if (_shoveling) _hint.Text = "点植株或残骸铲除　再点铲子取消";
        else if (_picking) _hint.Text = "选一种种子";
        else if (_sowing) _hint.Text = _game.Campaign.Get(_sowSpecies).OnColumn ? "点竹柱，种在它的根部" : "点空坑播种";
        else if (_readyToStart) _hint.Text = _game.Level.LampControl ? "点种子再点空坑播种　第一颗种子落地开始计时" : "点「开始」　灯已经转不动了";
        else _hint.Text = _game.Level.LampControl ? "WASD 移光　Q / E 转向" : "灯转不动　点阳光花的花苞送给植物";
        _frame.HintHalfWidth = ChamberStyle.Serif.GetStringSize(_hint.Text, HorizontalAlignment.Left, -1, 17).X * .5f;
    }

    private void RefreshResult(bool over)
    {
        _result.Visible = over && !_ended;
        if (!over) return;
        int day = _game.Level.Number;
        bool won = _game.Status == LevelRunStatus.Won;
        bool last = day >= Days.Length;
        _resultTitle.Text = won ? $"第 {day} 天　通过" : $"第 {day} 天　未达标";
        var goals = _game.Level.Goal.All.Select(c => (Conditions.Holds(c, _game) ? "✓ " : "✗ ") + Conditions.Describe(c, _game));
        var failed = _game.Level.Fail.Where(c => Conditions.Holds(c, _game)).Select(c => "✗ " + Conditions.Describe(c, _game));
        _resultSummary.Text = $"生机 {_game.Vitality:0.#}　　{string.Join("　", failed.Concat(goals))}";
        _next.Visible = won && !last;
        _next.Text = $"进入第 {day + 1} 天";
        string rewards = _game.Earned.Count > 0
            ? "奖励点 " + string.Join("　", _game.Earned.Select(e => $"{e.Text} +{e.Points}")) + "\n"
            : "";
        _resultNote.Text = rewards + (!won
            ? $"第 {day} 天未达标，可以重开这一天"
            : _next.Visible
                ? Days[day].ClearField ? "科学家会清空试验田，下一天从空场开始" : "下一天保留植株，黑暗清零，根龄 +1"
                : "重开会回到这一天开始时的样子");
        _retry.Text = "重开这一天";
    }

    // ---- Events: sounds, messages, story (音效案 1.2, 关卡设计 转折) -----------------------------

    private (int, int) LampCell() =>
        ((int)MathF.Round(_game.LampPosition.X), (int)MathF.Round(_game.LampPosition.Y));

    private void TakeEvents()
    {
        foreach (var e in _game.TakeEvents())
        {
            _eventLog.Add(e.Kind.ToString());
            if (CyanoLook.On && (e.Kind is LevelEventKind.StageUp or LevelEventKind.SeedMade or LevelEventKind.BudMade))
                _overlay.DevelopAt(e.Slot);
            if (_eventLog.Count > 300) _eventLog.RemoveRange(0, 100);
            switch (e.Kind)
            {
                case LevelEventKind.Displaced:
                    Notify(e.Slot < 0 ? "标记格被占住，今天的窜天竹种不下" : $"标记格上的{PlantInfo.Name(_game, e.Species!)}被挤走了");
                    break;
                case LevelEventKind.Planted: _sound.Play(Sfx.D3); break;
                case LevelEventKind.StageUp:
                    // C1 a little higher at each stage (音效案: 越高音高越高).
                    if (e.Value == (int)GrowthStage.Mother) _sound.Play(Sfx.C2);
                    else _sound.Play(Sfx.C1, 1 + .06f * (e.Value - 1));
                    break;
                case LevelEventKind.Wilted: _sound.Play(Sfx.C3); break;
                case LevelEventKind.Recovered: _sound.Play(Sfx.C4); break;
                case LevelEventKind.Died: _sound.Play(Sfx.C5); break;
                case LevelEventKind.RemainsCleared: _sound.Play(Sfx.C6); break;
                case LevelEventKind.SeedMade: _sound.Play(Sfx.D5); _sound.Play(Sfx.D6); break;
                case LevelEventKind.Harvested:
                    _sound.Play(Sfx.D9);
                    _sound.Play(Sfx.D6);   // the seeds land on the seed button
                    Notify($"已收割 {Plot(e.Slot)}，得到 {e.Value} 颗{PlantInfo.Name(_game, e.Species!)}种子。");
                    break;
                case LevelEventKind.Shovelled: _sound.Play(Sfx.D8); break;
                case LevelEventKind.BudMade: _sound.Play(Sfx.J1); break;
                case LevelEventKind.BudGiven: _sound.Play(Sfx.J3); _sound.Play(Sfx.J4); Notify($"花苞送到了 {Plot(e.Slot)}。"); break;
                case LevelEventKind.NodeGrown: _sound.Play(Sfx.K2, Math.Min(1.3f, 1 + .03f * e.Value)); break;   // higher node, higher note
                case LevelEventKind.PaneBroken:
                    // 碎了，光才下来: the glass first, the sunlight 0.6 s later.
                    _sound.Play(Sfx.K3);
                    GetTree().CreateTimer(.6).Timeout += () => _sound.Play(Sfx.K4);
                    Notify($"第 {e.Value} 块玻璃碎了，阳光直射下来。");
                    break;
                case LevelEventKind.VineClimbed:
                    // Past the top of its column the vine grows towards the lamp: L2, tauter.
                    _sound.Play(e.Value > (_game.Slots[e.Slot]?.Nodes ?? int.MaxValue) ? Sfx.L2 : Sfx.L1);
                    break;
                case LevelEventKind.VineReachedLamp: break;   // L3 plays once, in the ending scene
                case LevelEventKind.FogWarning:
                    _sound.Play(Sfx.G1);
                    Notify($"迷雾就要从{VentName(e.Text)}出来了", 4);
                    break;
                case LevelEventKind.FogStarted: _sound.SetLoop(Sfx.G2, true); break;
                case LevelEventKind.FogCleared: _sound.SetLoop(Sfx.G2, false); _sound.Play(Sfx.G3); break;
                case LevelEventKind.LampStuck:
                    _sound.Play(Sfx.B3h);
                    Notify("灯转不动了", Ui.StuckMessageSeconds);
                    break;
                case LevelEventKind.DayWon:
                case LevelEventKind.DayLost:
                    _sound.SetLoop(Sfx.G2, false);
                    DayOver(e.Kind == LevelEventKind.DayWon);
                    break;
            }
        }
    }

    private static string VentName(string? vent) => vent switch
    {
        "left" => "左侧通风口",
        "right" => "右侧通风口",
        "top" => "里侧通风口",
        "bottom" => "外侧通风口",
        _ => "通风口",
    };

    /// <summary>The day has ended: the result card, or first a story scene (转折, the last pane, 拉灯).</summary>
    private void DayOver(bool won)
    {
        int day = _game.Level.Number;
        bool last = day >= Days.Length;
        string nextPhase = last ? _game.Level.Phase : Days[day].Phase;
        if (!won) { _sound.Play(Sfx.E6); _sound.Settle(); return; }
        if (last) { Ending(); return; }
        if (_game.Level.Phase == LevelPhases.Experiment && nextPhase != LevelPhases.Experiment) { Turning(); return; }
        if (nextPhase == LevelPhases.Pull && _game.Level.Phase != LevelPhases.Pull) { FirstSightOfLamp(); return; }
        _sound.Play(Sfx.E5);
        _sound.Settle();
    }

    /// <summary>
    /// 转折（第 6 天结苞后，约 20 秒，不弹结算卡）：日志「实验成功」→ 灯慢慢停住（Q/E 只有卡死声）→
    /// 信号中断、雪花 → 黑屏「现在，轮到你了」（配乐切到阶段二）→ 第 7 天。
    /// </summary>
    private void Turning()
    {
        _resultHeld = true;
        CloseAllCards();
        _sound.Resume();
        var clear = new Color(0, 0, 0, 0);
        _story.Play(new[]
        {
            new StoryScene.Step(3.5, "实验日志：实验成功。", ChamberStyle.Shade(new Color(0, 0, 0, .25f)), Enter: () => _sound.Play(Sfx.H1)),
            new StoryScene.Step(4, "灯慢慢停住了。", ChamberStyle.Shade(new Color(0, 0, 0, .35f)), Enter: () => _sound.Play(Sfx.H2)),
            new StoryScene.Step(4, "信号中断", clear, Noise: !CyanoLook.On, Enter: () => _sound.Play(Sfx.H3),
                Effect: CyanoLook.On ? StoryScene.PrintEffect.Wash : StoryScene.PrintEffect.None),
            // H4: no sound here, only the music falling silent; day 7 brings stage two in (1.5 s fade).
            new StoryScene.Step(5, "现在，轮到你了", CyanoLook.On ? CyanoLook.Deep.Darkened(.5f) : Colors.Black, Big: true, Enter: () => _sound.SilenceMusic(1)),
        }, () =>
        {
            _resultHeld = false;
            NextDay();
        });
    }

    /// <summary>第 9 天最后一块玻璃碎了：镜头第一次看见灯，然后结算。</summary>
    private void FirstSightOfLamp()
    {
        _resultHeld = true;
        _sound.Resume();
        _story.Play(new[]
        {
            new StoryScene.Step(1, "", new Color(1, .97f, .88f, .8f)),   // K4 came with the broken pane
            new StoryScene.Step(4.5, "最后一块玻璃碎了。镜头第一次看见了灯。", ChamberStyle.Shade(new Color(0, 0, 0, .3f)), Animate: _view.LookUp),
        }, () =>
        {
            _resultHeld = false;
            _sound.Play(Sfx.E5);
            _sound.Settle();
        });
    }

    /// <summary>第 10 天：藤缠住灯 → 拉灯 → 光铺满 → 镜头拉高看见实验室→ 结束画面。</summary>
    private void Ending()
    {
        _resultHeld = true;
        CloseAllCards();
        _sound.Resume();
        _story.Play(new[]
        {
            new StoryScene.Step(3, "藤缠住了灯。", ChamberStyle.Shade(new Color(0, 0, 0, .25f)), Enter: () => _sound.Play(Sfx.L3)),
            new StoryScene.Step(3.5, "灯被拉了下来。", new Color(1, .95f, .82f, .55f), Enter: () => _sound.Play(Sfx.L4), Animate: t => _view.PullBack(t * .5f), FromCover: ChamberStyle.Shade(new Color(0, 0, 0, .25f))),
            new StoryScene.Step(3.5, "光铺满了整个穹顶。", new Color(1, .97f, .9f, .9f), Enter: () => { if (CyanoLook.On) _overlay.RevealAll = true; },
                Animate: t => _view.PullBack(.5f + t * .5f), FromCover: new Color(1, .95f, .82f, .55f),
                Effect: CyanoLook.On ? StoryScene.PrintEffect.Bleach : StoryScene.PrintEffect.None),
            new StoryScene.Step(4, "镜头拉高：这里是一间实验室。", CyanoLook.On ? CyanoLook.Paper : new Color(.9f, .92f, .95f, .95f), Enter: () => { _sound.SetLoop(Sfx.A3, false); _sound.SetLoop(Sfx.L5, true); }),
            new StoryScene.Step(1e9, "一束光线\n\n完\n\n（点一下从第 1 天重新开始）", CyanoLook.On ? CyanoLook.Paper : Colors.Black, Big: true,
                Enter: () => { _ended = true; _sound.Settle(); }, Ink: CyanoLook.On ? CyanoLook.Deep : null),
        }, () =>
        {
            _sound.SetLoop(Sfx.L5, false);
            JumpToDay(1, fresh: true);
        });
    }

    /// <summary>What the rules do not report: the lamp crossing a cell, the hovered pit while sowing.</summary>
    private void PlaySounds()
    {
        var cell = LampCell();
        if (cell != _seenLampCell) _sound.Play(Sfx.B1);
        _seenLampCell = cell;
        int hover = _overlay.Hover;
        if (_sowing && hover != _seenHover && hover >= 0 && _game.IsPitEmpty(hover)) _sound.Play(Sfx.D2);
        _seenHover = hover;
    }
}
