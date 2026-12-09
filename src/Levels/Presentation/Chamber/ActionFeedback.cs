using System;
using System.Collections.Generic;
using Godot;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>
/// 迭代 2: what the picture does when the player does something (besides the sound and the gold ring).
/// Small and quick, drawn by code, no textures of its own except the seed icons that fly:
/// - a plant that lands, moves or grows a stage gives a little squash and spring at its foot
///   (《Dorfromantik》's tile settling when it is put down);
/// - sowing and moving throw a few specks of soil;
/// - growing a stage lifts a few motes of light;
/// - harvesting throws the seeds up and along an arc into the seed button, with 「+n」 rising where
///   the plant was (《星露谷物语》's harvest pop, 《植物大战僵尸》's sun flying to the counter).
/// Switch: data/camera-levels.json interface.actionFeedback.
/// </summary>
public partial class ActionFeedback : Node2D
{
    private struct Speck { public Vector2 P, V; public float Age, Life, Size; public Color C; public bool Rise; }
    private struct Note { public Vector2 P; public float Age, Life; public string Text; }
    private struct Flight { public Texture2D Icon; public Vector2 From, Via, To; public float Age, Delay, Life, Size; public bool Last; public Action? Arrived; }

    private readonly List<Speck> _specks = new();
    private readonly List<Note> _notes = new();
    private readonly List<Flight> _flights = new();
    private readonly RandomNumberGenerator _rng = new();
    private Font _font = ChamberStyle.Serif;

    public ActionFeedback() { Name = "ActionFeedback"; ZIndex = 33; }
    public void Setup(Font font) => _font = font;

    public bool Busy => _specks.Count + _notes.Count + _flights.Count > 0;

    /// <summary>A squash and spring of a plant picture, anchored at its foot (the node's origin).</summary>
    public static void Bounce(Node2D plant, float strength)
    {
        if (!IsInstanceValid(plant)) return;
        var tween = plant.CreateTween();
        float s = strength;
        plant.Scale = new Vector2(1 + s * .6f, 1 - s * .7f);
        tween.TweenProperty(plant, "scale", new Vector2(1 - s * .35f, 1 + s), .09).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(plant, "scale", new Vector2(1 + s * .15f, 1 - s * .2f), .1).SetTrans(Tween.TransitionType.Sine);
        tween.TweenProperty(plant, "scale", Vector2.One, .16).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
    }

    /// <summary>Specks of soil thrown up from a pit (sowing, moving).</summary>
    public void Puff(Vector2 at, float cell)
    {
        for (int i = 0; i < 9; i++)
        {
            float a = _rng.RandfRange(-Mathf.Pi * .92f, -Mathf.Pi * .08f);
            float speed = cell * _rng.RandfRange(.5f, 1.1f);
            _specks.Add(new Speck
            {
                P = at + new Vector2(_rng.RandfRange(-.18f, .18f) * cell, _rng.RandfRange(-.04f, .04f) * cell),
                V = new Vector2(Mathf.Cos(a) * speed * .7f, Mathf.Sin(a) * speed),
                Life = _rng.RandfRange(.35f, .55f), Size = Mathf.Max(1.5f, cell * _rng.RandfRange(.012f, .022f)),
                C = new Color(.42f, .3f, .2f).Lerp(new Color(.7f, .55f, .36f), _rng.Randf()),
            });
        }
    }

    /// <summary>Motes of light that rise from a plant (a stage grown).</summary>
    public void Sparkle(Vector2 at, float cell, int count)
    {
        for (int i = 0; i < count; i++)
            _specks.Add(new Speck
            {
                P = at + new Vector2(_rng.RandfRange(-.3f, .3f) * cell, _rng.RandfRange(-.25f, .1f) * cell),
                V = new Vector2(_rng.RandfRange(-.08f, .08f) * cell, -cell * _rng.RandfRange(.35f, .6f)),
                Life = _rng.RandfRange(.6f, .95f), Size = Mathf.Max(1.6f, cell * _rng.RandfRange(.012f, .02f)),
                C = new Color(1f, .88f, .58f), Rise = true,
            });
    }

    /// <summary>A short number or word that rises and fades where something happened.</summary>
    public void FloatText(Vector2 at, string text) => _notes.Add(new Note { P = at, Life = 1.1f, Text = text });

    /// <summary><paramref name="count"/> icons thrown up from <paramref name="from"/> and along an arc into <paramref name="to"/>.</summary>
    public void Fly(Texture2D icon, Vector2 from, Vector2 to, int count, float size, Action? arrived)
    {
        count = Math.Clamp(count, 1, 5);
        for (int i = 0; i < count; i++)
        {
            var start = from + new Vector2((i - (count - 1) * .5f) * size * .45f, 0);
            // Up first, then down and across: the control point sits above the start, toward the target.
            var via = new Vector2(Mathf.Lerp(start.X, to.X, .25f), Mathf.Min(start.Y, to.Y) - size * (2.2f + i * .25f));
            _flights.Add(new Flight
            {
                Icon = icon, From = start, Via = via, To = to, Delay = i * .07f, Life = .62f, Size = size,
                Last = i == count - 1, Arrived = i == count - 1 ? arrived : null,
            });
        }
    }

    public override void _Process(double delta)
    {
        long __probe = PerfProbe.Start();
        try {
        if (!Busy) return;
        float dt = (float)delta;
        for (int i = _specks.Count - 1; i >= 0; i--)
        {
            var s = _specks[i];
            s.Age += dt;
            if (s.Age >= s.Life) { _specks.RemoveAt(i); continue; }
            s.P += s.V * dt;
            if (s.Rise) s.V *= 1 - dt * 1.5f;
            else s.V += new Vector2(0, 900 * dt);   // the soil falls back
            _specks[i] = s;
        }
        for (int i = _notes.Count - 1; i >= 0; i--)
        {
            var n = _notes[i];
            n.Age += dt;
            if (n.Age >= n.Life) _notes.RemoveAt(i); else _notes[i] = n;
        }
        for (int i = _flights.Count - 1; i >= 0; i--)
        {
            var f = _flights[i];
            f.Age += dt;
            if (f.Age >= f.Delay + f.Life)
            {
                _flights.RemoveAt(i);
                f.Arrived?.Invoke();
                continue;
            }
            _flights[i] = f;
        }
        QueueRedraw();
            } finally { PerfProbe.Stop("回应 _Process", __probe); }
    }

    public override void _Draw()
    {
        long __probe = PerfProbe.Start();
        try {
        foreach (var s in _specks)
        {
            float t = s.Age / s.Life;
            float a = s.Rise ? Mathf.Sin(t * Mathf.Pi) * .9f : 1 - t * t;
            DrawCircle(s.P, s.Size * (s.Rise ? 1 - t * .4f : 1), s.C with { A = a });
            if (s.Rise) DrawCircle(s.P, s.Size * 2.6f, s.C with { A = a * .18f });
        }
        foreach (var f in _flights)
        {
            float t = Mathf.Clamp((f.Age - f.Delay) / f.Life, 0, 1);
            if (f.Age < f.Delay) continue;
            // Quick out of the soil, slowing at the top, then quicker into the button.
            float e = t < .5f ? .5f * Mathf.Sin(t * Mathf.Pi) : .5f + .5f * Mathf.Pow((t - .5f) * 2, 1.6f);
            var p = (1 - e) * (1 - e) * f.From + 2 * (1 - e) * e * f.Via + e * e * f.To;
            float size = f.Size * (1 + .25f * Mathf.Sin(t * Mathf.Pi) - .35f * t);
            float scale = size / Mathf.Max(f.Icon.GetHeight(), 1);
            var dims = new Vector2(f.Icon.GetWidth(), f.Icon.GetHeight()) * scale;
            DrawCircle(p, size * .55f, new Color(1, .9f, .62f, .16f * (1 - t)));
            DrawTextureRect(f.Icon, new Rect2(p - dims * .5f, dims), false);
        }
        foreach (var n in _notes)
        {
            float t = n.Age / n.Life;
            float a = t < .15f ? t / .15f : 1 - Mathf.Pow((t - .15f) / .85f, 2);
            const int size = 24;
            var dims = _font.GetStringSize(n.Text, HorizontalAlignment.Left, -1, size);
            // A small pop as it appears, then it drifts up and fades.
            float pop = t < .12f ? .8f + 1.6f * t : 1;
            var p = n.P + new Vector2(-dims.X * .5f * pop, -42 * (1 - Mathf.Pow(1 - t, 2.2f)));
            DrawSetTransform(p, 0, Vector2.One * pop);
            DrawStringOutline(_font, Vector2.Zero, n.Text, HorizontalAlignment.Left, -1, size, 6, new Color(0, 0, 0, .8f * a));
            DrawString(_font, Vector2.Zero, n.Text, HorizontalAlignment.Left, -1, size, new Color(1f, .9f, .66f, a));
            DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        }
            } finally { PerfProbe.Stop("回应 _Draw", __probe); }
    }
}
