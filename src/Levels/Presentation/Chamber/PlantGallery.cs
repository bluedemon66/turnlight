using System.Collections.Generic;
using Godot;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>
/// Preview of every species in art/plants (scenes/PlantGallery.tscn): two rows of seven on a soil
/// line, each over a strip one cell wide (two for 阳光花). Keys:
/// 1–6 seed / seedling / normal / mother / wilted / remains (animated), Space plays the life cycle,
/// D sinks them all, R puts them back, G shows the ground line, cell strip and landmarks.
/// </summary>
public partial class PlantGallery : Node2D
{
    private const float Cell = 104;          // screen width of one cell
    private const float Column = 176, FirstX = 120;
    private static readonly float[] Rows = { 300, 640 };
    private static readonly string[] StateNames = { "种子", "幼苗", "正常", "母体", "枯萎", "残骸" };
    private static readonly int[] Cycle = { PlantSprite.Seed, PlantSprite.Seedling, PlantSprite.Normal, PlantSprite.Mother, PlantSprite.Wilted, PlantSprite.Normal, PlantSprite.Wilted, PlantSprite.Remains };

    private readonly List<PlantSprite> _plants = new();
    private readonly List<Label> _labels = new();
    private Label _help = null!;
    private bool _guides = true, _cycling;
    private int _state = PlantSprite.Normal, _cycleStep;
    private double _cycleTime;

    public int State => _state;
    public int Count => _plants.Count;

    public override void _Ready()
    {
        var back = new ColorRect { Color = new Color("10141d"), Size = new Vector2(1280, 720), ZIndex = -10 };
        AddChild(back);
        var ids = PlantCatalog.Ids;
        PlantCatalog.PreloadFrames(ids);
        for (int i = 0; i < ids.Count; i++)
        {
            var at = Spot(i);
            var plant = new PlantSprite { Name = ids[i], Species = ids[i], Phase = i * .61f, Position = at };
            plant.Fit(Cell);
            AddChild(plant);
            plant.Show(_state, false);
            _plants.Add(plant);
            var label = ChamberStyle.Text($"Label{i}", "", 15, ChamberStyle.Cream with { A = .85f });
            label.Position = at + new Vector2(-70, 8);
            label.Size = new Vector2(140, 20);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            AddChild(label);
            _labels.Add(label);
        }
        _help = ChamberStyle.Text("Help", "", 15, ChamberStyle.Muted);
        _help.Position = new Vector2(20, 8);
        _help.Size = new Vector2(1240, 20);
        AddChild(_help);
        Relabel();
    }

    private static Vector2 Spot(int i) => new(FirstX + i % 7 * Column, Rows[i / 7]);

    /// <summary>Show one state on every plant (animated from the current one unless <paramref name="animate"/> is false).</summary>
    public void SetAll(int state, bool animate)
    {
        _state = state;
        foreach (var p in _plants)
        {
            if (p.Finished) Revive(p);
            p.Still = state == PlantSprite.Remains;
            p.Show(state, animate);
        }
        Relabel();
    }

    /// <summary>Every pansy mother turns to its next form (青 → 黄 → 绿 → 青), playing the drawn frames.</summary>
    public void TurnPansies()
    {
        string[] order = { "pansy_cyan", "pansy_yellow", "pansy_green" };
        foreach (var p in _plants)
        {
            int at = System.Array.IndexOf(order, p.Species);
            if (at >= 0 && p.Index == PlantSprite.Mother) p.Species = order[(at + 1) % 3];
        }
        Relabel();
    }

    public void SetGuides(bool on) { _guides = on; Relabel(); }

    private void Revive(PlantSprite p)
    {
        int index = _plants.IndexOf(p);
        var fresh = new PlantSprite { Name = p.Name, Species = p.Species, Phase = p.Phase, Position = p.Position };
        fresh.Fit(Cell);
        p.QueueFree();
        AddChild(fresh);
        fresh.Show(_state, false);
        _plants[index] = fresh;
    }

    private void Relabel()
    {
        for (int i = 0; i < _plants.Count; i++)
            _labels[i].Text = $"{_plants[i].Kind.Name}　{_plants[i].Species}";
        _help.Text = $"状态　{StateNames[_state]}{(_cycling ? "（循环中）" : "")}　　1-6 切换状态　T 三色堇换型　空格 循环生长　D 死亡　R 复原　G 参考线{(_guides ? "（开）" : "（关）")}";
        QueueRedraw();
    }

    public override void _UnhandledKeyInput(InputEvent input)
    {
        if (input is not InputEventKey { Pressed: true, Echo: false } key) return;
        Key k = key.PhysicalKeycode;
        if (k >= Key.Key1 && k <= Key.Key6)
        {
            _cycling = false;
            SetAll((int)(k - Key.Key1), true);
        }
        else if (k == Key.Space)
        {
            _cycling = !_cycling;
            _cycleStep = 0;
            _cycleTime = 0;
            SetAll(Cycle[0], false);
        }
        else if (k == Key.D)
        {
            _cycling = false;
            foreach (var p in _plants) p.Die();
        }
        else if (k == Key.R)
        {
            _cycling = false;
            for (int i = 0; i < _plants.Count; i++) Revive(_plants[i]);
            SetAll(_state, false);
        }
        else if (k == Key.T) TurnPansies();
        else if (k == Key.G)
        {
            _guides = !_guides;
            Relabel();
        }
    }

    public override void _Process(double delta)
    {
        if (_cycling)
        {
            _cycleTime += delta;
            if (_cycleTime > 1.4)
            {
                _cycleTime = 0;
                _cycleStep = (_cycleStep + 1) % Cycle.Length;
                SetAll(Cycle[_cycleStep], _cycleStep != 0);
            }
        }
        if (_guides) QueueRedraw();
    }

    public override void _Draw()
    {
        var soil = new Color("2a2620");
        foreach (float y in Rows)
            DrawRect(new Rect2(0, y, 1280, 30), soil);
        if (!_guides) return;
        foreach (var p in _plants)
        {
            float w = Cell * p.Kind.Span;
            var at = p.Position;
            DrawRect(new Rect2(at.X - w * .5f, at.Y, w, 4), ChamberStyle.Gold with { A = .55f });
            DrawLine(at + new Vector2(-w * .5f - 8, 0), at + new Vector2(w * .5f + 8, 0), new Color(1, .4f, .3f, .8f), 1);
            if (p.Index is > PlantSprite.Seed)
            {
                var joints = p.Kind.Profiles[p.Index];
                foreach (var j in joints)
                {
                    var spot = at + new Vector2(j.X - joints[0].X, j.Y - joints[0].Y) * p.PixelScale;
                    DrawCircle(spot, 2.2f, new Color(.4f, .85f, 1, .8f));
                    DrawLine(spot - new Vector2(j.Z * .5f * p.PixelScale, 0), spot + new Vector2(j.Z * .5f * p.PixelScale, 0), new Color(.4f, .85f, 1, .35f), 1);
                }
            }
        }
    }
}
