using Godot;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>
/// One plant's face (see <see cref="PlantFaces"/>): a child of its PlantSprite, drawn over it without the plant's
/// shader. Two ink eyes with a point of light that blink on their own clock, look toward the light and glance about;
/// lids half down in the dark; glad arcs and a small mouth when cheered; closed when wilted; the mouth working while
/// it speaks. It also drives the plant's body language (PlantSprite.Droop / Hop / Unfurl / Nod / Mourn).
/// On a bamboo (<see cref="Rig"/>) the face sits on the stalk, or on the vine's tip (<see cref="Vine"/>).
/// </summary>
public partial class PlantFace : Node2D
{
    public int Slot { get; set; }
    public int Grid { get; set; }
    public BambooRig? Rig { get; set; }
    public bool Vine { get; set; }

    private static ImageTexture? _eyes;
    private const int Cell = 48;
    private static readonly Color Ink = new(.07f, .06f, .09f);
    /// <summary>At the default camera a plant is some fifty pixels across: an eye never draws smaller than this, up to
    /// <see cref="MaxBoost"/> times its marked size.</summary>
    private const float MinEyePixels = 9.5f, MaxBoost = 1.7f;

    private readonly RandomNumberGenerator _random = new();
    private double _nextBlink, _blinkStart = -1e9, _nextGlance, _glanceUntil;
    private Vector2 _glance, _look;
    private float _shown, _lid, _glad, _shut, _lastLight = -1;
    private bool _wasGlad, _wasSpeaking;
    private double _mournSeen;
    private int _unfurlSeen, _tugSeen;
    private static int _count;
    private readonly int _stagger = _count++;

    public PlantFace()
    {
        _random.Seed = (ulong)(_stagger * 7919 + 13);
        _nextBlink = Time.GetTicksMsec() + _random.RandfRange(600, 5000);
        _nextGlance = Time.GetTicksMsec() + _random.RandfRange(3000, 14000);
    }

    /// <summary>Five pictures side by side: open, half-lidded, closed, glad, and a soft pale pad to lay under an eye.
    /// Ink with a faint pale rim so an eye reads on a dark petal as well as on a pale bulb.</summary>
    private static ImageTexture Eyes()
    {
        if (_eyes != null) return _eyes;
        var image = Image.CreateEmpty(Cell * 5, Cell, false, Image.Format.Rgba8);
        for (int kind = 0; kind < 5; kind++)
            for (int y = 0; y < Cell; y++)
                for (int x = 0; x < Cell; x++)
                {
                    var p = new Vector2((x + .5f) / Cell * 2 - 1, (y + .5f) / Cell * 2 - 1);   // -1..1
                    if (kind == 4)
                    {
                        float soft = Mathf.Clamp(1 - new Vector2(p.X / .92f, p.Y / .95f).Length(), 0, 1);
                        image.SetPixel(kind * Cell + x, y, new Color(1, .98f, .93f, Mathf.Clamp(soft * 2.2f, 0, 1)));
                        continue;
                    }
                    float d = kind switch   // signed distance to the ink shape, in half-cells
                    {
                        0 => new Vector2(p.X / .52f, p.Y / .7f).Length() * .52f - .52f,
                        1 => Mathf.Max(new Vector2(p.X / .52f, p.Y / .7f).Length() * .52f - .52f, .3f * p.X - .2f - p.Y),   // the lid lower on the outer side: downcast, not cross
                        2 => Mathf.Abs(p.Y - .22f + .3f * p.X * p.X) - .17f + Mathf.Max(0, Mathf.Abs(p.X) - .62f) * 2,   // a line sagging at the ends
                        _ => Mathf.Abs(p.Y + .28f - .75f * p.X * p.X) - .18f + Mathf.Max(0, Mathf.Abs(p.X) - .66f) * 2,   // an arch: a smiling eye
                    };
                    float ink = Mathf.Clamp(.5f - d * Cell * .5f, 0, 1);
                    float rim = Mathf.Clamp(1 - d / .2f, 0, 1) * .5f;
                    var color = new Color(.96f, .93f, .86f, rim).Lerp(new Color(Ink, 1), ink);
                    // The point of light in an open eye.
                    if (kind <= 1)
                    {
                        float glint = Mathf.Clamp(1.4f - (p - new Vector2(-.16f, kind == 0 ? -.28f : .02f)).Length() / .17f, 0, 1);
                        color = color.Lerp(new Color(1, 1, 1, 1), glint * ink);
                    }
                    image.SetPixel(kind * Cell + x, y, color);
                }
        return _eyes = ImageTexture.CreateFromImage(image);
    }

    /// <summary>Where the face sits now in the parent's coordinates, its width in pixels, and how it is marked.</summary>
    private bool Anchor(PlantSprite sprite, out Vector2 at, out float width, out PlantFaces.Place place)
    {
        at = default;
        width = 0;
        place = Vine ? PlantFaces.VinePlace : PlantFaces.RigPlace;
        if (Rig != null)
        {
            if (!IsInstanceValid(Rig) || !Rig.FaceAnchor(Vine, out at, out width)) return false;
            if (!Vine) width *= 1.7f;   // the stalk's own width → the face's (the eyes sit close on it)
            return true;
        }
        if (PlantFaces.PlaceOf(sprite) is not { } marked || !sprite.SourcePoint(marked.At, out at, out float unit)) return false;
        place = marked;
        width = marked.Width * unit;
        return true;
    }

    private bool Wilted(PlantSprite sprite) => Rig != null ? (Vine ? Rig.VineIsWilted : Rig.IsWilted) : sprite.Index == PlantSprite.Wilted;

    public override void _Process(double delta)
    {
        if (!Visible || GetParent() is not PlantSprite sprite) return;
        double now = Time.GetTicksMsec();
        float dt = (float)delta, k = 1 - Mathf.Exp(-8 * dt);
        bool there = Anchor(sprite, out _, out _, out _);
        float target = there ? PlantFaces.Awake(Slot, Grid) : 0;
        _shown = Mathf.MoveToward(_shown, target, dt * (target > _shown ? 2.2f : 6));
        bool awake = _shown > .5f;
        bool up = PlantFaces.LookingUp, wilted = Wilted(sprite);
        string forced = PlantFaces.Forced;
        bool dark = forced == "dark" || forced is "" or "asleep" && (sprite.StarveNow > .25f || sprite.LightNow < .2f);
        bool glad = PlantFaces.Cheering(Slot) && !wilted;
        bool speaking = PlantFaces.Speaking(Slot);
        // The column that broke the glass has done its work: it dozes, and opens its eyes when something happens.
        bool dozing = Rig != null && !Vine && Rig.IsColumn && !up && !glad && !PlantFaces.WideAwake;
        bool shut = forced == "shut" || wilted || dozing;
        _lid += ((dark && !glad && !up ? 1 : 0) - _lid) * k;
        _glad += ((glad ? 1 : 0) - _glad) * Mathf.Min(1, k * 2);
        _shut += ((shut ? 1 : 0) - _shut) * k;

        // Body language (only pictures drawn row by row; the rig has its own motion).
        if (Rig == null)
        {
            sprite.Droop = awake && dark && !glad ? 1 : 0;
            if (awake)
            {
                if (glad && !_wasGlad) sprite.Hop();
                if (speaking && !_wasSpeaking) sprite.Nod(PlantFaces.SpeakingLeft(Slot));
                if (_lastLight >= 0 && _lastLight < .25f && sprite.LightTarget >= .5f || _unfurlSeen != PlantFaces.TestUnfurl) sprite.Unfurl();
                _unfurlSeen = PlantFaces.TestUnfurl;
                if (_tugSeen != PlantFaces.Tugs) sprite.Hop();
                _tugSeen = PlantFaces.Tugs;
                if (PlantFaces.Mourning(Slot, out float side, out double since) && since != _mournSeen)
                {
                    _mournSeen = since;
                    sprite.Mourn(side);
                }
            }
            _lastLight = sprite.LightTarget;
        }
        _wasGlad = glad;
        _wasSpeaking = speaking;

        if (now >= _nextBlink)
        {
            _blinkStart = now;
            _nextBlink = now + _random.RandfRange(2600, 7500);
        }
        if (now >= _nextGlance)
        {
            _glance = new Vector2(_random.RandfRange(-1, 1), _random.RandfRange(-.5f, .4f));
            _glanceUntil = now + _random.RandfRange(900, 1800);
            _nextGlance = now + _random.RandfRange(7000, 16000);
        }
        var toward = (PlantFaces.LightAt - GlobalPosition).Normalized();
        Vector2 want = up ? new Vector2(0, -1)
            : PlantFaces.Mourning(Slot, out float mournSide, out _) ? new Vector2(mournSide, .5f)
            : now < _glanceUntil ? _glance : dark ? new Vector2(toward.X * .4f, .8f) : toward;
        _look += (want - _look) * (1 - Mathf.Exp(-4 * dt));
        // Like the plants, a face at rest is redrawn every other frame, the faces taking turns.
        bool moving = sprite.BodyMoving || Mathf.Abs(_shown - target) > .001f || now - _blinkStart < 200;
        if ((_shown > .001f || target > 0) && (moving || GraphicsQuality.PlantBreathInterval <= 1
            || (Engine.GetProcessFrames() + (ulong)_stagger) % (ulong)GraphicsQuality.PlantBreathInterval == 0)) QueueRedraw();
    }

    public override void _Draw()
    {
        if (_shown <= .001f || GetParent() is not PlantSprite sprite) return;
        if (!Anchor(sprite, out var at, out float width, out var place)) return;
        double now = Time.GetTicksMsec();
        // Far away the face grows a little against its plant, so it still reads.
        float boost = Mathf.Clamp(MinEyePixels / Mathf.Max(width * .34f, .01f), 1, Rig != null && !Vine ? 1.25f : MaxBoost);
        width *= boost;
        float size = width * .34f * (1 - .05f * _lid), gap = width * place.Gap * (1 - .04f * _lid);
        var shift = new Vector2(_look.X * .075f, _look.Y * .055f) * width + new Vector2(0, width * .03f * _lid);
        float blink = (float)((now - _blinkStart) / 150.0);
        bool shut = blink is >= 0 and < 1 || _shut > .5f;
        // Waking: closed, then half, then open.
        int kind = _glad > .5f ? 3 : shut || _shown < .45f ? 2 : _lid > .5f || _shown < .85f ? 1 : 0;
        float alpha = Mathf.Clamp(_shown * 2.5f, 0, 1);
        // In the dark the face dims with its plant (it is not under the plant's shader), the pale pad most of all.
        float lit = Mathf.Clamp(sprite.LightNow / .6f, 0, 1);
        float shade = Mathf.Lerp(.5f, 1, lit), pad = place.Pad * Mathf.Lerp(.3f, 1, lit);
        var tint = new Color(shade, shade, shade, alpha);
        float tilt = Mathf.DegToRad(place.Tilt);
        var texture = Eyes();
        if (Vine) DrawBud(at + shift * .3f, width, shade, alpha);
        for (int side = -1; side <= 1; side += 2)
        {
            // The left eye is the right one mirrored, so lids and arcs slope outward on both.
            DrawSetTransform(at + shift + new Vector2(side * gap, 0).Rotated(tilt), tilt, new Vector2(side, 1));
            if (pad > 0)
                DrawTextureRectRegion(texture, new Rect2(-size * .72f, -size * .72f, size * 1.44f, size * 1.44f),
                    new Rect2(4 * Cell, 0, Cell, Cell), new Color(shade, shade, shade, alpha * pad));
            DrawTextureRectRegion(texture, new Rect2(-size * .5f, -size * .5f, size, size),
                new Rect2(kind * Cell, 0, Cell, Cell), tint);
        }
        DrawSetTransform(at + shift * .5f, tilt, Vector2.One);
        // The mouth: a small glad arc, or opening and closing while it speaks.
        bool speaking = PlantFaces.Speaking(Slot);
        if ((_glad > .05f || speaking) && !Vine)
        {
            float open = speaking ? .5f + .5f * Mathf.Sin((float)now / 1000f * 13f) : 0;
            float w = width * .15f, y = width * place.MouthY, line = Mathf.Max(1.8f, width * .045f);
            // On a pansy the dark blotch is the mouth and chin: its upper edge lights up in a curve instead.
            var color = place.BrightMouth ? new Color(1, .95f, .72f, alpha * (speaking ? 1 : _glad)) : new Color(Ink, alpha * (speaking ? 1 : _glad));
            if (speaking && open > .25f)
                DrawArc(new Vector2(0, y), w * .45f * open + line * .5f, 0, Mathf.Tau, 14, color, line, true);
            else
                DrawArc(new Vector2(0, y - w * .55f), w, Mathf.DegToRad(35), Mathf.DegToRad(145), 10, color, line, true);
        }
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
    }

    private static readonly Color BudLit = new(.40f, .62f, .24f), BudShade = new(.14f, .30f, .13f), BudInk = new(.05f, .14f, .07f);

    /// <summary>The vine's head: a small closed leaf bud at its tip, the eyes on it (a teardrop, darker on one side,
    /// an ink edge and a pale tip).</summary>
    private void DrawBud(Vector2 at, float width, float shade, float alpha)
    {
        DrawSetTransform(at, Mathf.DegToRad(-8), Vector2.One);
        float w = width * .46f, up = width * .72f, down = width * .34f;
        const int n = 9;
        var points = new Vector2[n * 2];
        for (int i = 0; i < n; i++)
        {
            // From the bottom round up to the point: wide low, narrowing to the tip.
            float t = i / (float)(n - 1), y = Mathf.Lerp(down, -up, t);
            float half = w * Mathf.Sqrt(Mathf.Max(0, Mathf.Sin(Mathf.Pow(t, .7f) * Mathf.Pi))) * (1 - .35f * t);
            points[i] = new Vector2(half, y);
            points[n * 2 - 1 - i] = new Vector2(-half, y);
        }
        Color Tone(Color c) => new(c.R * shade, c.G * shade, c.B * shade, alpha);
        var colors = new Color[n * 2];
        for (int i = 0; i < n * 2; i++) colors[i] = Tone(i < n ? BudShade : BudLit);
        DrawPolygon(points, colors);
        var edge = new Vector2[n * 2 + 1];
        points.CopyTo(edge, 0);
        edge[^1] = points[0];
        DrawPolyline(edge, Tone(BudInk), Mathf.Max(1.2f, width * .05f), true);
    }
}
