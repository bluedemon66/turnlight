using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OneBeam.Levels.Domain;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>
/// The thirteen days seen through the chamber camera (<see cref="LevelSimulation"/>; rules in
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
    private TaskLines _tasks = null!;   // 迭代 13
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

    // Field details show one clicked pit at a time. The tutorial can also open its target's card.
    private readonly Dictionary<int, PlantCard> _cards = new();
    private readonly List<int> _open = new();
    private readonly List<int> _pinned = new();

    private bool _readyToStart, _paused, _sowing, _shoveling, _picking;
    private string _sowSpecies = SpeciesIds.Pansy;

    // ---- 给画面的事件 (12-06)：三色堇换型、结算时结出的种子。数据在 LevelSimulation（FormOf、TurnProgress、
    // BorrowSource、ShieldCells、MutantSeedSlot、BudSeedsMade）；这里只转发规则事件，演出由画面接。
    /// <summary>三色堇转了一步：格子、原来的形态、新的形态。</summary>
    public event Action<int, PansyForm, PansyForm>? PansyTurned;
    /// <summary>过关时结出变异种子：结出它的三色堇所在格（-1：场上没有三色堇母体，兜底给的）、颗数。</summary>
    public event Action<int, int>? MutantSeedMade;
    /// <summary>结算时花苞变成灯笼草种子：阳光花所在格、没送出的花苞数、变成的种子数。</summary>
    public event Action<int, int, int>? BudsBecameSeeds;
    private int _movingFrom = -1;              // 搬家: the plant or remains picked up, waiting for an empty cell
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
    private double _uiSeconds;
    private int _hoveredCard = -1;
    private string _pickerStock = "";
    private int _selectedLamp;
    private Button _buyLamp = null!;
    private readonly List<Button> _lampButtons = new();
    private Button _shop = null!;
    private HBoxContainer _shopRow = null!;
    private int _seenHover = -1;
    private readonly HashSet<string> _seenFeedback = new();
    private Tween? _hudFeedback;
    private int _heavyToday;
    // 迭代 1: what happened today, for the result card of a lost day (参考《杀戮尖塔》的结算页：先写清楚这一局发生了什么).
    private readonly List<(int Slot, string Species)> _deathsToday = new();
    private int _wiltsToday, _fogDeathsToday;
    private bool _fogOn;
    private Label _resultRecord = null!;
    // 迭代 2: the result card as a ledger (rows of label and number), and the rules that part it.
    private PanelContainer _resultCard = null!;
    private GridContainer _resultLedger = null!, _resultTotal = null!;
    private readonly ColorRect[] _resultRules = new ColorRect[2];
    private readonly List<string> _eventLog = new();

    public LevelSimulation Simulation => _game;
    public ChamberView View => _view;
    private InterfaceSettings Ui => _config.Ui;
    private LevelDefinition[] Days => _config.Levels!;
    private int Selected => _pinned.Count > 0 ? _pinned[^1] : -1;
    private bool TimeRuns => _game.Status == LevelRunStatus.Playing && !_readyToStart && !_paused && !_story.Running && !TutorialHolding && !ShellHolds && _show == ShowPart.None && !CutscenePlaying;
    /// <summary>实验期 — or (追加版) the day-7 show's first parts, which still look like it.</summary>
    private bool Experiment => _game.Level.Phase == LevelPhases.Experiment || _masked;
    /// <summary>
    /// 最终版 (12-07): what an optional reward line is called. 第 1～6 天 the researcher's 「任务」; from day 7 nobody hands out
    /// tasks any more (落雪：第 6 天起不再发奖励点), so the plants' own 「约定」 (journal head, top-right line, result card).
    /// </summary>
    private string TaskLabel => Experiment ? "奖励" : "约定";
    /// <summary>
    /// 最终版 (声音 12 天版): the music stage of the day. Day 7 opens with the lamp still turning: stage one keeps playing
    /// through 「灯慢慢停住了」「信号中断」, falls silent on the black screen, and stage two comes in with day 7 itself.
    /// </summary>
    private int MusicStage => _game.TurningActive || _masked ? 1 : SoundDirector.StageOf(_game.Level);

    // ---- For scripted checks (tests/*.gd) ------------------------------------------------------

    public int SlotAtScreenForTest(Vector2 point) => _view.SlotAt(point);
    public Vector2[] FieldBoundaryForCapture()
    {
        float half = _game.GridSize * .5f;
        return new[] { _view.Screen(new(-half, 0, -half)), _view.Screen(new(half, 0, -half)),
            _view.Screen(new(half, 0, half)), _view.Screen(new(-half, 0, half)) };
    }

    public Vector2 CellScreen(int slot) => _view.Screen(_view.CellCenter(slot));
    public double ElapsedSeconds() => _game.ElapsedSeconds;
    public int FeedbackTierForTest() => _overlay.LastPulseTier;
    public string ClockTextForTest() => _clock.Text;
    public string ClockBeatForTest() => _clock.LastBeat?.ToString() ?? "";
    public bool IsSlotLit(int slot) => _game.IsLit(slot);
    public void PressPitForTest(int slot) => PressSlot(slot);
    public string SpeciesAtForTest(int slot) => _game.Slots[slot]?.Species ?? "";
    public int StageAtForTest(int slot) => _game.Slots[slot] is { } p ? (int)p.Stage : -1;
    public string FernDirectionForTest(int slot) => _game.Slots[slot]?.FernDirection?.ToString() ?? "";
    public int MarkerCellForTest() => _game.MarkerCell;
    public int MovingFromForTest() => _movingFrom;
    /// <summary>迭代 6: the words of the decision preview plates now shown (DecisionPreview), plates separated by " / ".</summary>
    public string PreviewTextForTest() => _overlay.PreviewTextForTest();
    public string ShovelTextForTest() => _shovel.Text;
    public int LampTargetSlot() => _game.LampTarget;
    public Vector2 LampPositionForTest() => new(_game.LampPosition.X, _game.LampPosition.Y);
    public void AdvanceForTest(double seconds) => _game.Advance(seconds);
    public int DayForTest() => _game.Level.Number;
    public void JumpToDayForTest(int day) => JumpToDay(day);
    public string StatusForTest() => _game.Status.ToString();
    public int PointsForTest() => _game.RewardPoints;
    public string[] EventLog() => _eventLog.ToArray();
    public void ClearEventLogForTest() => _eventLog.Clear();
    /// <summary>Tests only (sound_days): how many of the day's 任务 / 约定 hold now.</summary>
    public int TasksMetForTest() => _game.Level.Rewards?.Tasks.Count(t => Conditions.Holds(t, _game)) ?? 0;
    public string PauseTooltipForTest() => _pause.TooltipText;
    public string StoryCaptionForTest() => _story.Caption;
    public bool StoryRunningForTest() => _story.Running;
    public void SkipStoryForTest() { if (_story.Running) _story.Skip(); }
    public bool EndedForTest() => _ended;
    public Vector2 BeamHalfForTest() => _view.BeamHalf;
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

    /// <summary>Tests only: make the plant in a slot another species (after SetPlantForTest, which puts the base one).</summary>
    public void SetSpeciesAtForTest(int slot, string species)
    {
        var plants = Field<LevelPlant?>("_slots");
        plants[slot] = plants[slot]! with { Species = species };
        Changed();
    }

    public int SeedCountForTest(string species) => _game.SeedCount(species);
    /// <summary>Tests only: a seed show of the won day is still playing (the result card waits for it).</summary>
    public bool SeedShowRunningForTest() => _overlay.SeedShowRunning;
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
        // 12-08 欣彤：窗口标题（任务栏上的名字）叫「一束光线」。project.godot 的 config/name 仍是「一线光束」——
        // 改它会把 user:// 换到另一个目录，旧存档和设置就找不到了，所以只在这里改显示的标题。
        GetWindow().Title = "一束光线";
        _config = LevelDemoConfig.Load(ConfigPath);
        LoadGuide();
        _game = new LevelSimulation(_config.Rules, Days[0], _config.GridSize, _config.Campaign);
        PlantStatusBar.NearWiltDarkness = Ui.NearWiltDarkness;

        _sound = new SoundDirector { Name = "Sound" };
        AddChild(_sound);
        _sound.SetLoopVolume(Sfx.A3, (float)Ui.RoomLoopDb);

        _view = new ChamberView { Name = "Chamber" };
        AddChild(_view);
        _view.Build(_config.GridSize);
        _view.Limits = new ChamberView.CameraLimits(Ui.CameraNearZoom, Ui.CameraYawDegrees, Ui.CameraPitchUpDegrees,
            Ui.CameraPitchDownDegrees, Ui.CameraWheelStep, Ui.CameraDragDegreesPerPixel);
        _view.ResizeField(_game.GridSize);
        // Drawn frames (sprouting, blooming, a pansy turning) of every plant of the campaign, read once here.
        PlantCatalog.PreloadFrames(_game.Campaign.Species.Select(s => PlantInfo.ArtOf(_game, s.Id)));

        var field = new CanvasLayer { Name = "Field", Layer = 1 };
        AddChild(field);
        _overlay = new FieldOverlay { Name = "Overlay" };
        field.AddChild(_overlay);
        _overlay.Setup(_view, ChamberStyle.Serif);
        _overlay.Species = Ui.PlantSpecies is { Length: > 0 } art && PlantCatalog.Has(art) ? art : null;
        _overlay.SlotPressed += PressSlot;
        _overlay.ActionFeedbackOn = Ui.ActionFeedback;
        BambooPaint.On = Ui.BambooPainted;
        _overlay.SoilContactOn = Ui.SoilContact;
        SetQuality(GraphicsQuality.Parse(Ui.Quality));
        SetLook(ChamberLook.Parse(Ui.Look));   // 迭代 10: 画面方案
        LoadShellFiles();   // 迭代 8: settings (volumes, quality, full screen, guide switches) and the save

        var hud = _hudLayer = new CanvasLayer { Name = "Hud", Layer = 2 };
        AddChild(hud);
        var root = new Control { Name = "Root", MouseFilter = Control.MouseFilterEnum.Ignore };
        root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        hud.AddChild(root);
        BuildHud(root);
        _story = new StoryScene();
        root.AddChild(_story);
        BuildCutscenes();   // 12-08 CG (ChamberGame.Cutscenes.cs)
        ResetInterface();
        _sound.SetStage(MusicStage);

        BuildShell();
        MoveChild(_cutscene, -1);   // 12-08: the CG layer stays the last child, so it hears input before the shell and the game
        bool direct = false;
        foreach (var arg in OS.GetCmdlineUserArgs())
            if (arg.StartsWith("--day=") && int.TryParse(arg[6..], out int day)) { direct = true; JumpToDay(day); }
        // 迭代 8: a normal start opens on the title; scripted runs and `-- --day=N` go straight into the day as before.
        if (_guided && !direct) ShowTitle(firstTime: true);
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
        _tasks = Add(root, new TaskLines(), right - 420, 120, 420, 0);
        _tasks.LineLost += () => _sound.Play(Sfx.M2);   // 最终版: the very light pencil stroke of a lost 任务 / 约定
        _points = Add(root, ChamberStyle.Text("Points", "", 15, ChamberStyle.Muted), right - 420, 120, 420, 22);
        _points.HorizontalAlignment = HorizontalAlignment.Right;

        _journalTab = Add(root, ChamberStyle.Button("JournalTab", "实\n验\n日\n志\n›", ChamberStyle.BodySize), 0, 290, 38, 150);
        _journalTab.Pressed += () => { _journal.Visible = !_journal.Visible; _sound.Play(Sfx.F2); Refresh(); };
        // 12-07: the journal has two pages, the day's log and the codex (JournalPanel.cs).
        _journal = Add(root, BuildJournal(), 46, 150, 404, 450);
        _journalText = _journalPanel.LogText;

        _seeds = Add(root, ChamberStyle.Button("Seeds", ""), 40, size.Y - 74, SeedsWidth, ChamberStyle.BarHeight);
        _seeds.AddThemeConstantOverride("icon_max_width", 26);
        _seeds.Pressed += PressSeeds;
        _seedPicker = Add(root, new HBoxContainer { Name = "SeedPicker", Visible = false }, 40, size.Y - 124, 700, 42);
        _seedPicker.AddThemeConstantOverride("separation", 8);
        // The shovel: same use as the seeds (click it, then click a pit). Placement not designed yet.
        _shovel = Add(root, ChamberStyle.Button("Shovel", ""), 242, size.Y - 74, ShovelWidth, ChamberStyle.BarHeight);
        _shovel.Pressed += () =>
        {
            if (ShowTakesButton(_shovel)) return;
            _movingFrom = -1;
            _shoveling = !_shoveling;
            _sowing = _picking = false;
            _givingFrom = -1;
            _messageTime = 0;
            _sound.Play(Sfx.D7);
            if (_shoveling && _game.Relocating) Signal("moveTool");
            Refresh();
        };
        _shop = Add(root, ChamberStyle.Button("Shop", "商店"), 404, size.Y - 74, ChamberStyle.BarMinWidth, ChamberStyle.BarHeight);
        _shopRow = Add(root, new HBoxContainer { Name = "ShopRow", Visible = false }, 40, size.Y - 124, 0, 42);
        _shopRow.AddThemeConstantOverride("separation", 10);   // 最终版: the wares stood frame to frame
        _shop.Pressed += () =>
        {
            if (ShowTakesButton(_shop)) return;
            _sowing = _picking = _shoveling = false;
            _givingFrom = -1;
            _movingFrom = -1;
            _shopRow.Visible = !_shopRow.Visible;
            if (_shopRow.Visible) Signal("shop");
            Refresh();
        };
        foreach (var (id, price) in _game.Campaign.Shop)
        {
            string name = PlantInfo.Name(_game, id);
            name = PlantInfo.SeedName(_game, id);
            name = name.EndsWith("种子") ? name[..^2] : name;
            var buy = ChamberStyle.Button($"Buy_{id}", $"{name} · {price} 点");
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
        _buyLamp = ChamberStyle.Button("BuyLamp", "");
        _shopRow.AddChild(_buyLamp);
        _buyLamp.Pressed += () =>
        {
            if (_game.TryBuyLamp())
            {
                _selectedLamp = _game.Auxiliary.Count;
                _sound.Play(Sfx.D6);
                Feedback("副光购入", 3, LampFeedbackSlot());
                Notify($"第 {_selectedLamp} 束副光已就位");
            }
            else if (_game.NextLampOffer is { } offer) Refuse($"奖励点不够，还差 {offer.Price - _game.RewardPoints} 点");
            Refresh();
        };
        var lamps = _lampRow = Add(root, new HBoxContainer { Name = "LampControls" }, 500, size.Y - 74, 0, ChamberStyle.BarHeight);
        lamps.AddThemeConstantOverride("separation", ChamberStyle.BarGap);
        for (int i = 0; i <= _game.Campaign.AuxiliaryOffers.Length; i++)
        {
            int id = i;
            var button = ChamberStyle.Button($"Lamp{i}", i == 0 ? "主光" : $"副光 {i}");
            button.CustomMinimumSize = new Vector2(ChamberStyle.BarMinWidth, ChamberStyle.BarHeight);
            button.Pressed += () => { if (ShowTakesButton(button)) return; if (_game.TurningActive) { StuckOpening(); return; } _selectedLamp = id; Refresh(); };
            lamps.AddChild(button);
            _lampButtons.Add(button);
        }
        _overlay.LampPressed += id => { if (_show != ShowPart.None) return; if (_game.TurningActive) { StuckOpening(); return; } _selectedLamp = id; Refresh(); };
        // 迭代 6: every button of the bottom bar is BarHeight high, at least BarMinWidth wide, BarGap apart.
        const int w = ChamberStyle.BarMinWidth, gap = ChamberStyle.BarGap;
        _restart = Add(root, ChamberStyle.Button("Restart", "重来"), right - w, size.Y - 74, w, ChamberStyle.BarHeight);
        _speed = Add(root, ChamberStyle.Button("Speed", ""), right - w * 2 - gap, size.Y - 74, w, ChamberStyle.BarHeight);
        _pause = Add(root, ChamberStyle.Button("Pause", ""), right - w * 3 - gap * 2, size.Y - 74, w, ChamberStyle.BarHeight);
        _pause.Pressed += ToggleClock;
        _speed.Pressed += ChangeSpeed;
        _restart.Pressed += () => { if (!ShowTakesButton(_restart, inNormal: false)) Restart(); };
        _hint = Add(root, ChamberStyle.Text("Hint", "", ChamberStyle.BodySize, ChamberStyle.Cream with { A = .82f }), size.X * .5f - 320, size.Y - 32, 640, 26);
        _hint.HorizontalAlignment = HorizontalAlignment.Center;

        _cardLayer = Add(root, new Control { Name = "Cards", MouseFilter = Control.MouseFilterEnum.Ignore }, 0, 0, size.X, size.Y);
        BuildResult(root, size);
        BuildGuide(root, size);
    }

    private void BuildResult(Control root, Vector2 size)
    {
        _result = Add(root, new Control { Name = "Result", Visible = false, MouseFilter = Control.MouseFilterEnum.Stop }, 0, 0, size.X, size.Y);
        var dim = new ColorRect { Color = new Color(0, 0, 0, .45f), MouseFilter = Control.MouseFilterEnum.Ignore };
        dim.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _result.AddChild(dim);
        // 迭代 2（参考《Papers, Please》的日结账单、《Return of the Obra Dinn》的记录页）: a ledger, not a block of
        // centred sentences — what was asked and what came of it on top, then one row per point, label on the
        // left and the number in a column on the right, a rule, the total. The card is as tall as its rows.
        _resultCard = Add(_result, new PanelContainer { Name = "ResultCard" }, size.X * .5f - 340, size.Y * .5f - 195, 680, 0);
        _resultCard.CustomMinimumSize = new Vector2(680, 0);
        var style = ChamberStyle.Box(ChamberStyle.Deep(.92f), ChamberStyle.Gold);
        style.ContentMarginTop = style.ContentMarginBottom = ChamberStyle.ResultPadY;
        style.ContentMarginLeft = style.ContentMarginRight = ChamberStyle.ResultPadX;
        _resultCard.AddThemeStyleboxOverride("panel", style);
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 10);
        _resultCard.AddChild(box);
        _resultTitle = ChamberStyle.Text("ResultTitle", "", ChamberStyle.DisplaySize, ChamberStyle.Cream);
        _resultLine = ChamberStyle.Text("ResultLine", "", ChamberStyle.BodySize, ChamberStyle.Gold);   // the day's own line (data/texts.json)
        _resultSummary = ChamberStyle.Text("Summary", "", ChamberStyle.TitleSize, ChamberStyle.Cream);
        _resultNote = ChamberStyle.Text("ResultNote", "", ChamberStyle.SmallSize, ChamberStyle.Muted);
        _resultRecord = ChamberStyle.Text("ResultRecord", "", ChamberStyle.BodySize, ChamberStyle.Cream);   // 迭代 1; 迭代 2 moved its rows into the ledger
        _resultRecord.Visible = false;
        _resultSummary.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _resultNote.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _resultLedger = new GridContainer { Name = "Ledger", Columns = 2, MouseFilter = Control.MouseFilterEnum.Ignore };
        _resultLedger.AddThemeConstantOverride("h_separation", 24);
        _resultLedger.AddThemeConstantOverride("v_separation", ChamberStyle.RowGap);   // 迭代 13: 6 → 8, a wrapped row no longer runs into the task row above
        _resultTotal = new GridContainer { Name = "Total", Columns = 2, MouseFilter = Control.MouseFilterEnum.Ignore };
        _resultTotal.AddThemeConstantOverride("h_separation", 24);
        _resultRules[0] = Rule();
        _resultRules[1] = Rule();
        box.AddChild(_resultTitle);
        box.AddChild(_resultLine);
        box.AddChild(_resultRules[0]);
        box.AddChild(_resultSummary);
        box.AddChild(_resultLedger);
        box.AddChild(_resultRules[1]);
        box.AddChild(_resultTotal);
        box.AddChild(_resultRecord);
        box.AddChild(_resultNote);
        foreach (var l in new[] { _resultTitle, _resultLine, _resultSummary, _resultNote })
            l.HorizontalAlignment = HorizontalAlignment.Center;
        box.AddChild(new Control { CustomMinimumSize = new Vector2(0, 4), MouseFilter = Control.MouseFilterEnum.Ignore });
        var buttons = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        buttons.AddThemeConstantOverride("separation", 28);
        box.AddChild(buttons);
        _next = ChamberStyle.Button("Next", "", ChamberStyle.TitleSize, primary: true);
        _retry = ChamberStyle.Button("Retry", "重开这一天", ChamberStyle.TitleSize);
        _next.CustomMinimumSize = _retry.CustomMinimumSize = new Vector2(180, 46);
        buttons.AddChild(_next);
        buttons.AddChild(_retry);
        _next.Pressed += PressNext;   // 12-08: the day's unlock card first (ChamberGame.Unlocks.cs)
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
        if (_game.TurningActive && !_story.Running)
        {
            _game.AdvanceTurning(delta);
            if (_game.TurningReady) Turning();
        }
        else if (TimeRuns)
        {
            long ta = PerfProbe.Start();
            _game.Advance(delta * Speeds[_speedIndex]);
            GuideRamps(delta * Speeds[_speedIndex]);   // 12-10 引导脚本
            PerfProbe.Stop("规则 Advance", ta);
        }
        UpdateDay7Show(delta);   // 追加版: the day-7 show (ChamberGame.Day7Show.cs)
        UpdateCutscenes();   // 12-08: CG3 waits for the pane and the seed show
        _uiSeconds += delta;
        if (!CutscenePlaying) _messageTime -= delta;   // 12-08: a line said as the day opens is still there after CG1
        UpdateAutoQuality(delta);
        long tb = PerfProbe.Start();
        UpdateBeam((float)delta);
        UpdateTutorial(delta);
        PerfProbe.Stop("UpdateBeam+引导", tb);
        // 最终版: the field's letters and numbers fade out (0.2 s) while a story caption is on screen, so a letter
        // no longer shows through the caption's gaps, and fade back after it.
        _overlay.CoordinateAlpha = Mathf.MoveToward(_overlay.CoordinateAlpha, _story.CaptionShowing || ShowHidesLabels ? 0f : 1f, (float)delta / .2f);
        tb = PerfProbe.Start();
        Refresh();
        PerfProbe.Stop("Refresh 合计", tb);
        PerfProbe.Frame();
    }

    private void UpdateBeam(float delta)
    {
        if (_titleMode) { TitleBeam(); return; }
        int n = _game.GridSize;
        // 追加版: in the day-7 show the beam may be the show's own (the false lamp of days 1–6, its drift, its swing).
        var direction = _showLampOn ? _showDir : _game.Direction;
        var (target, angle) = _showLampOn ? BeamAim(_showX, _showY, _showDir) : BeamAim(_game.LampPosition.X, _game.LampPosition.Y, _game.Direction);
        float scale = 1;
        if (_showAim is { } aim) (target, angle, scale) = aim;
        if (!_beamPlaced)
        {
            _beamCenter = target;
            _beamAngle = angle;
            _beamPlaced = true;
            ResetGlide();
        }
        float k = 1 - Mathf.Exp(-16 * delta);
        var (major, minor) = LevelSimulation.BeamAxes(direction, _game.Level.LightRange);
        var axes = new Vector2((float)major, (float)minor) * scale;
        if (_showLampOn || _showAim != null)
        {
            // 追加版 (第 7 天演出): the show's own lamp, its drift and swing, and its dead keys keep their own easing.
            _beamCenter = _beamCenter.Lerp(target, k);
            _beamAngle = Mathf.LerpAngle(_beamAngle, angle, k);
            _glideLive = false;
        }
        else
        {
            // 12-09（蛋包饭 11）：the rules' light, glided (ChamberGame.Glide.cs). Coming back from the show's lamp, the gap
            // between the two springs back as before.
            if (!_glideLive)
            {
                ResetGlide();
                var start = GlidedAim(0);
                _nudge = _beamCenter - start.Center;
                _nudgeAngle = Mathf.AngleDifference(start.Angle, _beamAngle);
                _glideLive = true;
            }
            var glided = GlidedAim(delta);
            _nudge *= 1 - k;
            _nudgeAngle *= 1 - k;
            _beamCenter = glided.Center + _nudge;
            _beamAngle = glided.Angle + _nudgeAngle;
            axes = glided.Axes;
        }
        _view.LampsFixed = !LampLooksFree && !_game.TurningActive;
        _view.SetAuxiliaryBeams(_glideLive ? GlidedAuxiliary() : _game.Auxiliary);
        _view.SetBeam(_beamCenter, _beamAngle, axes);
    }

    /// <summary>Where the beam of a lamp standing at (x, y) and facing <paramref name="direction"/> falls: its footprint's middle and angle.</summary>
    private (Vector2 Center, float Angle) BeamAim(float x, float y, BeamDirection direction)
    {
        int n = _game.GridSize;
        var (dx, dy) = FieldOverlay.Step(direction);
        float reach = (_game.Level.LightRange - 1) * .5f;
        return (new Vector2(x + dx * reach - (n - 1) * .5f, y + dy * reach - (n - 1) * .5f), Mathf.Atan2(dy, dx));
    }

    private void ResetInterface()
    {
        _heavyToday = 0;
        _resultBells++;
        _deathsToday.Clear();
        _wiltsToday = _fogDeathsToday = 0;
        _fogOn = false;
        _movingFrom = -1;
        _selectedLamp = 0;
        _story.Cancel();
        DropCutscene();   // 12-08
        DropUnlock();   // 12-08 过关解锁卡
        EndingClear();   // 追加版: an ending left half-way gives the lamp and the light back
        _view.RestoreCamera();
        // A new day (or a restart): back to the whole field, so the opening — the plant that withers on day 7,
        // the marked cells, a bigger field — is in view. The player's angle stays.
        _view.RecenterCamera();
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
        // 最终版: out of the last result first, so the day's own sounds (K1 below) are not held back as result-only.
        _sound.Resume();
        _sound.SetPaused(false);
        _sound.SetLoop(Sfx.G2, false);
        _sound.Experiment = Experiment;
        // 音效案 A3: the plant-scale room from day 7 (very quiet); stopped by L5 at the ending.
        _sound.SetLoop(Sfx.A3, !Experiment);
        _seenLampCell = LampCell();
        _overlay.ShowPanes = !Experiment;
        // 破顶期 has its own view and picture; the day the lamp sticks keeps the experiment's until 「现在，轮到你了」 has played.
        float late = !Experiment && !_game.TurningActive ? 1 : 0;
        _view.StancePitchDegrees = Ui.BreakthroughPitchDegrees;
        _view.StanceZoom = Ui.BreakthroughZoom;
        _view.Stance = late;
        _overlay.SetFeedLive(late * Ui.BreakthroughLive);
        // K1: the day's target pane lights up as the day opens (第 7～9 天).
        _overlay.TargetPane = _game.Level.Goal.All.FirstOrDefault(c => c.Type == Conditions.BreakPane)?.Pane ?? 0;
        if (_overlay.TargetPane > 0) _sound.Play(Sfx.K1);
        GuideDayStarted();
        Refresh();
    }

    private void Restart()
    {
        if (_ended) { JumpToDay(1, fresh: true); return; }
        // 12-10 引导版第 1 天：引导中重来 = 跳过引导；之后重来 = 普通版第 1 天（60 秒、没有雾）。
        if (_guidedDay) { if (_step >= 0) EndTutorial(); JumpToDay(1, fresh: true); return; }
        CancelShow();   // 追加版: 重来 never plays the day-7 show again
        _game.RestartCurrent();
        ResetInterface();
        _sound.Resume();   // the music keeps its place; after a result it comes back up
        _sound.SetStage(MusicStage);   // 追加版: a restart from the Esc menu while the day-7 show had faded the music out
        _sound.Play(Experiment ? Sfx.E7 : Sfx.E7b);   // 录像带倒回 / 一阵风把场面吹回原样
    }

    private void NextDay()
    {
        int size = _game.GridSize;
        int day = _game.Level.Number;
        // 追加版: where the lamp stood when day 6 ended — the day-7 show opens with it there, still movable.
        var lastLamp = (X: Mathf.RoundToInt(_game.LampPosition.X), Y: Mathf.RoundToInt(_game.LampPosition.Y), _game.Direction);
        CancelShow();
        if (day >= Days.Length || !_game.TryStartNext(Days[day])) return;
        _guidedDay = false;
        _view.ResizeField(_game.GridSize);
        if (!PrepareShow(full: true, lastLamp)) _game.StartTurning();
        ResetInterface();
        _view.Arrive(Ui.CameraArriveSeconds, Ui.CameraArriveZoom);   // each new day opens near and eases out to the whole field
        _sound.Resume();
        _sound.SetStage(MusicStage);
        if (size < _game.GridSize)
        {
            Feedback("扩建", 3, -1);
            _sound.Play(Sfx.K1);
            Notify($"场地扩展为 {_game.GridSize}×{_game.GridSize}");
        }
        ShowMarker();
        SaveDayStart();
        CutsceneOnEnter();   // 12-08: CG1 at the start of day 6
    }

    /// <summary>第 8、10、11 天开局: the day's marker appears (虚线框), with one heavy feedback.</summary>
    private void ShowMarker()
    {
        int marker = _game.MarkerCell;
        if (marker < 0) return;
        Feedback($"标记格/{_game.GoalPane}", 3, marker);
        // 卡死兜底 just took a plant away (checked while the day is set up): its line is the one to read.
        if (_game.UnblockedToday.Count == 0) Notify($"标记格在 {Plot(marker)}。把{PlantInfo.Name(_game, SpeciesIds.Bamboo)}种在这里。", 5);
    }

    /// <summary>
    /// Debug (跳到第 N 天): start a day on its expected opening field (data/days.json "opening").
    /// <paramref name="fresh"/> starts a whole new run from that day (the end card's restart).
    /// </summary>
    public void JumpToDay(int number, bool fresh = false) => LoadOpening(number, fresh, null);

    internal void LoadOpening(int number, bool fresh, IReadOnlyList<AuxiliaryLamp>? lamps, bool announce = true,
        (int X, int Y, BeamDirection Direction)? fullShowLamp = null, LevelDefinition? levelOverride = null)
    {
        if (number < 1 || number > Days.Length) return;
        _guidedDay = levelOverride != null;   // 12-10 引导版第 1 天
        CancelShow();
        LeaveTitle();
        // 迭代 9: a jump (Ctrl+数字) with the Esc menu open left the old day's menu over the new day, clock held.
        _pauseMenu.Visible = _settingsPanel.Visible = false;
        if (fresh) _seenFeedback.Clear();
        var level = levelOverride ?? Days[number - 1];
        if (fresh) _game = WithDifficulty(new LevelSimulation(_config.Rules, level, _config.GridSize, _config.Campaign));
        _game.TakeEvents();
        _game.StartDay(level, lamps);
        // 追加版: a jump to day 7 with the show on skips its first three parts (only tests ask for all of it).
        if (!PrepareShow(full: fullShowLamp != null, fullShowLamp)) _game.StartTurning();
        _view.ResizeField(_game.GridSize);
        ResetInterface();
        _sound.Resume();
        _sound.SetStage(MusicStage);
        if (announce && _messageTime <= 0) Notify($"跳到第 {number} 天");
        ShowMarker();
        SaveDayStart();
        CutsceneOnEnter();   // 12-08: CG1 at the start of day 6 (a jump, 继续 from the title)
    }

    private void StuckOpening() { Notify("灯无法移动", Ui.StuckMessageSeconds); _sound.Play(Sfx.B3h); }

    private void ToggleClock()
    {
        if (_show == ShowPart.Normal) { StartFailing(); return; }   // 追加版: 「开始」 on day 7 starts the show's second part
        if (ShowTakesButton(_pause)) return;
        if (_game.TurningActive) { StuckOpening(); return; }
        if (_readyToStart)
        {
            _readyToStart = false;
            _clock.Play(ClockFace.Beat.Start);
            if (Experiment) _sound.Play(Sfx.E1);   // the recording's beep (阶段一)
        }
        else if (!_game.Level.CanPause)
        {
            Refuse(NoPauseLine);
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
        var ids = _game.Campaign.Species.Select(s => PlantInfo.ArtOf(_game, s.Id)).Distinct().ToList();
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
        if (ShowTakesButton(_speed, inNormal: false)) return;
        if (_game.TurningActive) { StuckOpening(); return; }
        _speedIndex = (_speedIndex + 1) % Speeds.Length;
        _sound.Play(Sfx.E3);
        // 监控画面案 ⑤ setting: changing speed closes the cards, except those of lit plants.
        if (Ui.CloseCardsOnSpeedChange)
        {
            _pinned.RemoveAll(slot => !PlantLit(slot));
        }
        Refresh();
    }

    /// <summary>Right click anywhere: drop what is selected (seed, shovel or move, bud); with nothing selected, close the cards.</summary>
    public override void _Input(InputEvent input)
    {
        if (input is InputEventMouseButton { Pressed: true } or InputEventKey { Pressed: true }) _idle = 0;
        if (ShellOpen) return;
        if (ShowDoubleClick(input)) { GetViewport().SetInputAsHandled(); return; }
        if (input is not InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true }) return;
        if (_story.Running || _game.Status != LevelRunStatus.Playing) return;
        GetViewport().SetInputAsHandled();
        if (TutorialBlocking) return;   // the tutorial takes only what its step asks for
        if (CancelSelection()) _sound.Play(Sfx.F3);
        Refresh();
    }

    private bool CancelSelection()
    {
        if (_sowing || _shoveling || _picking || _movingFrom >= 0 || _givingFrom >= 0)
        {
            _sowing = _shoveling = _picking = false;
            _movingFrom = _givingFrom = -1;
            return true;
        }
        if (_pinned.Count == 0) return false;
        _pinned.Clear();
        return true;
    }

    public bool SelectingForTest() => _sowing || _shoveling || _picking || _movingFrom >= 0 || _givingFrom >= 0;

    public override void _UnhandledKeyInput(InputEvent input)
    {
        if (input is not InputEventKey { Pressed: true, Echo: false } key) return;
        Key control = key.PhysicalKeycode == Key.None ? key.Keycode : key.PhysicalKeycode;
        if (OS.IsDebugBuild() && !TutorialBlocking)   // 12-10 受控引导里调试键也不放行
        {
            // F3 draws every plant as the next art set; Ctrl+1 … Ctrl+0 jump to a day.
            if (control == Key.F3) { CycleSpecies(); return; }
            if (control.ToString() == _tutorial.RestartKey) { ReopenTutorial(); return; }
            if (key.CtrlPressed && control is >= Key.Key0 and <= Key.Key9)
            {
                JumpToDay(control == Key.Key0 ? 10 : (int)(control - Key.Key0));
                GetViewport().SetInputAsHandled();
                return;
            }
            // Days past 10: Ctrl+- is day 11, Ctrl+= is day 12.
            if (key.CtrlPressed && (control == Key.Minus || control == Key.Equal))
            {
                JumpToDay(control == Key.Minus ? 11 : 12);
                GetViewport().SetInputAsHandled();
                return;
            }
        }
        if (UnlockKey(control)) { GetViewport().SetInputAsHandled(); return; }   // 12-08 过关解锁卡
        if (ShellKey(control)) { GetViewport().SetInputAsHandled(); return; }
        if (ShowKey(control)) { GetViewport().SetInputAsHandled(); return; }
        if (GuideContinueKey(control)) { GetViewport().SetInputAsHandled(); return; }   // 12-10: 阅读步按任意键继续，这一下不传给游戏
        if (_story.Running)
        {
            // 转折: the lamp has stopped; Q/E only make the stuck sound.
            if (control is Key.Q or Key.E) _sound.Play(Sfx.B3h);
            // 12-07: every scene can be skipped with a key as well as a click.
            if (control is Key.Space or Key.Enter or Key.Escape) { _story.Skip(); GetViewport().SetInputAsHandled(); }
            return;
        }
        if (control == Key.Space && SpacePause()) { GetViewport().SetInputAsHandled(); return; }
        if (_game.Status != LevelRunStatus.Playing || _paused) return;
        if (!GuideAllowsKey(control)) { GetViewport().SetInputAsHandled(); return; }
        if (_game.TurningActive) { StuckOpening(); GetViewport().SetInputAsHandled(); return; }
        if (control is Key.Q or Key.E)
        {
            if (_selectedLamp != 0 && _game.Level.LampControl) return;   // 12-08 欣彤：副光只有一格，转不转看不出来，不做说明
            if (_game.TryRotateLamp(control == Key.E ? 1 : -1)) { _sound.Play(Sfx.B2); Feedback("转灯", 1, LampFeedbackSlot()); GuideLampTurned(); }
            else if (_game.Level.LampControl) LampRefused(0, 0, control == Key.E ? 1 : -1);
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
            if (!TutorialBlocking)   // 受控引导里只认这一个键，不和按着的别的键合成斜步
            {
                if (x == 0) x = Held(Key.D) - Held(Key.A);
                else y = Held(Key.S) - Held(Key.W);
            }
            if (_game.MoveLampBy(_selectedLamp, x, y)) { Feedback("移光", 1, LampFeedbackSlot()); GuideLampMoved(); }
            else if (_game.Level.LampControl) LampRefused(x, y, 0);
        }
        GetViewport().SetInputAsHandled();
    }

    private static int Held(Key key) => Input.IsPhysicalKeyPressed(key) ? 1 : 0;

    /// <summary>
    /// 12-09（Dagaz 1）：空格 = 点「暂停」按钮（开始 / 暂停 / 继续）。走到这里时解锁卡、菜单和设置、过场旁白、CG、
    /// 结算卡都已经先拿走了空格（UnlockKey、ShellKey、_story、CutscenePlayer._Input、Status）。第 7 天起不能暂停：
    /// 时间在走时只回一句置灰按钮悬停时的那句话；还没开始时不替玩家开始。引导步骤没放行空格时空格什么也不做。
    /// True = 空格被这里拿走。
    /// </summary>
    private bool SpacePause()
    {
        if (_game.Status != LevelRunStatus.Playing) return false;
        if (!GuideAllowsKey(Key.Space)) return true;
        if (_game.TurningActive) return true;
        if (!CanPauseLooks)
        {
            if (!_readyToStart) Refuse(NoPauseLine);
            return true;
        }
        ToggleClock();
        return true;
    }

    /// <summary>Tests only: whether the clock is held by the pause button (not the menu, a story or the tutorial).</summary>
    public bool PausedForTest() => _paused;

    /// <summary>
    /// 迭代 7: the light is at the edge (or cannot turn there). It used to say 「卡住了」, the word of the day-7
    /// lamp; now the shaft nudges toward the wall and springs back (UpdateBeam eases it home), with the
    /// refused click and a plain line. Like a cursor bumping the end of a list (《Into the Breach》、《Mini Motorways》
    /// answer every refused input on the spot, never silently).
    /// </summary>
    private void LampRefused(int x, int y, int turn)
    {
        _sound.Play(Sfx.B3);
        if (_selectedLamp == 0)
        {
            // 12-09: over the glide the push goes on its own (_nudge), and springs back the same way as before.
            if (turn != 0) { if (_glideLive) _nudgeAngle += turn * .16f; else _beamAngle += turn * .16f; }
            else if (_glideLive) _nudge += new Vector2(x, y).Normalized() * .2f;
            else _beamCenter += new Vector2(x, y).Normalized() * .2f;
        }
        Notify(turn != 0 ? "在边缘处无法旋转" : "灯已到达边缘", Ui.StuckMessageSeconds);
    }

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
        if (ShowTakesButton(_seeds)) return;
        _movingFrom = -1;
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
            var b = ChamberStyle.Button($"Pick_{id}", $"{(id == SpeciesIds.Sun ? PlantInfo.SeedName(_game, id) : PlantInfo.Name(_game, id))} ×{_game.SeedCount(id)}");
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
        if (!GuideAllowsCell(cell)) return;   // 12-10 受控引导：只有这一步点名的格子能点
        if (_game.Status != LevelRunStatus.Playing || _story.Running) return;
        if (ShowPit(cell)) return;   // 追加版: in the day-7 show a click only opens a card
        // While the lamp is stuck a click on a plant still opens its card (cards open only on a click).
        if (_game.TurningActive && _givingFrom < 0 && _game.AnchorOf(cell) < 0) { StuckOpening(); return; }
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
        bool onColumn = _game.Slots[slot] is { Species: SpeciesIds.Bamboo } && _game.Campaign.Get(_sowSpecies).OnColumn;
        if (_sowing && !onColumn && _game.IsPitEmpty(cell) && !_game.AllowsSeed(cell, _sowSpecies))
        {
            Refuse(_game.IsReserved(cell) ? "标记格：这里只能种窜天竹" : "今天的窜天竹要种在标记格上");
            Refresh();
            return;
        }
        if (_game.IsPitEmpty(cell) || (_sowing && onColumn))
        {
            // 12-09（Dagaz 2 / 蛋包饭 12）：暂停时也能播种（以前这里回「已暂停。点「继续」后可以播种。」）。规则层马上生效，时间不走。
            bool sown = false;
            if (!_sowing) Refuse("先点左下角的种子，再点要播种的空坑。");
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
                : _game.Campaign.Get(_sowSpecies).OnColumn ? (_game.VineNeedsColumn(_sowSpecies) ? "菩提藤只能种在竹柱脚下。" : "只能种在有窜天竹的格子上。")
                : "这里放不下。");
            // Sowing does not open a card each time; clicking a pit otherwise does.
            if (!sown && !_game.IsPitEmpty(cell)) Pin(slot);
            else if (!sown) Pin(cell);
        }
        else
        {
            if (_sowing && _game.IsReserved(cell) && _sowSpecies == SpeciesIds.Bamboo) Refuse("标记格被占了，先把它搬走。");
            else if (_game.Remains[slot] != null && _sowing) Refuse(_game.Relocating ? "格子被占，先把它搬走。" : "格子被占，先用铲子铲除。");
            else
            {
                _sowing = false;
                _messageTime = 0;
            }
            Pin(slot);
        }
        Refresh();
    }

    /// <summary>搬家 (第 7 天起): the first click picks a plant or remains up, the second puts it into an empty cell, or (relocation.swap) swaps it with another plant or remains.</summary>
    private void Move(int cell)
    {
        int cost = _game.RelocateCost;
        bool swap = _game.Campaign.Relocation is { Swap: true };
        if (_paused) Refuse("已暂停。点「继续」后可以搬家。");
        else if (_movingFrom < 0)
        {
            if (_game.IsPitEmpty(cell)) Refuse("先点要搬的植株或残骸。");
            else if (!_game.CanRelocate(cell)) Refuse("窜天竹和竹柱搬不动。");
            else
            {
                _movingFrom = _game.AnchorOf(cell);
                _sound.Play(Sfx.D7);
                Notify(swap ? $"再点一个空格搬过去，或点另一株和 {Plot(_movingFrom)} 交换位置" : $"再点一个空格，把 {Plot(_movingFrom)} 搬过去");
            }
        }
        else if (_game.AnchorOf(cell) == _movingFrom) { _movingFrom = -1; _messageTime = 0; }
        else if (!_game.IsPitEmpty(cell) && !swap) Refuse("只能搬到空格。");
        else if (!_game.IsPitEmpty(cell))
        {
            int other = _game.AnchorOf(cell);
            int swapCost = _game.SwapCost;
            if (!_game.CanRelocate(cell)) Refuse("窜天竹和竹柱不能交换。");
            else if (!_game.CanSwap(_movingFrom, cell)) Refuse(_game.IsReserved(_movingFrom) || _game.IsReserved(other) ? "标记格只能种窜天竹，不能换别的植株上去。" : "这两株换不了位置。");
            else if (_game.TrySwap(_movingFrom, cell))
            {
                Notify($"{Plot(_movingFrom)} 和 {Plot(other)} 已交换位置，花了 {swapCost} 点。");
                _movingFrom = -1;
                _shoveling = false;
            }
            else Refuse($"奖励点不够，这次交换要 {swapCost} 点。");
        }
        else if (!_game.CanRelocateTo(_movingFrom, cell)) Refuse("标记格只能种窜天竹。");
        else if (_game.TryRelocate(_movingFrom, cell))
        {
            Notify($"已从 {Plot(_movingFrom)} 搬到 {Plot(cell)}，花了 {cost} 点。");
            _movingFrom = -1;
            _shoveling = false;
        }
        else Refuse($"奖励点不够，这次搬家要 {cost} 点。");
    }

    private void Shovel(int cell)
    {
        if (_game.Relocating) { Move(cell); return; }
        // 12-09（Dagaz 2）：暂停时也能铲（以前在这里拦下）。
        if (_game.IsPitEmpty(cell)) Refuse("这里没有可铲的东西。");
        else if (_game.Slots[_game.AnchorOf(cell)] is { Column: true }) Refuse("竹柱铲不动。");
        else if (_game.TryShovel(cell))
        {
            Notify($"已铲除 {Plot(cell)}。");
            // 12-09（豪猪 5：铲子用完仍然选中，容易误铲）：铲掉一株就放下铲子；没铲成（空格、竹柱、点数不够）仍拿着。
            // 搬家（第 7 天起）本来就是搬完一次、换完一次就放下（Move）。
            _shoveling = false;
        }
        else Refuse($"奖励点不够，铲子要 {_game.Rules.ShovelCost} 点。");
    }

    private void Harvest(int slot)
    {
        _game.TryHarvest(slot);   // 12-09（Dagaz 2）：暂停时也能收割
        Refresh();
    }

    /// <summary>The card's bud button: the next pit clicked receives the bud.</summary>
    private void StartGiving(int sun)
    {
        if (_paused) { Refuse("已暂停。点「继续」后可以送出花苞。"); return; }
        _movingFrom = -1;
        _givingFrom = sun;
        _sowing = _shoveling = _picking = false;
        _sound.Play(Sfx.J2);
        Notify("点一株植物，把花苞送给它");
        Refresh();
    }

    private void GiveBud(int target)
    {
        int from = _givingFrom;
        _givingFrom = -1;
        if (target == from) { _messageTime = 0; return; }
        if (_game.TryGiveBud(from, target)) _pinned.Remove(from);
        else Refuse("花苞只能送给植物。");
    }

    /// <summary>Tests only: give a bud from one slot to another, as the card button and a click would.</summary>
    public int VineNodesForTest(int slot) => _game.Vines[slot]?.Nodes ?? 0;
    public int SelectedLampForCapture() => _selectedLamp;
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

    /// <summary>Open this pit's card in place of the previous one.</summary>
    private void Pin(int slot)
    {
        bool shown = _open.Contains(slot);
        _pinned.Clear();
        _pinned.Add(slot);
        _open.Clear();
        _open.Add(slot);
        if (!shown) _sound.Play(Sfx.F1);
    }

    private void CloseCard(int slot)
    {
        _pinned.Remove(slot);
        _sound.Play(Sfx.F3);
        Refresh();
    }

    private bool PlantLit(int slot) => _game.CellsOf(slot).Any(_game.IsLit);

    private void CloseAllCards()
    {
        _hoveredCard = -1;
        _pinned.Clear();
    }

    /// <summary>Which pits show a card now: only the clicked ones (监控画面案 ⑤).</summary>
    private HashSet<int> WantedCards()
    {
        var wanted = new HashSet<int>();
        if (_game.Status != LevelRunStatus.Playing || _story.Running) return wanted;   // hidden at the result
        wanted.UnionWith(_pinned.Where(s => !_game.IsPitEmpty(s) || _game.AnchorOf(s) < 0));
        Node? control = GetViewport().GuiGetHoveredControl();
        while (control != null && control is not PlantCard) control = control.GetParent();
        _hoveredCard = control is PlantCard card && card.GetParent() == _cardLayer ? card.Slot : -1;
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
        bool canAct = _game.Status == LevelRunStatus.Playing && !_game.TurningActive && _show == ShowPart.None;
        for (int i = 0; i < _open.Count; i++)
        {
            int slot = _open[i];
            if (!_cards.TryGetValue(slot, out var card))
            {
                card = new PlantCard(slot);
                card.CloseRequested += CloseCard;
                card.HarvestRequested += Harvest;
                card.BudRequested += StartGiving;
                card.DirectionRequested += (slot, dir) => { if (_game.DirectFern(slot, dir)) { Feedback("折光", 1, slot); _sound.Play(Sfx.B2); } Refresh(); };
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
        // 迭代 7: a card is often wider than PlantCard.Width (the form line, the 18 px text of 迭代 6); placed
        // as if it were 270 wide, a card on the left grew back over its own plant (引导 B5、C1、C2).
        cardSize.X = Mathf.Max(PlantCard.Width, cardSize.X);
        Vector2 anchor = _overlay.PlantAnchor(slot);
        var outline = _view.PitOutline(slot);
        float pitLeft = outline.Min(p => p.X), pitRight = outline.Max(p => p.X);
        // The plant stands above its pit and may lean past it (or be turned with the camera): keep clear of it too.
        pitLeft = Mathf.Min(pitLeft, anchor.X - 30);
        pitRight = Mathf.Max(pitRight, anchor.X + 30);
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
        // 卡死兜底 (12-07): also while the day is being set up, as soon as the marker shows — not only once the clock runs.
        if (_readyToStart && _game.Campaign.Relocation?.Unblock is { AtSetup: true }) _game.ResolveDeadlock();
        TakeEvents();
        bool over = _game.Status != LevelRunStatus.Playing;
        var level = _game.Level;
        int number = level.Number;
        bool revealed = number >= 3;
        _cam.Visible = _day.Visible = revealed;
        // 破顶期: nobody sits at the monitor any more; the camera keeps recording by itself.
        bool unattended = !Experiment && !_game.TurningActive && _show == ShowPart.None;   // 追加版: 「AUTO」 shows on the REC mark during the show
        _cam.Text = unattended ? "CAM 02 · AUTO" : "CAM 02";
        _cam.Size = new Vector2(unattended ? 132 : 80, 22);
        _rec.Position = new Vector2(!revealed ? 40 : unattended ? 176 : 112, 18);
        _rec.Modulate = new Color(1, 1, 1, Time.GetTicksMsec() / 600 % 2 == 0 || over ? 1 : .35f);
        RefreshShowRec();   // 追加版: REC flashes twice and turns AUTO when the controls fail
        if (revealed) _day.Text = $"DAY {number:000}";
        _level.Text = $"第 {number} 天";
        RefreshClock();
        RefreshGoal();

        var kinds = SeedKinds();
        string seedName = kinds.Count > 1 ? "种子" : kinds.Count == 1 && kinds[0] != SpeciesIds.Pansy ? PlantInfo.SeedName(_game, kinds[0]) : "种子";
        _seeds.Text = _sowing
            ? $"已选  {PlantInfo.Name(_game, _sowSpecies)} ×{_game.SeedCount(_sowSpecies)}"
            : $"{seedName} ×{SowableSeeds}{(kinds.Count > 1 ? " ▴" : "")}";
        _seeds.Icon = PlantCatalog.Get(_overlay.Species ?? PlantInfo.ArtOf(_game, _sowing ? _sowSpecies : kinds.FirstOrDefault() ?? SpeciesIds.Pansy)).Icon;
        _seeds.Disabled = over || _game.TurningActive || SowableSeeds == 0;   // 12-09: also while paused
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
        _overlay.SelectedLamp = _selectedLamp;
        for (int i = 0; i < _lampButtons.Count; i++)
        {
            _lampButtons[i].Visible = i <= _game.Auxiliary.Count;
            _lampButtons[i].Disabled = !LampLooksFree || over;
            _lampButtons[i].Modulate = !LampLooksFree ? Colors.Gray : i == _selectedLamp ? ChamberStyle.Gold : Colors.White;
        }
        var offer = _game.NextLampOffer;
        _buyLamp.Visible = offer != null && _game.Level.Number >= offer.Day;
        if (offer != null) { _buyLamp.Text = $"副光 {_game.Auxiliary.Count + 1} · {offer.Price} 点"; _buyLamp.Modulate = _game.RewardPoints < offer.Price ? Colors.Gray : Colors.White; }
        _shop.Visible = true;
        _shop.Disabled = over || _paused || _game.TurningActive;
        if (over || _paused || _sowing) _shopRow.Visible = false;   // 12-09: the shop stays shut while paused (not asked for)
        if (_shopRow.Visible)
            foreach (var (id, price) in _game.Campaign.Shop)
            {
                var buy = _shopRow.GetNode<Button>($"Buy_{id}");
                buy.Visible = _game.IsSold(id);   // 折光蕨第 4 天起卖
                buy.Modulate = _game.RewardPoints >= price ? Colors.White : Colors.Gray;
            }
        bool moving = _game.Relocating;
        int toolCost = moving ? _game.RelocateCost : _game.Rules.ShovelCost;
        string tool = moving ? "搬家" : "铲子";
        _shovel.Text = _shoveling ? $"已选  {tool}" : toolCost > 0 ? $"{tool} · {toolCost} 点" : tool;
        _shovel.Disabled = over || _game.TurningActive || _game.RewardPoints < toolCost;   // 12-09: also while paused
        _shovel.TooltipText = moving ? (_game.Campaign.Relocation is { Swap: true } ? "搬到空格，或和另一株交换位置" : "搬到空格") : "";
        _shovel.Visible = true;
        _shovel.AddThemeStyleboxOverride("normal", ChamberStyle.Box(ChamberStyle.Panel, _shoveling ? ChamberStyle.Warn : ChamberStyle.Gold, _shoveling ? 2 : 1));
        if (_shovel.Disabled) _shoveling = false;
        if (!_shoveling) _movingFrom = -1;
        _restart.Disabled = _game.TurningActive;
        _pause.Text = _game.TurningActive ? "暂停" : _readyToStart ? "开始" : _paused ? "继续" : "暂停";
        _pause.Disabled = over || _game.TurningActive || (!_readyToStart && !CanPauseLooks);
        // 最终版: from day 7 the button is greyed while the clock runs; hovering it says what the Esc menu says.
        _pause.TooltipText = !over && !_game.TurningActive && !_readyToStart && !CanPauseLooks ? NoPauseLine : "";
        _speed.Disabled = over || _game.TurningActive;
        _speed.Text = $"{(_game.TurningActive ? level.TurningSpeed : Speeds[_speedIndex]):0.#}×";
        _points.Text = Experiment || _game.RewardPoints > 0 ? $"奖励点 {_game.RewardPoints}" : "";
        RefreshTasks(over);
        _journalText.Text = JournalText();
        LayoutBar();

        _overlay.Sowing = _sowing && !over;
        _overlay.SowSpecies = _sowSpecies;
        _overlay.Shoveling = _shoveling && !over;
        _overlay.Moving = moving;
        _overlay.MovingFrom = _movingFrom;
        _overlay.Giving = _givingFrom >= 0 && !over;
        _overlay.GivingFrom = _givingFrom;
        // Pinned cards can cover the next pit. Keep them pinned while the shovel targets the field.
        _cardLayer.Visible = !_overlay.Shoveling;
        long tc = PerfProbe.Start();
        RefreshCards();
        PerfProbe.Stop("RefreshCards", tc);
        if (!_cardLayer.Visible) _frame.Leaders.Clear();
        _overlay.Marked.Clear();
        _overlay.Marked.UnionWith(_open);
        _overlay.Selected = Selected;
        _overlay.SyncPansyEffects(_game);
        tc = PerfProbe.Start();
        _overlay.Render(_game);
        PerfProbe.Stop("overlay.Render", tc);
        tc = PerfProbe.Start();
        RefreshHint(over);
        RefreshGuide(over);
        RefreshResult(over && !_clock.Flashing && !_resultHeld && !_story.Running && !_overlay.SeedShowRunning);   // 24:00 flashes twice first
        PlaySounds();
        PerfProbe.Stop("提示/引导/结算/声音", tc);
        _frame.QueueRedraw();
    }

    // 迭代 6: the left of the bottom bar. The seeds button used to keep 190 pixels whatever its text, so
    // 「已选  三色堇 ×3」 ran under the shovel; now each button takes its base width or what its text needs,
    // and the next one starts BarGap after it. Laid out again only when a text or a visibility changes.
    private const int SeedsWidth = 190, ShovelWidth = 150;
    private Control _lampRow = null!;
    private string _barKey = "";

    private void LayoutBar()
    {
        string key = $"{_seeds.Text}|{_seeds.Visible}|{_shovel.Text}|{_shovel.Visible}|{_shop.Visible}|{_lampRow.Visible}|{_lampRow.GetChildCount()}";
        if (key == _barKey) return;
        _barKey = key;
        float x = 40;
        foreach (var (control, least) in new (Control, float)[] { (_seeds, SeedsWidth), (_shovel, ShovelWidth), (_shop, ChamberStyle.BarMinWidth), (_lampRow, 0) })
        {
            if (!control.Visible) continue;
            float width = Mathf.Max(least, control.GetCombinedMinimumSize().X);
            control.Position = control.Position with { X = x };
            control.Size = new Vector2(width, ChamberStyle.BarHeight);
            x += width + ChamberStyle.BarGap;
        }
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
            _score.Text = $"生机  {ShownVitality} / {vitality.Min:0.#}";
            _scoreBar.Value = (float)((_showVitality ?? _game.Vitality) / (vitality.Min * 1.2));
            _scoreBar.Mark = 1 / 1.2f;
        }
        else
        {
            _score.Text = other.Count > 0 ? Progress(other[0]) : $"生机  {ShownVitality}";
            // 12-08: the pane is broken but the day goes on to its end — say so instead of 「6 / 6 节」.
            if (other.Count > 0 && other[0].Type == Conditions.BreakPane && _game.IsPaneBroken(other[0].Pane) &&
                _texts.Day(_game.Level.Number).AfterBreak is { Length: > 0 } after)
                _score.Text = after;
            _scoreBar.Value = other.Count > 0 ? (float)ProgressShare(other[0]) : 0;
            _scoreBar.Mark = 1;
        }
        _scoreBar.Fill = _showWarnBar ? ChamberStyle.Warn : null;   // 追加版: the withering drags the bar into the warning colour
        _scoreBar.QueueRedraw();
        _goal.Text = string.Join("　", (vitality != null ? other : other.Skip(1)).Select(Progress)) +
            (vitality == null ? $"{(other.Count > 1 ? "　" : "")}生机 {ShownVitality}" : "");
    }

    /// <summary>
    /// 迭代 13: the day's optional tasks under the goal, in the journal's words (「任务　…　+n 点」); a lost one greyed and
    /// struck through. Stacked goal line → tasks → 奖励点; with no tasks (or interface.taskLine off) the top right is as before.
    /// </summary>
    private void RefreshTasks(bool over)
    {
        var tasks = Ui.TaskLine ? _game.Level.Rewards?.Tasks ?? Enumerable.Empty<ConditionDefinition>() : Enumerable.Empty<ConditionDefinition>();
        var rows = tasks.Select(t => ($"{TaskLabel}　{t.Text ?? Conditions.Describe(t, _game)}　+{t.Points} 点", Conditions.Lost(t, _game))).ToList();
        float height = _tasks.Show($"{_game.Level.Number}", rows, !over);
        // Right under the bar there is no goal line on a 生机 day: keep the tasks a little off the bar.
        float top = _goal.Text.Length > 0 ? _goal.Position.Y + _goal.Size.Y + 2 : _goal.Position.Y + 5;
        _tasks.Position = _tasks.Position with { Y = top };
        _points.Position = _points.Position with { Y = height > 0 ? top + height + 2 : 120 };
        // 12-08: the codex card opens under these lines, not over them.
        float bottom = Math.Max(top + height, _points.Text.Length > 0 && _points.Visible ? _points.Position.Y + _points.Size.Y : 0);
        _codexCard.Top = Math.Max(150, bottom + 10);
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
        // 迭代 14: a dead vine leaves no trace in Vines (it goes with its bamboo too); it read 「还没种」 on the lost day.
        if (_game.DeathsToday.Any(d => d.Species == SpeciesIds.Bodhi)) return $"{PlantInfo.Name(_game, SpeciesIds.Bodhi)}　枯死了";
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
        if (_masked && _showText != null) return ShowJournalText(_showText);   // 追加版: the false 实验日志 of day 7
        var level = _game.Level;
        var lines = new List<string> { $"{_texts.JournalNameOn(level.Number)} · 第 {level.Number} 天{(level.Name != null ? "　" + level.Name : "")}", "" };
        // 迭代 15: 星彤's order (文案定稿 0.7 第一节) — the log head first (目标、失败、时限、光照、新增种子、任务、
        // 雾气释放时间, then the day's own head lines from data/texts.json), the 批注 / 日记正文 last.
        var text = _texts.Day(level.Number);
        var own = text.Journal;
        lines.Add("目标　" + string.Join("，", level.Goal.All.Select(c => Conditions.Describe(c, _game))));
        if (level.Fail.Count > 0) lines.Add("失败　" + string.Join("，", level.Fail.Select(c => Conditions.Describe(c, _game))));
        lines.Add(level.Unlimited ? "时限　不限时" : $"时限　{(_game.Level.ClockHours ?? Ui.HoursPerDay):0} 小时");
        lines.Add($"光照　主光 {level.LightRange} 格，副光 {_game.Auxiliary.Count} 束{(level.LampControl ? "" : "（光线固定）")}");
        var seeds = level.Seeds?.Select(s => $"{PlantInfo.Name(_game, s.Key)} ×{s.Value}").ToList() ?? new List<string> { $"种子 ×{level.AddedSeeds}" };
        if (seeds.Count > 0) lines.Add($"新增种子　{string.Join("、", seeds)}");
        var carried = _game.Campaign.CarrySeeds.Where(id => _game.SeedCount(id) > 0).Select(id => $"{PlantInfo.SeedName(_game, id)} ×{_game.SeedCount(id)}").ToList();
        if (carried.Count > 0) lines.Add($"带来的种子　{string.Join("、", carried)}");
        foreach (var task in level.Rewards?.Tasks ?? Enumerable.Empty<ConditionDefinition>())
            lines.Add($"{TaskLabel}　{task.Text}　+{task.Points} 点");
        if (level.Fog.Count > 0)
            lines.Add("雾气释放时间　" + string.Join(" / ", level.Fog.Select(f => f.Every is { } e ? $"{f.AtHour:00}:00 起每 {e:0} 秒一次" : $"{f.AtHour:00}:00")));
        lines.AddRange(text.Head);
        // 12-08 文案：只在花苞已经会结种子的天说一句；第 8 天那颗灯笼草种子不提前说。
        if (level.BudSeeds is { Chance: > 0 } budSeeds)
            lines.Add($"花苞　没送出的，一天结束时可能结成{PlantInfo.SeedName(_game, budSeeds.Species)}");
        if (_game.GoalPane > 0) lines.Add($"标记格　留给{PlantInfo.Name(_game, SpeciesIds.Bamboo)}，被占着就先搬走");
        if (own.Length == 0) lines.AddRange(level.Journal);
        foreach (var (species, slot, remains) in _game.UnblockedToday)
            lines.Add($"记录　{Plot(slot)} 的{PlantInfo.Name(_game, species)}{(remains ? "残骸" : "")}被清走了。");
        if (own.Length > 0)
        {
            lines.Add("");
            lines.AddRange(own);
        }
        return string.Join("\n", lines);
    }

    /// <summary>The day's game time mapped onto 24 hours (5 s per hour at 120 s), in minutes.</summary>
    private int ClockMinutes()
    {
        double elapsed = _show != ShowPart.None ? _showClockSeconds : _game.ElapsedSeconds;   // 追加版: the show's own clock
        double hours = elapsed / _game.Level.DurationSeconds * (_game.Level.ClockHours ?? Ui.HoursPerDay);
        if (_game.Level.Unlimited) hours %= (_game.Level.ClockHours ?? Ui.HoursPerDay);   // 第 12 天：不限时，钟一圈圈走
        else hours = Math.Clamp(hours, 0, (_game.Level.ClockHours ?? Ui.HoursPerDay));
        return (int)Math.Floor(hours * 60 + 1e-6);
    }

    /// <summary>「06:00」 and its beats: each full hour, the milestone hours, the last hours, the end.</summary>
    private void RefreshClock()
    {
        int minutes = ClockMinutes();
        // 12-10 引导：从问询到交还，时钟的位置写「引导中」，也不响整点。
        bool hide = GuideClockHidden;
        _clock.Visible = !hide;
        _guideClock.Visible = hide;
        if (hide) { _seenHour = minutes / 60; return; }
        int hour = minutes / 60;
        double lateFrom = _game.Level.Unlimited ? double.PositiveInfinity : (_game.Level.ClockHours ?? Ui.HoursPerDay) - Ui.ClockLateHours;
        _clock.Show(minutes, hour >= lateFrom, !_readyToStart || _game.TurningActive, TimeRuns || _game.TurningActive || ShowClockRuns, _paused);
        if (hour > _seenHour)
        {
            ClockFace.Beat beat = hour >= (_game.Level.ClockHours ?? Ui.HoursPerDay) ? ClockFace.Beat.End
                : hour >= lateFrom ? ClockFace.Beat.Late
                : Array.IndexOf(Ui.Milestones, hour) >= 0 ? ClockFace.Beat.Milestone
                : ClockFace.Beat.Hour;
            _clock.Play(beat);
            if (beat == ClockFace.Beat.Late) _sound.Play(Sfx.E4);
        }
        _seenHour = hour;
    }

    /// <summary>The standing keys line; 12-09: 「空格 暂停」 only on days that can pause (and the day-7 show's first parts, which still look like them).</summary>
    private string LampKeysLine => CanPauseLooks ? "WASD 移动光线　Q / E 转向　空格 暂停" : "WASD 移动光线　Q / E 转向";

    private void RefreshHint(bool over)
    {
        if (over || _story.Running) _hint.Text = "";
        else if (_messageTime > 0) _hint.Text = _message;
        else if (_show != ShowPart.None) _hint.Text = _show is ShowPart.Normal or ShowPart.Failing ? LampKeysLine : "";
        else if (_givingFrom >= 0) _hint.Text = "点一株植物，把花苞送给它　右键取消";   // 12-09: the one line that says where to click (no plates on every plant)
        else if (_shoveling && _game.Relocating) _hint.Text = _movingFrom < 0 ? "点要搬的植株或残骸　右键取消"
            : _game.Campaign.Relocation is { Swap: true } ? "点空格搬过去，或点另一株交换位置　右键取消" : "点一个空格搬过去　右键取消";
        else if (_shoveling) _hint.Text = "点植株或残骸铲除　再点铲子取消";
        else if (_picking) _hint.Text = "选一种种子";
        else if (_sowing) _hint.Text = _game.Campaign.Get(_sowSpecies).OnColumn ? "点竹柱，种在它的根部" : "点空坑播种";
        // 12-09: paused, the seeds and the shovel still work (their own lines above); with nothing in hand, say what pausing allows.
        else if (_paused) _hint.Text = "已暂停　可以播种、铲除、收割　空格 继续";
        else if (_game.TurningActive) _hint.Text = "灯无法移动";
        else if (_readyToStart) _hint.Text = _game.Level.LampControl ? "点种子，再点空坑播种" : "点「开始」　灯已经无法移动";
        else _hint.Text = _game.Level.LampControl ? LampKeysLine : "灯无法移动　点阳光花将花苞送给植物";
        _frame.HintHalfWidth = ChamberStyle.Serif.GetStringSize(_hint.Text, HorizontalAlignment.Left, -1, ChamberStyle.BodySize).X * .5f;
    }

    private void RefreshResult(bool over)
    {
        _result.Visible = over && !_ended && !_unlockCard.Showing;   // 12-08: the unlock card stands in for it
        if (!over) return;
        int day = _game.Level.Number;
        bool won = _game.Status == LevelRunStatus.Won;
        bool last = day >= Days.Length;
        _resultTitle.Text = won ? $"第 {day} 天　通过" : $"第 {day} 天　未达标";
        _resultLine.Text = ResultLine(won);
        _resultLine.Visible = _resultLine.Text.Length > 0;
        var goals = _game.Level.Goal.All.Select(c => Conditions.Holds(c, _game)
            ? "✓ " + Conditions.Describe(c, _game)
            : "✗ " + Conditions.Describe(c, _game) + ShortBy(c));
        var failed = _game.Level.Fail.Where(c => Conditions.Holds(c, _game)).Select(c => "✗ " + Conditions.Describe(c, _game));
        _resultSummary.Text = $"生机 {ShownVitality}　　{string.Join("　", failed.Concat(goals))}";
        foreach (Node c in _resultLedger.GetChildren().Concat(_resultTotal.GetChildren()).ToList())
        {
            c.GetParent().RemoveChild(c);
            c.QueueFree();
        }
        if (won)
        {
            // One row per point: 通关, each task (met: gold +n; not met: muted —), the seeds turned into points.
            int pass = _game.Earned.Where(e => e.Text == "通关").Sum(e => e.Points);
            if (pass > 0) LedgerRow(_resultLedger, "完成这一天", $"+{pass}", ChamberStyle.Cream, ChamberStyle.Gold);
            foreach (var t in _game.Level.Rewards?.Tasks ?? Enumerable.Empty<ConditionDefinition>())
            {
                bool met = Conditions.Holds(t, _game);
                LedgerRow(_resultLedger, (met ? "✓ " : "— ") + (Experiment ? "" : TaskLabel + "　") + t.Text, met ? $"+{t.Points}" : "+0",
                    met ? ChamberStyle.Cream : ChamberStyle.Muted, met ? ChamberStyle.Gold : ChamberStyle.Muted);
            }
            var left = _game.Campaign.SeedsPerPoint.Where(rate => _game.SeedCount(rate.Key) > 0)
                .Select(rate => $"{PlantInfo.Name(_game, rate.Key)} {_game.SeedCount(rate.Key)} 颗").ToList();
            int folded = _game.Earned.Where(e => e.Text == "剩余种子").Sum(e => e.Points);
            if (left.Count > 0)
            {
                // 迭代 13: when the kinds don't fit on one line, one kind per line under the first (never 「（1 / 颗/点）」).
                string value = $"+{folded}";
                float room = 680 - 2 * ChamberStyle.ResultPadX - 24 - ChamberStyle.Serif.GetStringSize(value, HorizontalAlignment.Left, -1, 18).X;
                string kinds = string.Join("、", left);
                if (ChamberStyle.Serif.GetStringSize("剩下的种子　" + kinds, HorizontalAlignment.Left, -1, 18).X > room - 4)
                    kinds = string.Join("、\n　　　　　　", left);
                LedgerRow(_resultLedger, $"剩下的种子　{kinds}", value, ChamberStyle.Cream, folded > 0 ? ChamberStyle.Gold : ChamberStyle.Muted);
            }
            // 过关时结出的种子（带到下一天，不折点）: counted in seeds, not points.
            if (_game.MutantSeedsMade > 0)
                LedgerRow(_resultLedger, $"变异种子　{(_game.MutantSeedSlot >= 0 ? $"{Plot(_game.MutantSeedSlot)} 的{PlantInfo.Name(_game, _game.Level.MutantSeed!.From)}结出" : "试验田结出")}，保留到下一天",
                    $"{_game.MutantSeedsMade} 颗", ChamberStyle.Cream, ChamberStyle.Cream);
            if (_game.BudSeedsMade.Seeds > 0)
                LedgerRow(_resultLedger, $"花苞变成{PlantInfo.SeedName(_game, _game.Level.BudSeeds!.Species)}{(_game.BudSeedsMade.Buds > 0 ? $"（{_game.BudSeedsMade.Buds} 个没送出）" : "")}，保留到下一天",
                    $"{_game.BudSeedsMade.Seeds} 颗", ChamberStyle.Cream, ChamberStyle.Cream);
            int earnedPoints = _game.Earned.Sum(e => e.Points);
            if (earnedPoints > 0)
                LedgerRow(_resultTotal, $"获得 {earnedPoints} 奖励点", $"现有 {_game.RewardPoints} 点",
                    ChamberStyle.Gold, ChamberStyle.Cream, labelSize: ChamberStyle.DisplaySize);
        }
        else
            // 迭代 1's record of a lost day. 迭代 2: no points are kept on a lost day, so no point rows.
            foreach (var (label, value) in DayRecord())
                LedgerRow(_resultLedger, label, value, ChamberStyle.Muted, ChamberStyle.Cream, valueLeft: true);
        _resultLedger.Visible = _resultLedger.GetChildCount() > 0;
        _resultTotal.Visible = _resultRules[1].Visible = _resultTotal.GetChildCount() > 0;
        _next.Visible = won && !last;
        _next.Text = $"进入第 {day + 1} 天";
        _resultRecord.Text = won ? "" : string.Join("\n", DayRecord().Select(r => r.Label + "　" + r.Value));
        _resultNote.Text = !won
            ? "重开会回到这一天开始时的样子"
            : _next.Visible
                ? Days[day].ClearField ? "试验田将被清空，下一天正式开始实验" : "下一天保留植株，黑暗清零"
                : "重开会回到这一天开始时的样子";
        _retry.Text = "重开这一天";
        // As tall as its rows, in the middle of the screen.
        _resultCard.Size = new Vector2(680, 0);
        Callable.From(() => _resultCard.Position = ((_result.Size - _resultCard.Size) * .5f).Floor()).CallDeferred();
    }

    private static ColorRect Rule() => new()
    {
        Color = ChamberStyle.Gold with { A = .28f }, CustomMinimumSize = new Vector2(0, 1), MouseFilter = Control.MouseFilterEnum.Ignore
    };

    /// <summary>迭代 2: one ledger row — the label, and its number in the right-hand column (or, for the record of a lost day, its text).</summary>
    private static void LedgerRow(GridContainer grid, string label, string value, Color labelColor, Color valueColor,
        bool valueLeft = false, int labelSize = ChamberStyle.BodySize)
    {
        var l = ChamberStyle.Text("Label", label, labelSize, labelColor);
        var v = ChamberStyle.Text("Value", value, ChamberStyle.BodySize, valueColor);
        l.SizeFlagsHorizontal = valueLeft ? Control.SizeFlags.Fill : Control.SizeFlags.ExpandFill;
        v.SizeFlagsHorizontal = valueLeft ? Control.SizeFlags.ExpandFill : Control.SizeFlags.Fill;
        v.HorizontalAlignment = valueLeft ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        if (valueLeft) { v.AutowrapMode = TextServer.AutowrapMode.WordSmart; v.CustomMinimumSize = new Vector2(380, 0); }
        else { l.AutowrapMode = TextServer.AutowrapMode.WordSmart; l.CustomMinimumSize = new Vector2(380, 0); }
        grid.AddChild(l);
        grid.AddChild(v);
    }

    /// <summary>生机 as shown: rounded down, so 219.6 never reads as a met 220.</summary>
    private string ShownVitality => $"{Math.Floor((_showVitality ?? _game.Vitality) + 1e-9):0}";

    /// <summary>迭代 1（参考《陷阵之志》任务失败时写明差在哪）: how far an unmet goal was, after its ✗.</summary>
    private string ShortBy(ConditionDefinition c) => c.Type switch
    {
        Conditions.Vitality => $"（差 {Math.Max(1, Math.Ceiling(c.Min - _game.Vitality - 1e-9)):0}）",
        Conditions.BreakPane => $"（{TodayBambooNodes()} / {_game.Campaign.Panes.FirstOrDefault(p => p.Id == c.Pane)?.Nodes ?? 0} 节）",
        Conditions.BambooNodes => $"（长到 {_game.MostNodes(c.Species ?? SpeciesIds.Bamboo)} 节）",
        Conditions.VineReachesLamp => $"（{VineProgress()}）",
        _ => "",
    };

    /// <summary>迭代 1: a lost day, in the record's own words — only what the camera saw, no advice.</summary>
    private List<(string Label, string Value)> DayRecord()
    {
        var rows = new List<(string, string)>();
        // 迭代 2: one fact per row of the ledger.
        if (_deathsToday.Count > 0)
        {
            var (slot, species) = _deathsToday[0];
            rows.Add(("死了", $"{_deathsToday.Count} 株，最先是 {Plot(slot)} 的{PlantInfo.Name(_game, species)}" +
                (_fogDeathsToday > 0 ? $"，{_fogDeathsToday} 株死在雾里" : "")));
        }
        if (_wiltsToday > 0) rows.Add(("蔫过", $"{_wiltsToday} 次"));
        if (rows.Count == 0) rows.Add(("这一天", "没有植株蔫，也没有死"));
        // Seeds still in hand: by kind, so day 8's unsown 窜天竹 reads as clearly as day 4's pansies.
        var left = _game.Campaign.Species.Where(s => _game.SeedCount(s.Id) > 0)
            .Select(s => $"{PlantInfo.Name(_game, s.Id)} {_game.SeedCount(s.Id)} 颗").ToList();
        if (left.Count > 0) rows.Add(("没种下的种子", string.Join("、", left)));
        return rows;
    }

    // ---- Events: sounds, messages, story (音效案 1.2, 关卡设计 转折) -----------------------------

    private (int, int) LampCell() =>
        ((int)MathF.Round(_game.LampPosition.X), (int)MathF.Round(_game.LampPosition.Y));

    private int LampFeedbackSlot()
    {
        var target = _selectedLamp == 0 ? _game.MainTarget : _game.Auxiliary[_selectedLamp - 1].Target;
        return target.X < 0 || target.Y < 0 || target.X >= _game.GridSize || target.Y >= _game.GridSize
            ? -1 : (int)target.Y * _game.GridSize + (int)target.X;
    }

    private void Feedback(string kind, int tier, int slot)
    {
        if (_seenFeedback.Add(kind)) tier = Math.Min(3, tier + 1);
        bool settlement = kind is nameof(LevelEventKind.DayWon) or nameof(LevelEventKind.DayLost);
        if (tier == 3 && !settlement && _heavyToday >= Ui.HeavyFeedbackPerDay - 1) tier = 2;
        float duration = tier switch { 1 => Ui.LightFeedbackSeconds, 2 => Ui.MediumFeedbackSeconds, _ => Ui.HeavyFeedbackSeconds };
        if (!_overlay.Pulse(tier, slot, duration, kind == "扩建")) return;
        if (tier >= 2)
        {
            _hudFeedback?.Kill();
            _score.Modulate = ChamberStyle.Gold;
            _hudFeedback = CreateTween();
            _hudFeedback.TweenProperty(_score, "modulate", Colors.White, duration);
        }
        if (tier == 3) { _heavyToday++; _sound.Accent(duration); }
    }

    // 迭代 2: where harvested seeds fly to (the icon on the seed button), and its little jump when they land.
    private Vector2 SeedButtonTarget() => _seeds.GlobalPosition + new Vector2(24, _seeds.Size.Y * .5f);
    private Tween? _seedPop;
    private void SeedButtonPop()
    {
        _seedPop?.Kill();
        _seeds.PivotOffset = _seeds.Size * .5f;
        _seeds.Scale = new Vector2(1.07f, 1.07f);
        _seedPop = CreateTween();
        _seedPop.TweenProperty(_seeds, "scale", Vector2.One, .22).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
    }

    /// <summary>Screenshots only (tests/capture_iterate02.gd): the action feedback of a harvest, a sowing and a stage grown, at once.</summary>
    public void FeedbackShowcaseForTest()
    {
        var lived = Enumerable.Range(0, _game.SlotCount).Where(s => _game.Slots[s] is { Column: false } p && p.Species != SpeciesIds.Bamboo && _game.AnchorOf(s) == s).ToList();
        var empty = Enumerable.Range(0, _game.SlotCount).Where(s => _game.IsPitEmpty(s)).ToList();
        if (lived.Count > 0) _overlay.Harvested(lived[0], _game.Slots[lived[0]]!.Species, 3, SeedButtonTarget(), SeedButtonPop);
        if (lived.Count > 1) _overlay.Grew(lived[^1], true);
        if (empty.Count > 0) _overlay.Landed(empty[0]);
    }

    private void TakeEvents()
    {
        foreach (var e in _game.TakeEvents())
        {
            _eventLog.Add(e.Kind.ToString());
            GuideEvent(e);
            if (_eventLog.Count > 300) _eventLog.RemoveRange(0, 100);
            int tier = e.Kind switch
            {
                LevelEventKind.DayWon or LevelEventKind.DayLost or LevelEventKind.PaneBroken
                    or LevelEventKind.VineReachedLamp or LevelEventKind.FogStarted or LevelEventKind.FogCleared => 3,
                LevelEventKind.BudMade when _game.Level.Number == 6 => 3,
                LevelEventKind.NodeGrown when _game.Level.Number == 5 && e.Value == 4 => 3,
                LevelEventKind.LampStuck => 1,
                LevelEventKind.Planted or LevelEventKind.Shovelled or LevelEventKind.Moved or LevelEventKind.RemainsCleared or LevelEventKind.Harvested => 1,
                _ => 2
            };
            string kind = e.Kind is LevelEventKind.Planted or LevelEventKind.StageUp ? $"{e.Kind}/{e.Species}/{e.Value}" : e.Kind.ToString();
            Feedback(kind, tier, e.Slot);
            switch (e.Kind)
            {
                case LevelEventKind.Moved: _sound.Play(Sfx.D8); _sound.Play(Sfx.D3); _overlay.Landed(e.Slot); break;
                case LevelEventKind.Planted: _sound.Play(Sfx.D3); _overlay.Landed(e.Slot); break;
                case LevelEventKind.StageUp:
                    _overlay.Grew(e.Slot, e.Value == (int)GrowthStage.Mother);
                    // C1 a little higher at each stage (音效案: 越高音高越高).
                    if (e.Value == (int)GrowthStage.Mother) _sound.Play(Sfx.C2);
                    else _sound.Play(Sfx.C1, 1 + .06f * (e.Value - 1));
                    break;
                case LevelEventKind.Wilted: _wiltsToday++; _sound.Play(Sfx.C3); break;
                case LevelEventKind.Recovered: _sound.Play(Sfx.C4); break;
                case LevelEventKind.Died:
                    _sound.Play(Sfx.C5);
                    // 迭代 1: on a crowded field a death was easy to miss; say where, in the hint line.
                    _deathsToday.Add((e.Slot, e.Species ?? ""));
                    if (_fogOn) _fogDeathsToday++;
                    // 迭代 9: was `!_guided`, which hid it in every normal run; meant 「引导进行中不出」.
                    if (_step < 0 && e.Slot >= 0 && e.Species != null) Notify($"{Plot(e.Slot)} 的{PlantInfo.Name(_game, e.Species)}死了。");
                    break;
                case LevelEventKind.RemainsCleared: _sound.Play(Sfx.C6); break;
                case LevelEventKind.SeedMade: _sound.Play(Sfx.D5); _sound.Play(Sfx.D6); break;
                case LevelEventKind.Harvested:
                    _sound.Play(Sfx.D9);
                    _sound.Play(Sfx.D6);   // the seeds land on the seed button
                    if (e.Species != null) _overlay.Harvested(e.Slot, e.Species, e.Value, SeedButtonTarget(), SeedButtonPop);
                    Notify($"已收割 {Plot(e.Slot)}，得到 {e.Value} 颗{PlantInfo.Name(_game, e.Species!)}种子。");
                    break;
                case LevelEventKind.Shovelled: _sound.Play(Sfx.D8); break;
                case LevelEventKind.BudMade: _sound.Play(Sfx.J1); break;
                case LevelEventKind.BudGiven: _overlay.FlyBud(e.Value, e.Slot); _overlay.TookBud(e.Slot); _sound.Play(Sfx.J3); _sound.Play(Sfx.J4); Notify($"花苞送到了 {Plot(e.Slot)}。"); break;
                case LevelEventKind.NodeGrown: _sound.Play(Sfx.K2, Math.Min(1.3f, 1 + .03f * e.Value)); break;   // higher node, higher note
                case LevelEventKind.PaneBroken:
                    _view.RecenterCamera();   // the sunlight lands somewhere on the field: show all of it
                    // 碎了，光才下来: the glass first, the sunlight 0.6 s later.
                    _sound.Play(Sfx.K3);
                    GetTree().CreateTimer(.6).Timeout += () => _sound.Play(Sfx.K4);
                    Notify($"第 {e.Value} 块玻璃碎了，一束光洒落下来。");
                    CutsceneOnBreak();   // 12-08: CG3 after the first pane's breaking, then the day goes on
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
                case LevelEventKind.FogStarted: _fogOn = true; _sound.SetLoop(Sfx.G2, true); break;
                case LevelEventKind.FogCleared: _fogOn = false; _sound.SetLoop(Sfx.G2, false); _sound.Play(Sfx.G3); break;
                case LevelEventKind.LampStuck:
                    _sound.Play(Sfx.B3h);
                    Notify("灯无法移动", Ui.StuckMessageSeconds);
                    break;
                case LevelEventKind.Unblocked:
                    _sound.Play(Sfx.C6);
                    if (!_guided) Notify($"{Plot(e.Slot)} 的{PlantInfo.Name(_game, e.Species!)}{(e.Value == 1 ? "残骸" : "")}被清走了。把标记格上的搬过去。");
                    break;
                case LevelEventKind.FormTurned: _sound.Play(Sfx.M1); PansyTurned?.Invoke(e.Slot, (PansyForm)e.Extra, (PansyForm)e.Value); break;
                case LevelEventKind.MutantSeedMade:
                    _sound.Play(Sfx.M4);
                    _overlay.ShowMutantSeed(e.Slot, _seeds.GlobalPosition + new Vector2(24, _seeds.Size.Y * .5f));
                    MutantSeedMade?.Invoke(e.Slot, e.Value);
                    break;
                case LevelEventKind.BudsBecameSeeds:
                    _sound.Play(Sfx.M4);
                    _overlay.ShowBudSeeds(e.Slot);
                    BudsBecameSeeds?.Invoke(e.Slot, e.Extra, e.Value);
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
        CutsceneHoldsResult();   // 12-08: a CG3 still to come (the pane broke in the day's last moment) plays before the card
        if (!won) { _sound.Play(Sfx.E6); _sound.Settle(); return; }
        RecordBest(day);
        if (last) { Ending(); return; }
        if (nextPhase == LevelPhases.Pull && _game.Level.Phase != LevelPhases.Pull) { FirstSightOfLamp(); return; }
        if (Days[day].TurningSpeed > 0) { ExperimentDone(); return; }
        WonSound();
    }

    /// <summary>
    /// The result of a won day: E5, then (最终版) one small bell for each 任务 / 约定 met, on the card itself.
    /// </summary>
    private void WonSound()
    {
        _sound.Play(Sfx.E5);
        _sound.Settle();
        int met = _game.Level.Rewards?.Tasks.Count(t => Conditions.Holds(t, _game)) ?? 0;
        // 追加版（测试收尾）: the bells belong to this result only. A jump, restart or next day within the 1.5 s used to let
        // them ring on the next won result as well (sound_days heard day 3's bells on day 5).
        int result = _resultBells;
        for (int i = 0; i < met; i++)
            GetTree().CreateTimer(.7 + .28 * i).Timeout += () => { if (_game.Status == LevelRunStatus.Won && result == _resultBells) _sound.Play(Sfx.M3); };
    }

    /// <summary>Counts the days set up (ResetInterface): a result's pending bells check it is still theirs.</summary>
    private int _resultBells;

    /// <summary>第 6 天 24:00：日志「实验成功」，然后正常结算。</summary>
    private void ExperimentDone()
    {
        _resultHeld = true;
        CloseAllCards();
        _sound.Resume();
        _story.Play(new[]
        {
            new StoryScene.Step(3.5, "实验成功。", new Color(0, 0, 0, .25f), Enter: () => _sound.Play(Sfx.H1)),
        }, () =>
        {
            _resultHeld = false;
            WonSound();
        });
    }

    /// <summary>
    /// 第 7 天开场触发后：灯停住 →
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
            new StoryScene.Step(4, "灯慢慢停住了。", new Color(0, 0, 0, .35f), Enter: () => _sound.Play(Sfx.H2)),
            new StoryScene.Step(4, "信号中断", clear, Noise: true, Enter: () => _sound.Play(Sfx.H3)),
            // H4: no sound here, only the music falling silent; day 7 brings stage two in (1.5 s fade).
            new StoryScene.Step(5, "现在，轮到你了", Colors.Black, Big: true, Enter: () => _sound.SilenceMusic(1)),
        }, () =>
        {
            _game.FinishTurning();
            ResetInterface();
            _sound.Resume();
            _sound.SetStage(MusicStage);
            PhaseShift();
        });
    }

    /// <summary>
    /// 实验期 → 破顶期 (12-07): out of the black the picture comes back from the plants' side — the camera sinks to
    /// the breakthrough's view and the monitor finish eases off. One move, a few seconds (interface.phaseShiftSeconds),
    /// a click or a key skips it; then the player has the day.
    /// </summary>
    private void PhaseShift()
    {
        static float Smooth(float t) => t * t * (3 - 2 * t);
        void At(float t)
        {
            _view.Stance = Smooth(t);
            _overlay.SetFeedLive(Smooth(t) * Ui.BreakthroughLive);
        }
        _sound.Play(Sfx.M5);   // 最终版: one drop in the plant-sized room as the picture comes back
        if (Ui.PhaseShiftSeconds <= 0) { At(1); Signal("turningDone"); return; }
        _story.Play(new[] { new StoryScene.Step(Ui.PhaseShiftSeconds, "", new Color(0, 0, 0, 0), Animate: At, FromCover: Colors.Black) },
            () => Signal("turningDone"));
    }

    /// <summary>第 11 天最后一块玻璃碎了：镜头第一次看见灯，然后结算。</summary>
    private void FirstSightOfLamp()
    {
        _resultHeld = true;
        _sound.Resume();
        _story.Play(new[]
        {
            new StoryScene.Step(1, "", new Color(1, .97f, .88f, .8f)),   // K4 came with the broken pane
            new StoryScene.Step(4.5, "最后一块玻璃碎了。植物们第一次看见了灯。", new Color(0, 0, 0, .3f), Animate: _view.LookUp),
        }, () =>
        {
            _resultHeld = false;
            WonSound();
        });
    }

    /// <summary>第 12 天：藤缠住灯 → 拉灯 → 光铺满 → 镜头拉高看见实验室→ 结束画面。</summary>
    private void Ending()
    {
        // 追加版: the lamp really comes down and the camera goes round the field (ChamberGame.Ending.cs).
        if (EndingPullOn) { EndingWithPull(); return; }
        _resultHeld = true;
        CloseAllCards();
        _sound.Resume();
        _story.Play(new StoryScene.Step?[]
        {
            // 12-07: the camera follows the vine up to the lamp it holds (BambooRig), then the lamp comes down with it.
            new StoryScene.Step(5, "藤缠住了灯。", new Color(0, 0, 0, .12f), Enter: () => _sound.Play(Sfx.L3), Animate: t => _overlay.EndingRig?.EndingGaze(t)),
            new StoryScene.Step(3.5, "灯被拉了下来。", new Color(1, .95f, .82f, .55f), Enter: () => _sound.Play(Sfx.L4),
                Animate: t => { if (_overlay.EndingRig is { } rig) rig.EndingPull(t); else _view.PullBack(t * .5f); }, FromCover: new Color(0, 0, 0, .12f)),
            new StoryScene.Step(3.5, "光铺满了整个穹顶。", new Color(1, .97f, .9f, .9f), Animate: t => _view.PullBack(.5f + t * .5f), FromCover: new Color(1, .95f, .82f, .55f)),
            // 12-09（Xingtong 12）：「这里是一间实验室。」 removed; the pale picture stays about 2 s without words.
            new StoryScene.Step(2, "", new Color(.9f, .92f, .95f, .95f), Enter: () => { _sound.SetLoop(Sfx.A3, false); _sound.SetLoop(Sfx.L5, true); }),
            // 迭代 8: a quiet close — black, two lines in the record's voice, the name, back to the title (no credits yet).
            new StoryScene.Step(2.5, "", Colors.Black, FromCover: new Color(.9f, .92f, .95f, .95f), Enter: () => { _ended = true; _sound.Settle(); RecordFinished(); }),
            EndingCutsceneStep(),   // 12-08 CG4 (null when off)
            new StoryScene.Step(5.5, EndingLines[0], Colors.Black, Centered: true),
            new StoryScene.Step(4.5, EndingLines[1], Colors.Black, Centered: true),
            new StoryScene.Step(1e9, "一束光线", Colors.Black, Big: true, Spaced: true, Note: _guided ? "点一下回到标题" : "点一下从第 1 天重新开始", NoteAfter: 2.5),
        }.OfType<StoryScene.Step>(), () =>
        {
            _sound.SetLoop(Sfx.L5, false);
            if (_guided) ShowTitle(firstTime: false);
            else JumpToDay(1, fresh: true);
        });
    }

    /// <summary>迭代 8: the two lines after the ending (文案定稿 第四节).</summary>
    public static readonly string[] EndingLines = { "植物日记 · 第 12 天\n灯不在原来的位置了。", "这之后，没有新的记录。" };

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
