using System;
using System.Collections.Generic;
using Godot;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>
/// 追加版 (12-07) 拟人化: from day 7 the plants have faces — two ink dots for eyes with a point of light, a mouth only
/// at a few moments. Days 1–6 they are samples under a researcher's eye and have none. A face is a small child node
/// of its PlantSprite (<see cref="PlantFace"/>), placed by art/plants/faces.json through the sprite's own row mapping,
/// so it rides the breathing and the sway. FieldOverlay calls <see cref="Tend"/> for every plant it syncs.
/// Switches: interface.plantFaces (off = no faces at all), interface.plantFacesFromDay (7). The day-7 show drives
/// them through <see cref="PlantAwakening"/>: Asleep() when the show starts, Awaken(cell, ringSeconds) at "the plants
/// come alive" (eyes open ring by ring from that cell), Speak(cell, seconds) while the sun flower talks.
/// The face also carries the body language (a hop for a bud, hanging in the dark, opening out when lit, a turn of the
/// head toward a neighbour that died). 窜天竹 and 菩提藤 are drawn by BambooRig: their faces sit on the second
/// internode and on the vine's tip. Wilted plants keep their eyes closed; so does the column, until something happens.
/// Environment, for pictures: PLANT_FACES=0 / 1 overrides the switch; PLANT_FACES_FORCE=normal / happy / dark / shut / asleep.
/// </summary>
public static class PlantFaces
{
    /// <summary>At / Width / Tilt: see art/plants/faces.json. Gap: half the distance between the eyes, in widths.
    /// Pad: a pale pad under each eye (0–1). MouthY: the mouth below the eyes, in widths. BrightMouth: a light curve
    /// (on a dark blotch) instead of an ink one.</summary>
    public sealed record Place(Vector2 At, float Width, float Tilt, float Gap = .22f, float Pad = 0, float MouthY = .27f, bool BrightMouth = false);

    /// <summary>The faces BambooRig places: on a stalk the eyes sit close; the vine's tip gets a pale pad as a head.</summary>
    internal static readonly Place RigPlace = new(Vector2.Zero, 1, 0, .17f, .1f, .3f);
    internal static readonly Place VinePlace = new(Vector2.Zero, 1, 0, .2f, 0);

    public static bool Enabled { get; private set; }
    public static int FromDay { get; private set; } = 7;
    public static string Forced { get; private set; } = "";
    /// <summary>Where the main light falls, in canvas pixels (the faces look that way).</summary>
    public static Vector2 LightAt { get; private set; }

    private static bool _ready, _asleep, _watch;
    private static double _asleepSince, _wakeStart = -1e12;
    private static int _origin = -1;
    private static float _ring = .35f;
    private static int _speakCell = -1;
    private static double _speakUntil;
    private static readonly Dictionary<int, double> _cheer = new();
    private static readonly Dictionary<int, (double At, float Side)> _mourn = new();
    private static double _upUntil, _wideUntil;
    private static readonly Dictionary<string, Dictionary<int, Place>> _places = new();

    private static double Now => Time.GetTicksMsec();

    private static bool _subscribed;

    /// <summary>Listens to the day-7 show. PlantAwakening calls this before it raises anything, so an Asleep() that comes
    /// before any plant was ever drawn (a cold start straight into the show) is not lost.</summary>
    internal static void Subscribe()
    {
        if (_subscribed) return;
        _subscribed = true;
        PlantAwakening.Awakened += Awaken;
        PlantAwakening.Spoke += Speak;
        PlantAwakening.Slept += Asleep;
    }

    private static void Ensure()
    {
        if (_ready) return;
        _ready = true;
        var ui = LevelDemoConfig.Load().Ui;
        string forced = OS.GetEnvironment("PLANT_FACES");
        Enabled = forced == "" ? ui.PlantFaces : forced != "0";
        FromDay = ui.PlantFacesFromDay;
        Forced = OS.GetEnvironment("PLANT_FACES_FORCE").Trim().ToLowerInvariant();
        _watch = OS.GetEnvironment("PLANT_FACES_WATCH") != "";
        Subscribe();
        using var file = FileAccess.Open("res://art/plants/faces.json", FileAccess.ModeFlags.Read);
        if (file == null || Json.ParseString(file.GetAsText()).Obj is not Godot.Collections.Dictionary all) return;
        foreach (var folder in all.Keys)
        {
            if (all[folder].Obj is not Godot.Collections.Dictionary stages) continue;
            var places = new Dictionary<int, Place>();
            foreach (var stage in stages.Keys)
            {
                int index = stage.AsString() switch { "normal" => PlantSprite.Normal, "mother" => PlantSprite.Mother, "wilted" => PlantSprite.Wilted, _ => -1 };
                if (index < 0 || stages[stage].Obj is not Godot.Collections.Dictionary d) continue;
                var at = d["at"].AsGodotArray();
                float Number(string key, float fallback) => d.ContainsKey(key) ? d[key].AsSingle() : fallback;
                places[index] = new Place(new Vector2(at[0].AsSingle(), at[1].AsSingle()), d["width"].AsSingle(), Number("tilt", 0),
                    Number("gap", .22f), Number("pad", 0), Number("mouthY", .27f), d.ContainsKey("brightMouth") && d["brightMouth"].AsBool());
            }
            _places[folder.AsString()] = places;
        }
    }

    public static Place? PlaceOf(PlantSprite sprite) =>
        _places.TryGetValue(sprite.Kind.Folder, out var stages) && stages.TryGetValue(sprite.Index, out var place) ? place : null;

    /// <summary>Every synced plant, every sync: gives the plant its face node once the day has faces.</summary>
    public static void Tend(PlantSprite sprite, int slot, int grid, int day, Vector2 lightAt)
    {
        Ensure();
        LightAt = lightAt;
        // For pictures: with PLANT_FACES_WATCH set, the forced state is read again as it changes (a script sets it between shots).
        if (_watch)
        {
            Forced = OS.GetEnvironment("PLANT_FACES_FORCE").Trim().ToLowerInvariant();
            // PLANT_FACES_TEST=mourn / unfurl / speak (with a number after it to fire again): every plant does it at once.
            string test = OS.GetEnvironment("PLANT_FACES_TEST");
            if (test != _test)
            {
                _test = test;
                if (test.StartsWith("mourn")) for (int i = 0; i < grid * grid; i++) _mourn[i] = (Now, 1);
                if (test.StartsWith("unfurl")) TestUnfurl++;
                if (test.StartsWith("speak")) { _speakCell = -2; _speakUntil = Now + 2000; }
            }
        }
        bool on = Enabled && day >= FromDay;
        var rig = sprite.GetNodeOrNull<BambooRig>("Rig");
        if (rig != null && on)
        {
            // Every plant looks up while a pane breaks, and when the vine has caught the lamp.
            if (rig.Breaking) LookUp(.5f);
            if (rig.VineReached && !_reached.Contains(rig.GetInstanceId())) { _reached.Add(rig.GetInstanceId()); LookUp(4); }
        }
        Give(sprite, "Face", on && (rig != null || _places.ContainsKey(sprite.Kind.Folder)), slot, grid, rig, false);
        Give(sprite, "VineFace", on && rig != null && rig.HasVine, slot, grid, rig, true);
        if (!on) sprite.Droop = 0;
    }

    private static readonly HashSet<ulong> _reached = new();
    private static string _test = "";
    internal static int TestUnfurl { get; private set; }

    private static void Give(PlantSprite sprite, string name, bool wanted, int slot, int grid, BambooRig? rig, bool vine)
    {
        var face = sprite.GetNodeOrNull<PlantFace>(name);
        if (!wanted)
        {
            if (face != null) face.Visible = false;
            return;
        }
        if (face == null)
        {
            face = new PlantFace { Name = name, ZIndex = 1 };
            sprite.AddChild(face);
        }
        face.Visible = true;
        face.Slot = slot;
        face.Grid = grid;
        face.Rig = rig;
        face.Vine = vine;
    }

    /// <summary>Eyes open ring by ring outward from <paramref name="originCell"/> (-1: all at once).</summary>
    public static void Awaken(int originCell, float ringSeconds = .35f)
    {
        _asleep = false;
        _origin = originCell;
        _ring = ringSeconds;
        _wakeStart = Now;
    }

    public static void AwakenAll()
    {
        _asleep = false;
        _wakeStart = -1e12;
    }

    /// <summary>No faces until the next Awaken. A show that is cut short should call AwakenAll; as a guard the sleep
    /// ends by itself after two minutes.</summary>
    public static void Asleep()
    {
        _asleep = true;
        _asleepSince = Now;
    }

    /// <summary>The plant at <paramref name="cell"/> talks for this long (its mouth opens and closes).</summary>
    public static void Speak(int cell, float seconds)
    {
        _speakCell = cell;
        _speakUntil = Now + seconds * 1000;
    }

    /// <summary>The plant at <paramref name="cell"/> is glad for a moment (a bud given to it).</summary>
    public static void Cheer(int cell, float seconds = .9f) => _cheer[cell] = Now + seconds * 1000;

    /// <summary>The plant at <paramref name="deadCell"/> died: its neighbours turn their heads that way, then hang them.</summary>
    public static void Mourn(int deadCell, int grid)
    {
        if (grid <= 0) return;
        int x = deadCell % grid, y = deadCell / grid;
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int nx = x + dx, ny = y + dy;
                if ((dx == 0 && dy == 0) || nx < 0 || ny < 0 || nx >= grid || ny >= grid) continue;
                _mourn[ny * grid + nx] = (Now, dx != 0 ? -dx : (deadCell & 1) == 0 ? 1 : -1);
            }
    }

    /// <summary>Every face looks up, eyes open, for this long (a pane breaking, the lamp caught).</summary>
    public static void LookUp(float seconds) => _upUntil = Math.Max(_upUntil, Now + seconds * 1000);

    /// <summary>Every face awake with open eyes for this long, the dozing column too (the ending).</summary>
    public static void Wide(float seconds) => _wideUntil = Math.Max(_wideUntil, Now + seconds * 1000);

    /// <summary>Every plant gives a small spring at once (the ending: 一起拉).</summary>
    public static void Tug() => Tugs++;
    /// <summary>Every plant opens out for a moment (the ending: the light reaches them all).</summary>
    public static void UnfurlAll() => TestUnfurl++;
    internal static int Tugs { get; private set; }

    internal static bool LookingUp => Now < _upUntil;
    internal static bool WideAwake => Now < _wideUntil || Now < _upUntil + 2500;
    internal static bool Mourning(int slot, out float side, out double since)
    {
        side = 0;
        since = 0;
        if (!_mourn.TryGetValue(slot, out var m) || Now - m.At > 2600) return false;
        side = m.Side;
        since = m.At;
        return true;
    }
    internal static float SpeakingLeft(int slot) => Speaking(slot) ? (float)((_speakUntil - Now) / 1000) : 0;

    /// <summary>0 = no face yet, 1 = awake.</summary>
    internal static float Awake(int slot, int grid)
    {
        if (Forced == "asleep") return 0;
        if (_asleep)
        {
            if (Now - _asleepSince < 120000) return 0;
            _asleep = false;
            _wakeStart = -1e12;
        }
        float rings = 0;
        if (_origin >= 0 && grid > 0)
            rings = new Vector2(slot % grid - _origin % grid, slot / grid - _origin / grid).Length();
        return Mathf.Clamp((float)((Now - _wakeStart) / 1000.0 - rings * _ring) / .45f, 0, 1);
    }

    internal static bool Speaking(int slot) => (slot == _speakCell || _speakCell == -2) && Now < _speakUntil;
    internal static bool Cheering(int slot) => Forced == "happy" || _cheer.TryGetValue(slot, out double until) && Now < until;
}
