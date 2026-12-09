using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;

namespace OneBeam.Levels.Presentation.Chamber;

/// <summary>
/// One kind of plant as drawn: its six pictures (seed, seedling, normal, mother, wilted, remains),
/// the landmarks of each picture and its scale. Read from art/plants (植物美术生产 handoff).
/// </summary>
public sealed class PlantSpecies
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    /// <summary>Source pixels per cell width from the art handoff.</summary>
    public required float CellPx { get; init; }
    /// <summary>Art width in cells from the gallery index.</summary>
    public required int Span { get; init; }
    /// <summary>Picture per state; index as PlantSprite.Seed … PlantSprite.Remains.</summary>
    public required Texture2D[] Art { get; init; }
    /// <summary>Landmarks per state, bottom to top: ground, foliage, 62 %, 76 %, 88 %, top. Empty for the seed.</summary>
    public required Vector3[][] Profiles { get; init; }
    /// <summary>Bottom middle of the seed picture, where it touches the soil.</summary>
    public required Vector2 SeedOrigin { get; init; }
    public required Texture2D Icon { get; init; }
    /// <summary>Folder under art/plants (the three pansy forms share "pansy").</summary>
    public required string Folder { get; init; }

    /// <summary>The lantern grass mother's side lanterns fold in while it grows; no other picture has them.</summary>
    public bool SideFold => Id == "lantern";
}

/// <summary>Frames of one change, all the same size and in the plant pictures' pixel scale.</summary>
/// <param name="First">The frame the sequence starts at. A pansy turn starts at 4: by then its petals have
/// already changed colour one by one (the turn progress), so only the drawn opening is played.</param>
public sealed record PlantFrames(Texture2D[] Images, Vector2 Origin, int First = 0);

public static class PlantCatalog
{
    public const string Default = "lantern";
    private const string Root = "res://art/plants";
    private static readonly string[] States = { "seed", "seedling", "normal", "mother", "wilted", "remains" };
    private static Dictionary<string, PlantSpecies>? _all;
    private static string[]? _ids;

    /// <summary>Species ids in the order of plants.json.</summary>
    public static IReadOnlyList<string> Ids
    {
        get { Load(); return _ids!; }
    }

    public static PlantSpecies Get(string? id)
    {
        Load();
        return id != null && _all!.TryGetValue(id, out var s) ? s : _all![Default];
    }

    public static bool Has(string id)
    {
        Load();
        return _all!.ContainsKey(id);
    }

    private static readonly Dictionary<string, PlantFrames?> FrameSets = new();

    /// <summary>
    /// Hand-drawn frames of one change of a plant (12-06, Codex): "sprout" seed → seedling, "bloom" normal → mother,
    /// "turn_cy" / "turn_yg" / "turn_gc" between the pansy forms. Null when that plant has none; loaded on first use.
    /// Files: art/plants/&lt;folder&gt;/frames/&lt;segment&gt;_0…7.png and frames.json (origin = where the stem meets the soil).
    /// </summary>
    public static PlantFrames? Frames(string folder, string segment)
    {
        string key = $"{folder}/{segment}";
        if (FrameSets.TryGetValue(key, out var known)) return known;
        PlantFrames? set = null;
        string index = $"{Root}/{folder}/frames/frames.json";
        if (FileAccess.FileExists(index))
        {
            using var doc = JsonDocument.Parse(FileAccess.GetFileAsString(index));
            if (doc.RootElement.TryGetProperty(segment, out var info))
            {
                var origin = info.GetProperty("origin");
                set = new PlantFrames(
                    Enumerable.Range(0, info.GetProperty("count").GetInt32())
                        .Select(i => LoadTexture($"{Root}/{folder}/frames/{segment}_{i}.png")).ToArray(),
                    new Vector2(origin[0].GetSingle(), origin[1].GetSingle()), segment.StartsWith("turn_") ? 4 : 0);
            }
        }
        return FrameSets[key] = set;
    }

    private static readonly string[] Segments = { "sprout", "bloom", "turn_cy", "turn_yg", "turn_gc" };

    /// <summary>
    /// Read the drawn frames of these species now (their folders), so the first sprout or bloom of a day does
    /// not stall the picture while eight PNGs are decoded: a frame sequence runs on the clock and would be half over.
    /// </summary>
    public static void PreloadFrames(IEnumerable<string> species)
    {
        foreach (string folder in species.Select(id => Get(id).Folder).Distinct())
            foreach (string segment in Segments) Frames(folder, segment);
    }

    private static Texture2D? _petalOrder;
    /// <summary>
    /// 三色堇: which petal changes colour when (R: 0 first … 1 last, A: the flowers), in the crop box the three
    /// mother pictures share. plant_lit.gdshader uses it to show the turn progress petal by petal.
    /// </summary>
    public static Texture2D PetalOrder => _petalOrder ??= LoadTexture($"{Root}/pansy/pansy_petal_order.png");

    private static readonly Dictionary<string, Texture2D> Pieces = new();
    public static Texture2D Piece(string name) { Load(); return Pieces[name]; }

    private static void Load()
    {
        if (_all != null) return;
        using var index = JsonDocument.Parse(FileAccess.GetFileAsString($"{Root}/plants.json"));
        _all = new Dictionary<string, PlantSpecies>();
        foreach (var item in index.RootElement.GetProperty("_parts").EnumerateObject())
            Pieces[item.Name] = LoadTexture($"{Root}/{item.Value.GetString()}");
        var ids = new List<string>();
        foreach (var entry in index.RootElement.EnumerateObject())
        {
            string id = entry.Name;
            if (id == "_parts") continue;
            if (id == "pansy")
            {
                foreach (var form in entry.Value.GetProperty("forms_order").EnumerateArray())
                {
                    string variant = $"pansy_{form.GetString()}";
                    ids.Add(variant);
                    _all[variant] = Read(id, entry.Value, variant: variant, form: $"pansy_3_mother_{form.GetString()}");
                }
            }
            else
            {
                ids.Add(id);
                _all[id] = Read(id, entry.Value);
                // Another mother picture of the same plant (折光蕨结籽后: fern_3_mother_seeded → "fern_seeded").
                if (entry.Value.TryGetProperty("forms", out var forms))
                    foreach (var form in forms.EnumerateObject())
                    {
                        string variant = $"{id}_{form.Name[(form.Name.LastIndexOf('_') + 1)..]}";
                        ids.Add(variant);
                        _all[variant] = Read(id, entry.Value, variant: variant, form: form.Name);
                    }
            }
        }
        _ids = ids.ToArray();
    }

    private static Texture2D LoadTexture(string path)
    {
        if (ResourceLoader.Exists(path) && GD.Load<Texture2D>(path) is { } imported) return imported;
        using var image = Image.LoadFromFile(path);
        if (image == null || image.IsEmpty()) throw new InvalidOperationException($"无法读取植物图 {path}");
        return ImageTexture.CreateFromImage(image);
    }

    private static PlantSpecies Read(string id, JsonElement info, string? variant = null, string? form = null)
    {
        string folder = $"{Root}/{id}";
        using var profile = JsonDocument.Parse(FileAccess.GetFileAsString($"{folder}/profile.json"));
        var p = profile.RootElement;
        var profiles = new Vector3[States.Length][];
        var keys = (string[])States.Clone();
        var files = States.Select(k => info.GetProperty("states").GetProperty(k).GetString()!).ToArray();
        if (form != null) { keys[3] = form; files[3] = info.GetProperty("forms").GetProperty(form).GetString()!; }
        bool isBranch = variant == "sunbloom_branch";
        if (isBranch)
        {
            var states = info.GetProperty("branch").GetProperty("states");
            string[] parts = { "1_sprout","1_sprout","2_grown","2_grown","4_wilted","5_remains" };
            for (int i = 0; i < parts.Length; i++) { keys[i] = $"sunbloom_branch_{parts[i]}"; files[i] = states.GetProperty(keys[i]).GetString()!; }
        }
        profiles[0] = Array.Empty<Vector3>();
        for (int i = 1; i < States.Length; i++)
            profiles[i] = Ordered(p.GetProperty(keys[i]).GetProperty("points").EnumerateArray()
                .Select(v => new Vector3(v[0].GetSingle(), v[1].GetSingle(), v[2].GetSingle())).ToArray());
        var origin = p.GetProperty("seed").GetProperty("origin");
        return new PlantSpecies
        {
            Id = variant ?? id,
            Folder = id,
            Name = isBranch ? "光络根" : info.GetProperty("name").GetString() ?? id,
            CellPx = (isBranch ? info.GetProperty("branch") : info).GetProperty("cell_px").GetSingle(),
            Span = info.GetProperty("span").GetInt32(),
            Art = files.Select(file => LoadTexture($"{Root}/{file}")).ToArray(),
            Profiles = profiles,
            SeedOrigin = new Vector2(origin[0].GetSingle(), origin[1].GetSingle()),
            // 12-06: the light mother's seed is the mutant seed a pansy bears; it has its own icon.
            // ResourceLoader, not FileAccess: an exported game has only the imported picture, not the .png itself.
            Icon = LoadTexture(ResourceLoader.Exists($"{folder}/seed_{id}_mutant.png") ? $"{folder}/seed_{id}_mutant.png" : $"{folder}/seed_{id}.png"),
        };
    }

    /// <summary>
    /// The bending code walks landmarks from the ground up and divides by the gap between them,
    /// so each must sit at least a pixel above the one below.
    /// </summary>
    private static Vector3[] Ordered(Vector3[] points)
    {
        for (int i = 1; i < points.Length; i++)
            if (points[i].Y > points[i - 1].Y - 1)
                points[i] = points[i] with { Y = points[i - 1].Y - 1 };
        return points;
    }
}
