using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OneBeam.Levels.Domain;

/// <summary>
/// Reads the campaign data: data/species.json (every plant, core and extension) and data/days.json
/// (panes, fog vents, the seed shop and the ten days). Plain C#, so the rule tests read the same files.
/// </summary>
public static class CampaignData
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private sealed record SpeciesFile(List<SpeciesDefinition> Species);

    private sealed record DaysFile(List<PaneDefinition>? Panes, Dictionary<string, double[]>? Vents,
        Dictionary<string, int>? Shop, List<LevelDefinition> Days);

    public static (CampaignRules Campaign, LevelDefinition[] Days) Parse(string speciesJson, string daysJson)
    {
        var species = JsonSerializer.Deserialize<SpeciesFile>(speciesJson, Options)?.Species
            ?? throw new InvalidOperationException("species.json has no species.");
        var days = JsonSerializer.Deserialize<DaysFile>(daysJson, Options)
            ?? throw new InvalidOperationException("days.json is empty.");
        var campaign = new CampaignRules
        {
            Species = species,
            Panes = days.Panes ?? new List<PaneDefinition>(),
            Vents = days.Vents ?? new Dictionary<string, double[]>(),
            Shop = days.Shop ?? new Dictionary<string, int>(),
        };
        var list = days.Days.ToArray();
        for (int i = 0; i < list.Length; i++)
            if (list[i].Number != i + 1) throw new InvalidOperationException("Days must be numbered from 1.");
        foreach (var day in list)
        {
            foreach (var id in (day.Seeds?.Keys ?? Enumerable.Empty<string>()).Concat(day.PlantAt.Select(p => p.Species)))
                if (!campaign.Knows(id)) throw new InvalidOperationException($"Day {day.Number}: unknown species {id}.");
        }
        return (campaign, list);
    }
}
