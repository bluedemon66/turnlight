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
    /// <summary>Source pixels per cell width (阳光花: measured so that its picture spans two cells).</summary>
    public required float CellPx { get; init; }
    /// <summary>Cells the plant covers across (阳光花 2).</summary>
    public required int Span { get; init; }
    /// <summary>Picture per state; index as PlantSprite.Seed … PlantSprite.Remains.</summary>
    public required Texture2D[] Art { get; init; }
    /// <summary>Landmarks per state, bottom to top: ground, foliage, 62 %, 76 %, 88 %, top. Empty for the seed.</summary>
    public required Vector3[][] Profiles { get; init; }
    /// <summary>Bottom middle of the seed picture, where it touches the soil.</summary>
    public required Vector2 SeedOrigin { get; init; }
    public required Texture2D Icon { get; init; }

    /// <summary>The lantern grass mother's side lanterns fold in while it grows; no other picture has them.</summary>
    public bool SideFold => Id == "lantern";
}

public static class PlantCatalog
{
    public const string Default = "lantern";
    private const string Root = "res://art/plants";
    private static readonly string[] States = { "seed", "seedling", "normal", "mother", "wilted", "remains" };
    private static readonly string[] FileStates = { "0_seed", "1_seedling", "2_normal", "3_mother", "4_wilted", "5_remains" };

    // The lantern grass keeps the landmarks set by hand for the motion study
    // (植物动画制作/lantern-grass-motion.html); its profile.json is computed and differs a little.
    private static readonly Vector3[][] LanternByHand =
    {
        Array.Empty<Vector3>(),
        new Vector3[] { new(146, 274, 112), new(144, 211, 130), new(116, 125, 66), new(111, 102, 61), new(111, 75, 76), new(144, 13, 93) },
        new Vector3[] { new(177, 474, 205), new(174, 398, 251), new(173, 300, 160), new(171, 221, 169), new(170, 135, 169), new(211, 14, 132) },
        new Vector3[] { new(276, 552, 350), new(282, 438, 470), new(286, 318, 208), new(278, 239, 197), new(276, 146, 216), new(325, 13, 156) },
        new Vector3[] { new(193, 346, 257), new(188, 315, 296), new(111, 268, 120), new(104, 207, 133), new(102, 136, 127), new(159, 14, 161) },
    };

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

    private static void Load()
    {
        if (_all != null) return;
        using var index = JsonDocument.Parse(FileAccess.GetFileAsString($"{Root}/plants.json"));
        _all = new Dictionary<string, PlantSpecies>();
        var ids = new List<string>();
        foreach (var entry in index.RootElement.EnumerateObject())
        {
            string id = entry.Name;
            ids.Add(id);
            _all[id] = Read(id, entry.Value);
        }
        _ids = ids.ToArray();
    }

    private static PlantSpecies Read(string id, JsonElement info)
    {
        string folder = $"{Root}/{id}";
        using var profile = JsonDocument.Parse(FileAccess.GetFileAsString($"{folder}/profile.json"));
        var p = profile.RootElement;
        var profiles = new Vector3[States.Length][];
        profiles[0] = Array.Empty<Vector3>();
        for (int i = 1; i < States.Length; i++)
            profiles[i] = Steady(p.GetProperty(States[i]).GetProperty("points").EnumerateArray()
                .Select(v => new Vector3(v[0].GetSingle(), v[1].GetSingle(), v[2].GetSingle())).ToArray());
        if (id == "lantern")
            for (int i = 1; i < LanternByHand.Length; i++) profiles[i] = LanternByHand[i];
        var origin = p.GetProperty("seed").GetProperty("origin");
        return new PlantSpecies
        {
            Id = id,
            Name = info.GetProperty("name").GetString() ?? id,
            CellPx = info.GetProperty("cell_px").GetSingle(),
            Span = info.GetProperty("span").GetInt32(),
            Art = FileStates.Select(s => GD.Load<Texture2D>($"{folder}/{id}_{s}.png")).ToArray(),
            Profiles = profiles,
            SeedOrigin = new Vector2(origin[0].GetSingle(), origin[1].GetSingle()),
            Icon = GD.Load<Texture2D>($"{folder}/seed_{id}.png"),
        };
    }

    /// <summary>
    /// The computed landmarks take the middle and width of whatever the plant covers at each height,
    /// so they jump where a flower head leans out to one side. Bending the strips along them tears
    /// the picture in the stage motions (速生草, 阳光花 wilting; 三色堇 growing). Keep their heights,
    /// but put every landmark over the root and give them one width (the widest), so the motions only
    /// stretch and lean the plant as a whole.
    /// </summary>
    private static Vector3[] Steady(Vector3[] points)
    {
        points = Ordered(points);
        float x = points[0].X, width = points.Max(v => v.Z);
        return points.Select(v => new Vector3(x, v.Y, width)).ToArray();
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
