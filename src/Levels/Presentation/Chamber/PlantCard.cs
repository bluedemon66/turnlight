using System;
using Godot;
using OneBeam.Levels.Domain;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>
/// One info card for one pit (监控画面案 ⑤). Several can be open at once; ChamberGame decides
/// which are open, places them and draws their leader lines. The panel captures field clicks while its buttons handle card actions.
/// </summary>
public partial class PlantCard : PanelContainer
{
    public const float Width = 270;

    public event Action<int>? CloseRequested;
    public event Action<int>? HarvestRequested;
    public event Action<int>? BudRequested;

    public event Action<int, BeamDirection>? DirectionRequested;
    private readonly HBoxContainer _directions = new();

    public int Slot { get; }

    private readonly Label _title, _state, _note, _growth, _darkness;
    private readonly MeterBar _growthBar, _darkBar;
    private readonly Control _rows;
    private readonly Button _close, _harvest, _bud;
    private readonly Label _extra;

    public PlantCard(int slot)
    {
        Slot = slot;
        Name = $"Card{slot}";
        MouseFilter = MouseFilterEnum.Stop;
        AddThemeStyleboxOverride("panel", ChamberStyle.PanelBox(ChamberStyle.Panel with { A = .86f }, ChamberStyle.Gold));
        var box = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        box.AddThemeConstantOverride("separation", 4);
        AddChild(box);

        var head = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        head.AddThemeConstantOverride("separation", 0);   // the title and state run on as one line
        box.AddChild(head);
        _title = ChamberStyle.Text("CardTitle", "", ChamberStyle.TitleSize, ChamberStyle.Cream);
        _state = ChamberStyle.Text("CardState", "", ChamberStyle.TitleSize, ChamberStyle.Cream);
        head.AddChild(_title);
        head.AddChild(_state);
        // 迭代 6: at least RowGap before the close button (「受光」 used to touch the ×).
        head.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(ChamberStyle.RowGap, 0), MouseFilter = MouseFilterEnum.Ignore });
        _close = SmallButton("Close", "×", ChamberStyle.BodySize);
        _close.TooltipText = "关闭信息卡";
        _close.Pressed += () => CloseRequested?.Invoke(Slot);
        head.AddChild(_close);

        _note = ChamberStyle.Text("CardNote", "", ChamberStyle.SmallSize, ChamberStyle.Muted);
        box.AddChild(_note);
        box.AddChild(new HSeparator { Modulate = ChamberStyle.GoldDim, MouseFilter = MouseFilterEnum.Ignore });
        var rows = new VBoxContainer { Name = "Rows", MouseFilter = MouseFilterEnum.Ignore };
        rows.AddThemeConstantOverride("separation", 3);
        box.AddChild(rows);
        _rows = rows;
        _growth = ChamberStyle.Text("Growth", "", ChamberStyle.BodySize, ChamberStyle.Cream);
        _growthBar = new MeterBar { CustomMinimumSize = new Vector2(0, 6) };
        _darkness = ChamberStyle.Text("Darkness", "", ChamberStyle.BodySize, ChamberStyle.Cream);
        _darkBar = new MeterBar { CustomMinimumSize = new Vector2(0, 6), Fill = ChamberStyle.Cream with { A = .75f } };
        rows.AddChild(_growth);
        rows.AddChild(_growthBar);
        rows.AddChild(new Control { CustomMinimumSize = new Vector2(0, 4), MouseFilter = MouseFilterEnum.Ignore });
        rows.AddChild(_darkness);
        rows.AddChild(_darkBar);
        rows.AddChild(new Control { CustomMinimumSize = new Vector2(0, 2), MouseFilter = MouseFilterEnum.Ignore });
        _extra = ChamberStyle.Text("CardExtra", "", ChamberStyle.SmallSize, ChamberStyle.Muted);
        rows.AddChild(_extra);

        _harvest = SmallButton("Harvest", "", ChamberStyle.SmallSize);
        _harvest.Pressed += () => HarvestRequested?.Invoke(Slot);
        box.AddChild(_harvest);
        _bud = SmallButton("Bud", "", ChamberStyle.SmallSize);
        _bud.Pressed += () => BudRequested?.Invoke(Slot);
        box.AddChild(_bud);
        foreach (var (direction, label) in new[] { (BeamDirection.North,"上"), (BeamDirection.South,"下"), (BeamDirection.West,"左"), (BeamDirection.East,"右") })
        {
            var button = SmallButton(direction.ToString(), label, ChamberStyle.SmallSize);
            button.Pressed += () => DirectionRequested?.Invoke(Slot, direction);
            _directions.AddChild(button);
        }
        box.AddChild(_directions);
    }

    private static Button SmallButton(string name, string text, int size)
    {
        var b = ChamberStyle.Button(name, text, size);
        foreach (var state in new[] { "normal", "hover", "pressed", "disabled" })
            if (b.GetThemeStylebox(state) is StyleBoxFlat flat)
            {
                var small = (StyleBoxFlat)flat.Duplicate();
                small.ContentMarginLeft = small.ContentMarginRight = 8;
                small.ContentMarginTop = small.ContentMarginBottom = 1;
                b.AddThemeStyleboxOverride(state, small);
            }
        b.CustomMinimumSize = new Vector2(28, 28);
        b.MouseFilter = MouseFilterEnum.Stop;
        return b;
    }

    /// <summary>Show what is in the pit now (a plant, a column and its vine, remains, or nothing).</summary>
    public void Fill(LevelSimulation game, string plot, bool canAct)
    {
        int anchor = game.AnchorOf(Slot) >= 0 ? game.AnchorOf(Slot) : Slot;
        var plant = game.Slots[anchor];
        var remains = game.Remains[anchor];
        _directions.Visible = canAct && game.CanDirectFern(anchor);
        if (_directions.Visible) foreach (Button button in _directions.GetChildren())
            button.Modulate = button.Name.ToString() == plant?.FernDirection?.ToString() ? ChamberStyle.Gold : Colors.White;
        _state.AddThemeColorOverride("font_color", ChamberStyle.Cream);
        if (plant == null)
        {
            _title.Text = remains != null ? $"{plot} · {PlantInfo.Name(game, remains.Species)}残骸" : $"{plot} · 空坑";
            _state.Text = "";
            _note.Text = remains != null
                ? RemainsNote(game, remains)
                : game.IsReserved(Slot) ? "标记格：这里只能种窜天竹"
                : game.Level.Phase != LevelPhases.Experiment && game.NextSeed() == null ? "当前没有种子"
                : game.CanSow(SpeciesIds.Bodhi) && !System.Linq.Enumerable.Any(game.Campaign.Species, s => !s.OnColumn && game.CanSow(s.Id)) ? (game.VineNeedsColumn(SpeciesIds.Bodhi) ? "菩提藤只能种在竹柱脚下" : "菩提藤只能种在有窜天竹的格子上")
                : game.NextSeed() != null ? "选种子后点这里播种" : "没有可用种子";
            _note.Visible = true;
            _harvest.Visible = _bud.Visible = false;
            _rows.Visible = false;
            return;
        }
        // A column shows its vine when one climbs it.
        var shown = game.Vines[anchor] is { } vine ? vine : plant;
        string name = PlantInfo.Name(game, shown.Species);
        var tier = game.LightAt(anchor);
        bool lit = tier >= LightTier.Normal;
        if (plant.Column && shown == plant)
        {
            _title.Text = $"{plot} · {name}竹柱 · ";
            _state.Text = $"{plant.Nodes} 节";
            _note.Text = "顶破了玻璃　不再变暗" + (game.Campaign.Get(SpeciesIds.Bodhi) is var b && game.SeedCount(b.Id) > 0 ? $"\n可以在根部种{PlantInfo.Name(game, b.Id)}" : "");
            _note.Visible = true;
            _harvest.Visible = _bud.Visible = false;
            _rows.Visible = false;
            return;
        }
        var rule = game.Rules.Stages[(int)shown.Stage];
        _title.Text = $"{plot} · {name} · {LevelDish.StageName(shown.Stage)} · ";
        _state.Text = shown.Wilted ? "打蔫" : tier switch { LightTier.Strong => "受光", LightTier.Normal => "普通光", LightTier.Weak => "弱光", _ => "背光" };
        if (shown.Wilted) _state.AddThemeColorOverride("font_color", ChamberStyle.Warn);
        _note.Text = shown.Wilted ? "生机减半　停止生长" : "";
        // 三色堇母体: its form and what the form does (蔫时借光、挡雾失效，也不轮换).
        if (shown == plant && game.FormOf(anchor) is { } form)
            _note.Text = shown.Wilted
                ? $"生机减半　停止生长\n{PlantInfo.FormName(form)}　蔫的时候不轮换{(form == PansyForm.Green ? "" : "，效果失效")}"
                : $"{PlantInfo.FormName(form)}　{PlantInfo.FormEffect(form)}";
        _note.Visible = _note.Text.Length > 0;
        _rows.Visible = true;
        double goal = PlantInfo.Goal(game, shown);
        _growth.Text = $"{PlantInfo.GoalWord(game, shown)}　{shown.Growth:0} / {goal:0}";
        _growthBar.Value = (float)(shown.Growth / goal);
        _darkness.Text = $"黑暗　{shown.Darkness:0} / {rule.DieAt:0}";
        _darkness.AddThemeColorOverride("font_color", shown.Wilted ? ChamberStyle.Warn : ChamberStyle.Cream);
        _darkBar.Value = (float)(shown.Darkness / rule.DieAt);
        _darkBar.Mark = (float)(rule.WiltAt / rule.DieAt);
        _growthBar.QueueRedraw();
        _darkBar.QueueRedraw();
        _extra.Text = Extra(game, anchor, shown);
        _extra.Visible = _extra.Text.Length > 0;

        _harvest.Visible = shown == plant && game.CanHarvest(anchor);
        _harvest.Disabled = !canAct;
        _harvest.Text = $"收割　得 {game.HarvestCount(anchor)} 颗种子";
        _bud.Visible = plant.Buds > 0;
        _bud.Disabled = !canAct;
        _bud.Text = $"送出花苞（{plant.Buds}）";
    }

    /// <summary>Root age and what the species' traits hold: stored light, nodes, buds.</summary>
    private static string Extra(LevelSimulation game, int anchor, LevelPlant p)
    {
        var def = game.Campaign.Get(p.Species);
        var parts = new System.Collections.Generic.List<string>();
        if (game.Rules.MaxRootAge > 0) parts.Add($"根龄 {p.RootAge}");
        if (game.FormOf(anchor) is { } form && game.Slots[anchor] == p)
        {
            // The turning progress is shown on the flower itself, never as a readout here (监控画面 1.14).
            if (game.BorrowSource(anchor) >= 0) parts.Add("借光中");
            if (game.ShieldActive(anchor)) parts.Add("挡雾中");
        }
        if (def.Trait(TraitTypes.StoreLight) is { } store) parts.Add($"储光 {p.Charge:0} / {store["capacity", 60]:0}{(game.IsGlowing(anchor) ? "　放光中" : "")}");
        if (def.Has(TraitTypes.Jointing)) parts.Add($"{p.Nodes} 节");
        if (def.Has(TraitTypes.Climb)) parts.Add($"爬 {p.Nodes} / {game.VineCap(anchor)} 节");
        if (def.Trait(TraitTypes.Buds) is { } buds) parts.Add($"花苞 {p.Buds} / {buds["maxBuds", 3]:0}");
        return string.Join("　", parts);
    }

    private static string RemainsNote(LevelSimulation game, LevelRemains remains)
    {
        int left = remains.Day + game.Rules.RemainsDays - game.Level.Number;
        return $"不能播种　铲掉后变回空坑\n{left} 天后自然消散";
    }
}
