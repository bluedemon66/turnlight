using System;
using Godot;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>
/// 12-08 过关解锁卡（落雪 12-08「过关时弹一个植物卡片，介绍新加入的植物」）：盖在压暗的画面上、居中的一张卡。
/// 上面一行小字眉题，中间植物的图（游戏里的现有贴图；迷雾没有图，程序画一团雾），名字，一段话（落雪 12-08 第二次：
/// 不分机制行和情境行，情境里把它做什么带出来；一个字号一个颜色，每行约 22 字、两端对齐、行距松一点，按 2～4 行排），
/// 一个「继续」。出现时缩放 + 淡入 0.25 秒。样子和结算卡同一家（ChamberStyle.Box，UiFinish 自己挂上）。
/// 什么时候出、出过没有，在 ChamberGame.Unlocks.cs。
/// </summary>
public partial class UnlockCard : Control
{
    public event Action? Continued;

    /// <summary>The paragraph's width: 22 characters of BodySize a line.</summary>
    private const float TextWidth = 22 * ChamberStyle.BodySize;
    private const float CardWidth = TextWidth + 2 * ChamberStyle.ResultPadX;
    /// <summary>Marks that may not open a line (they go up to the end of the line before, with one character for company).</summary>
    private const string NoLineStart = "，。、；：！？）」』”’》…";
    private const float AppearSeconds = .25f;
    private readonly ColorRect _dim;
    private readonly PanelContainer _card;
    private readonly Label _eyebrow, _name, _body;
    private readonly UnlockPicture _picture;
    private readonly Button _continue;
    private Tween? _tween;

    /// <summary>The id of the card on screen ("" when none).</summary>
    public string CurrentId { get; private set; } = "";
    public bool Showing => CurrentId.Length > 0;
    public string TextForTest => Showing ? $"{_eyebrow.Text}|{_name.Text}|{_body.Text}" : "";

    public UnlockCard(string buttonText)
    {
        Name = "UnlockCard";
        Visible = false;
        MouseFilter = MouseFilterEnum.Stop;   // nothing under it takes a click while it is up
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        _dim = new ColorRect { Name = "Dim", Color = new Color(0, 0, 0, .58f), MouseFilter = MouseFilterEnum.Ignore };
        _dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_dim);

        _card = new PanelContainer { Name = "Card", CustomMinimumSize = new Vector2(CardWidth, 0), MouseFilter = MouseFilterEnum.Stop };
        var style = ChamberStyle.Box(ChamberStyle.Deep(.94f), ChamberStyle.Gold);
        style.ContentMarginTop = ChamberStyle.ResultPadY;
        style.ContentMarginBottom = ChamberStyle.ResultPadY + 4;
        style.ContentMarginLeft = style.ContentMarginRight = ChamberStyle.ResultPadX;
        _card.AddThemeStyleboxOverride("panel", style);
        AddChild(_card);

        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", ChamberStyle.RowGap);
        _card.AddChild(column);

        // 眉题: small, gold, the letters set apart a little (one step quieter than a title).
        _eyebrow = ChamberStyle.Text("Eyebrow", "", ChamberStyle.SmallSize, ChamberStyle.Gold,
            new FontVariation { BaseFont = ChamberStyle.Serif, SpacingGlyph = 5 });
        _picture = new UnlockPicture { Name = "Picture", CustomMinimumSize = new Vector2(TextWidth, 196) };
        _name = ChamberStyle.Text("Name", "", ChamberStyle.DisplaySize, ChamberStyle.Cream,
            new FontVariation { BaseFont = ChamberStyle.Serif, SpacingGlyph = 3 });
        var rule = new ColorRect { Name = "Rule", Color = ChamberStyle.Gold with { A = .35f }, CustomMinimumSize = new Vector2(240, 1),
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore };
        _body = ChamberStyle.Text("Body", "", ChamberStyle.BodySize, ChamberStyle.Cream with { A = .9f });
        _body.HorizontalAlignment = HorizontalAlignment.Left;   // the lines are broken by Broken(): no punctuation opens a line
        _body.CustomMinimumSize = new Vector2(TextWidth, 0);
        _body.AddThemeConstantOverride("line_spacing", 9);
        foreach (var label in new[] { _eyebrow, _name })
            label.HorizontalAlignment = HorizontalAlignment.Center;

        column.AddChild(_eyebrow);
        column.AddChild(_picture);
        column.AddChild(_name);
        column.AddChild(Gap(2));
        column.AddChild(rule);
        column.AddChild(Gap(4));
        column.AddChild(_body);
        column.AddChild(Gap(12));
        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = MouseFilterEnum.Ignore };
        column.AddChild(row);
        _continue = ChamberStyle.Button("Continue", buttonText, ChamberStyle.TitleSize, primary: true);
        _continue.CustomMinimumSize = new Vector2(180, 46);
        _continue.Pressed += Continue;
        row.AddChild(_continue);
    }

    private static Control Gap(float height) => new() { CustomMinimumSize = new Vector2(0, height), MouseFilter = MouseFilterEnum.Ignore };

    /// <summary>Put a card up (with its appear and sound done by the caller).</summary>
    public void Open(UnlockText unlock)
    {
        CurrentId = unlock.Id;
        _eyebrow.Text = unlock.Eyebrow;
        _name.Text = unlock.Name;
        _body.Text = Broken(unlock.Text);
        _body.Visible = _body.Text.Length > 0;
        _picture.Show(unlock.Image);
        Visible = true;
        Layout();
        // The wrapped paragraph knows its height once it has its width: lay out again a frame later.
        Callable.From(Layout).CallDeferred();
        _tween?.Kill();
        _dim.Modulate = new Color(1, 1, 1, 0);
        _card.Modulate = new Color(1, 1, 1, 0);
        _card.Scale = Vector2.One * .92f;
        _tween = CreateTween().SetParallel();
        _tween.TweenProperty(_dim, "modulate:a", 1f, AppearSeconds).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        _tween.TweenProperty(_card, "modulate:a", 1f, AppearSeconds).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        _tween.TweenProperty(_card, "scale", Vector2.One, AppearSeconds).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
    }

    /// <summary>
    /// The paragraph broken into lines of at most TextWidth, measured in the card's font; a line never starts with a
    /// comma or a full stop (the character before it goes down with it). Godot's own wrapping of Chinese did that.
    /// </summary>
    public static string Broken(string text)
    {
        var lines = new System.Collections.Generic.List<string>();
        var line = new System.Text.StringBuilder();
        foreach (char c in text)
        {
            line.Append(c);
            if (ChamberStyle.Serif.GetStringSize(line.ToString(), HorizontalAlignment.Left, -1, ChamberStyle.BodySize).X <= TextWidth) continue;
            line.Length--;
            string carry = "";
            if (NoLineStart.Contains(c) && line.Length > 1) { carry = line[^1].ToString(); line.Length--; }
            lines.Add(line.ToString());
            line.Clear().Append(carry).Append(c);
        }
        if (line.Length > 0) lines.Add(line.ToString());
        return string.Join('\n', lines);
    }

    /// <summary>As tall as its rows, in the middle of the screen (the HUD root is the 1280×720 canvas).</summary>
    private void Layout()
    {
        if (!Showing) return;
        _body.Size = new Vector2(TextWidth, _body.Size.Y);
        _card.Size = Vector2.Zero;
        var size = _card.GetCombinedMinimumSize();
        _card.Size = size;
        _card.Position = ((GetParentAreaSize() - size) * .5f).Floor();
        _card.PivotOffset = size * .5f;
    }

    /// <summary>「继续」, Space or Enter: the card goes and <see cref="Continued"/> runs once.</summary>
    public void Continue()
    {
        if (!Showing) return;
        Close();
        Continued?.Invoke();
    }

    /// <summary>Gone at once, without <see cref="Continued"/> (a restart, a jump, the title).</summary>
    public void Close()
    {
        _tween?.Kill();
        CurrentId = "";
        Visible = false;
        _picture.Show("");
    }
}

/// <summary>
/// The picture on an unlock card: the plant (its existing art, scaled once with Lanczos to the pixels it takes on
/// screen, so it is neither soft nor jagged), a faint glow behind it and a line of ground under it; or, for "mist",
/// a bank of mist drawn from soft blobs that drift a little.
/// </summary>
public partial class UnlockPicture : Control
{
    private const float MaxWidth = 240, MaxHeight = 178, Foot = 10;
    private static readonly Color MistColor = new(.72f, .78f, .84f);   // FieldOverlay's fog colour
    private Texture2D? _plant;
    private float _scale = 1;   // texture pixels per canvas pixel
    private bool _mist;
    private double _time;

    private static GradientTexture2D? _soft;
    /// <summary>White in the middle fading to clear at the rim.</summary>
    private static GradientTexture2D Soft => _soft ??= new GradientTexture2D
    {
        Width = 128, Height = 128, Fill = GradientTexture2D.FillEnum.Radial,
        FillFrom = new Vector2(.5f, .5f), FillTo = new Vector2(.5f, 0),
        Gradient = new Gradient { Offsets = new[] { 0f, .55f, 1f }, Colors = new[] { Colors.White, new Color(1, 1, 1, .45f), new Color(1, 1, 1, 0) } },
    };

    public UnlockPicture() => MouseFilter = MouseFilterEnum.Ignore;

    public void Show(string image)
    {
        _mist = image == "mist";
        _plant = null;
        if (!_mist && image.Length > 0) (_plant, _scale) = Prepared(image);
        SetProcess(_mist);
        QueueRedraw();
    }

    /// <summary>The art scaled to fit MaxWidth × MaxHeight at the window's real pixel size (1280×720 canvas, stretched).</summary>
    private (Texture2D?, float) Prepared(string path)
    {
        if (!ResourceLoader.Exists(path) || GD.Load<Texture2D>(path) is not { } texture) return (null, 1);
        var image = texture.GetImage();
        if (image == null || image.IsEmpty()) return (texture, 1);
        image = (Image)image.Duplicate();
        if (image.IsCompressed()) image.Decompress();
        float k = Mathf.Max(1f, DisplayServer.WindowGetSize().Y / 720f);
        float fit = Mathf.Min(MaxWidth / image.GetWidth(), MaxHeight / image.GetHeight());
        int w = Mathf.Max(1, Mathf.RoundToInt(image.GetWidth() * fit * k)), h = Mathf.Max(1, Mathf.RoundToInt(image.GetHeight() * fit * k));
        image.Resize(w, h, Image.Interpolation.Lanczos);
        return (ImageTexture.CreateFromImage(image), k);
    }

    public override void _Process(double delta)
    {
        _time += delta;
        QueueRedraw();
    }

    public override void _Draw()
    {
        var size = Size;
        float mid = size.X * .5f, ground = size.Y - Foot;
        // A faint warm light behind, and a soft shadow where it stands (the rule under the name is the only line).
        DrawTextureRect(Soft, new Rect2(mid - 150, ground - 185, 300, 200), false, ChamberStyle.Cream with { A = .08f });
        DrawTextureRect(Soft, new Rect2(mid - 120, ground - 12, 240, 24), false, new Color(0, 0, 0, .45f));
        if (_mist) { DrawMist(mid, ground); return; }
        if (_plant == null) return;
        var shown = _plant.GetSize() / _scale;
        DrawTextureRect(_plant, new Rect2(new Vector2(mid - shown.X * .5f, ground - shown.Y).Round(), shown), false);
    }

    /// <summary>A low bank of mist: overlapping soft blobs, denser near the ground, each drifting a few pixels.</summary>
    private void DrawMist(float mid, float ground)
    {
        float t = (float)_time;
        // (x offset, height above ground, width, height, strength)
        ReadOnlySpan<(float X, float Y, float W, float H, float A)> blobs = new (float, float, float, float, float)[]
        {
            (-120, 40, 150, 90, .30f), (-55, 55, 170, 110, .38f), (20, 48, 190, 120, .40f), (100, 38, 160, 95, .32f),
            (-90, 95, 150, 100, .26f), (-10, 110, 180, 120, .30f), (75, 100, 150, 105, .26f),
            (-40, 140, 140, 80, .16f), (40, 146, 130, 76, .14f), (-150, 25, 110, 60, .2f), (150, 28, 110, 60, .2f),
        };
        for (int i = 0; i < blobs.Length; i++)
        {
            var b = blobs[i];
            float drift = Mathf.Sin(t * .35f + i * 1.7f) * 7, rise = Mathf.Sin(t * .27f + i * 2.3f) * 3;
            var center = new Vector2(mid + b.X + drift, ground - b.Y + rise);
            DrawTextureRect(Soft, new Rect2(center - new Vector2(b.W, b.H) * .5f, new Vector2(b.W, b.H)), false, MistColor with { A = b.A });
        }
        // A few brighter wisps at the top edge, so it reads as moving air rather than a cloud.
        for (int i = 0; i < 3; i++)
        {
            float x = mid - 70 + i * 70 + Mathf.Sin(t * .5f + i) * 10;
            DrawTextureRect(Soft, new Rect2(x - 50, ground - 165 + i * 6, 100, 30), false, Colors.White with { A = .1f });
        }
    }
}
