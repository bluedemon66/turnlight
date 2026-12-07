using System.Collections.Generic;
using System.Text;
using Godot;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>
/// 迭代 6: small plates on the field that say what a choice would do before it is made — where a plant
/// being moved would stand (light, fog, cost), what a bud would do to each plant, what light a pit
/// gives a seed. Like the move and attack previews of 《Into the Breach》 and the numbers 《Slay the
/// Spire》 shows on a target before the card is played.
///
/// FieldOverlay hands over the plates every frame; this layer redraws only when they change (text,
/// place, or the camera), so the words are not laid out again each frame.
/// </summary>
public partial class DecisionPreview : Node2D
{
    /// <summary>One plate: lines of text (each with its colour), centred at At. Lead draws a gold frame (the pit under the mouse).</summary>
    public readonly record struct Plate(Vector2 At, string[] Lines, Color[] Colors, bool Lead, bool Warn);

    private readonly List<Plate> _plates = new();
    private readonly List<(Vector2 From, Vector2 To, bool Both)> _arrows = new();
    private string _key = "";
    private readonly StringBuilder _next = new();
    private readonly List<Plate> _pending = new();
    private readonly List<(Vector2 From, Vector2 To, bool Both)> _pendingArrows = new();
    private Font _font = ChamberStyle.Serif;

    public DecisionPreview()
    {
        Name = "DecisionPreview";
        ZIndex = 33;   // above the field labels (32) and the status bars
    }

    public void Setup(Font font) => _font = font;

    public void Begin()
    {
        _pending.Clear();
        _pendingArrows.Clear();
        _next.Clear();
    }

    public void Add(Plate plate)
    {
        _pending.Add(plate);
        _next.Append((int)plate.At.X).Append(',').Append((int)plate.At.Y).Append(plate.Lead ? '*' : '-').Append(plate.Warn ? '!' : '-');
        foreach (string line in plate.Lines) _next.Append(line).Append('|');
        _next.Append(';');
    }

    /// <summary>A thin line with a head at To (and at From when Both): where the plant goes, or the two that change places.</summary>
    public void Arrow(Vector2 from, Vector2 to, bool both)
    {
        _pendingArrows.Add((from, to, both));
        _next.Append('>').Append((int)from.X).Append(',').Append((int)from.Y).Append(',').Append((int)to.X).Append(',').Append((int)to.Y).Append(both ? 'b' : 'o');
    }

    /// <summary>Swap in what was added since Begin; redraw only when it differs from what is shown.</summary>
    public void End()
    {
        string key = _next.ToString();
        if (key == _key) return;
        _key = key;
        _plates.Clear();
        _plates.AddRange(_pending);
        _arrows.Clear();
        _arrows.AddRange(_pendingArrows);
        QueueRedraw();
    }

    public int PlateCount => _plates.Count;
    /// <summary>Tests and captures: every line shown, plates separated by " / ".</summary>
    public string TextForTest()
    {
        var parts = new List<string>();
        foreach (var plate in _plates) parts.Add(string.Join(" ", plate.Lines));
        return string.Join(" / ", parts);
    }

    public override void _Draw()
    {
        foreach (var (from, to, both) in _arrows) DrawArrow(from, to, both);
        // Plates under the mouse last, so they lie on top of their neighbours.
        foreach (var plate in _plates) if (!plate.Lead) DrawPlate(plate);
        foreach (var plate in _plates) if (plate.Lead) DrawPlate(plate);
    }

    private void DrawArrow(Vector2 from, Vector2 to, bool both)
    {
        var d = to - from;
        if (d.LengthSquared() < 400) return;
        var n = d.Normalized();
        var color = ChamberStyle.Cream with { A = .7f };
        var a = from + n * 14;
        var b = to - n * 14;
        DrawLine(a, b, new Color(0, 0, 0, .45f), ChamberStyle.Line * 3.5f, true);
        DrawLine(a, b, color, ChamberStyle.Line * 1.5f, true);
        Head(b, n, color);
        if (both) Head(a, -n, color);
    }

    private void Head(Vector2 tip, Vector2 n, Color color)
    {
        var side = new Vector2(-n.Y, n.X);
        DrawLine(tip, tip - n * 9 + side * 6, color, ChamberStyle.Line * 1.5f, true);
        DrawLine(tip, tip - n * 9 - side * 6, color, ChamberStyle.Line * 1.5f, true);
    }

    private void DrawPlate(Plate plate)
    {
        int count = plate.Lines.Length;
        if (count == 0) return;
        float width = 0, height = 0;
        var sizes = new int[count];
        for (int i = 0; i < count; i++)
        {
            // The first line is the answer (body size), the rest are notes (small).
            sizes[i] = i == 0 ? ChamberStyle.BodySize - 2 : ChamberStyle.SmallSize - 1;
            width = Mathf.Max(width, _font.GetStringSize(plate.Lines[i], HorizontalAlignment.Left, -1, sizes[i]).X);
            height += sizes[i] + (i > 0 ? 3 : 0);
        }
        var pad = new Vector2(ChamberStyle.PadSmall, ChamberStyle.PadSmall * .6f);
        var rect = new Rect2(plate.At - new Vector2(width * .5f + pad.X, height * .5f + pad.Y), new Vector2(width + pad.X * 2, height + pad.Y * 2));
        DrawRect(rect, ChamberStyle.Panel with { A = plate.Lead ? .9f : .8f });
        var edge = plate.Warn ? ChamberStyle.Warn : plate.Lead ? ChamberStyle.Gold : ChamberStyle.GoldDim;
        DrawRect(rect, edge, false, plate.Lead ? ChamberStyle.Line * 1.5f : ChamberStyle.Line);
        float y = rect.Position.Y + pad.Y;
        for (int i = 0; i < count; i++)
        {
            float w = _font.GetStringSize(plate.Lines[i], HorizontalAlignment.Left, -1, sizes[i]).X;
            var baseline = new Vector2(plate.At.X - w * .5f, y + _font.GetAscent(sizes[i]) - (_font.GetAscent(sizes[i]) + _font.GetDescent(sizes[i]) - sizes[i]) * .5f);
            DrawString(_font, baseline, plate.Lines[i], HorizontalAlignment.Left, -1, sizes[i], plate.Colors[i]);
            y += sizes[i] + 3;
        }
    }
}
