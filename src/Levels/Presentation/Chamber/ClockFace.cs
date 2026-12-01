using System;
using Godot;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>
/// The day's 24-hour clock in the top bar (「06:00」), replacing the countdown (关卡进程案 1.3,
/// 监控画面案 1.6). Its moments:
/// start: dim to bright, the colon starts blinking; each hour: the hour digits roll up (~0.2 s);
/// milestone hours (6, 12, 18): the whole clock brightens (~0.4 s); from the late hour (21:00):
/// warning colour and a small hop each hour; 24:00: two flashes, then the result;
/// paused: dim, the colon holds still; restart: straight back to 00:00.
/// ChamberGame tells it the time and when each moment happens.
/// </summary>
public partial class ClockFace : Control
{
    public enum Beat { Start, Hour, Milestone, Late, End }

    private const int FontSize = 30;
    private const double RollLength = .2, GlowLength = .4, HopLength = .3, FlashLength = .3;
    private const int Flashes = 2;
    private const float DimAlpha = .45f;

    private readonly Label _hours, _colon, _minutes, _oldHours;
    private double _roll, _glow, _hop, _flash, _wake;
    private bool _late, _running, _started, _paused;
    private double _clock;
    private string _shown = "";

    public ClockFace()
    {
        Name = "Clock";
        MouseFilter = MouseFilterEnum.Ignore;
        ClipContents = true;
        _oldHours = Part("OldHours");
        _hours = Part("Hours");
        _colon = Part("Colon");
        _minutes = Part("Minutes");
        _colon.Text = ":";
        Show(0, false, false, false, false);
    }

    private Label Part(string name)
    {
        var label = ChamberStyle.Text(name, "", FontSize, ChamberStyle.Cream);
        label.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(label);
        return label;
    }

    public string Text => _shown;

    /// <summary>The last moment shown, for tests ("" after a restart).</summary>
    public Beat? LastBeat { get; private set; }

    /// <summary>True while the 24:00 flashes run; the result waits for them.</summary>
    public bool Flashing => _flash > 0;

    /// <param name="started">Time has started today (the first seed is in).</param>
    /// <param name="running">Time is running now (started, not paused, not over).</param>
    /// <param name="paused">The player paused: dim, the colon holds still.</param>
    public void Show(int minutes, bool late, bool started, bool running, bool paused)
    {
        string hours = $"{minutes / 60:00}";
        if (hours != _hours.Text && _hours.Text != "")
            _oldHours.Text = _hours.Text;
        _hours.Text = hours;
        _minutes.Text = $"{minutes % 60:00}";
        _shown = $"{_hours.Text}:{_minutes.Text}";
        _late = late;
        _started = started;
        _running = running;
        _paused = paused;
    }

    public void Play(Beat beat)
    {
        LastBeat = beat;
        switch (beat)
        {
            case Beat.Start: _wake = GlowLength; break;
            case Beat.Hour: _roll = RollLength; break;
            case Beat.Milestone: _roll = RollLength; _glow = GlowLength; break;
            case Beat.Late: _roll = RollLength; _hop = HopLength; break;
            case Beat.End: _roll = RollLength; _flash = FlashLength * Flashes; break;
        }
    }

    /// <summary>Restart: no effect, straight back to 00:00.</summary>
    public void Calm()
    {
        _roll = _glow = _hop = _flash = _wake = 0;
        _hours.Text = _oldHours.Text = "";
        LastBeat = null;
    }

    public override void _Process(double delta)
    {
        _clock += delta;
        _roll = Math.Max(0, _roll - delta);
        _glow = Math.Max(0, _glow - delta);
        _hop = Math.Max(0, _hop - delta);
        _flash = Math.Max(0, _flash - delta);
        _wake = Math.Max(0, _wake - delta);
        Layout();
    }

    private void Layout()
    {
        var font = _hours.GetThemeFont("font");
        float Width(string s) => font.GetStringSize(s, HorizontalAlignment.Left, -1, FontSize).X;
        float h = Size.Y;
        float x = 0;

        // Whole-clock brightness: dim before the start and while paused, rising on start.
        float alpha = !_started ? DimAlpha
            : _wake > 0 ? Mathf.Lerp(1, DimAlpha, (float)(_wake / GlowLength))
            : _paused && _flash <= 0 ? DimAlpha : 1;
        float glowScale = 1;
        Color baseColor = _late ? ChamberStyle.Warn : ChamberStyle.Cream;
        if (_glow > 0)
        {
            float g = Mathf.Sin((float)(_glow / GlowLength) * Mathf.Pi);
            baseColor = baseColor.Lerp(Colors.White, g);
            glowScale = 1 + .07f * g;
        }
        if (_flash > 0)
        {
            // Two flashes: bright, off, bright, off.
            double phase = _flash % FlashLength / FlashLength;   // 1 → 0 in each flash
            bool on = phase > .45;
            baseColor = on ? (CyanoLook.On ? CyanoLook.Pale : new Color(1, .97f, .9f)) : baseColor;
            alpha = on ? 1 : .35f;
        }
        Color color = baseColor with { A = alpha };
        Scale = Vector2.One * glowScale;
        PivotOffset = new Vector2(0, Size.Y * .5f);

        float hop = _hop > 0 ? -Mathf.Sin((float)(1 - _hop / HopLength) * Mathf.Pi) * 5 : 0;

        // Hours roll up: the old number leaves upwards, the new one comes up from below.
        float r = _roll > 0 ? 1 - (float)(_roll / RollLength) : 1;   // 0 → 1
        float ease = 1 - (1 - r) * (1 - r);
        Place(_hours, x, hop + (1 - ease) * h * .6f, color with { A = color.A * ease });
        Place(_oldHours, x, hop - ease * h * .6f, color with { A = color.A * (1 - ease) });
        _oldHours.Visible = _roll > 0;
        x += Width(_hours.Text);

        // The colon blinks once a second while time runs, and holds still otherwise.
        bool blinkOff = _running && _flash <= 0 && _clock % 1.0 > .5;
        Place(_colon, x, hop, color with { A = color.A * (blinkOff ? .25f : 1) });
        x += Width(":");
        Place(_minutes, x, hop, color);
    }

    private void Place(Label label, float x, float y, Color color)
    {
        label.Position = new Vector2(x, y);
        label.Size = new Vector2(Size.X, Size.Y);
        label.AddThemeColorOverride("font_color", color);
    }
}
