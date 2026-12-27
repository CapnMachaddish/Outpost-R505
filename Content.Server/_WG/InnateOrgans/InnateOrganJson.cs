using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Content.Shared._WG.Augments;
using Content.Shared._WG.InnateOrgans;

namespace Content.Server._WG.InnateOrgans;

/// <summary>Picked organs as versioned JSON in profile.innate_organs. Reading never throws; what it can't read is left out.</summary>
public static class InnateOrganJson
{
    private const int CurrentVersion = 1;

    private static readonly JsonSerializerOptions Options = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>The column's value, "" for no picks.</summary>
    public static string Serialize(IReadOnlyCollection<WGOrganPick> picks)
    {
        if (picks.Count == 0)
            return string.Empty;

        var stored = new ProfileDto
        {
            V = CurrentVersion,
            Organs = picks.Select(PickDto? (pick) => new PickDto
                {
                    Id = pick.Option.Id,
                    Host = pick.Host.ToString(),
                    Settings = pick.Settings.Count > 0 ? pick.Settings : null,
                })
                .ToList(),
        };
        return JsonSerializer.Serialize(stored, Options);
    }

    /// <summary>The stored picks. Which of them the character may have is up to the profile's validation.</summary>
    public static List<WGOrganPick> Deserialize(string? json, ISawmill? log = null)
    {
        var picks = new List<WGOrganPick>();
        if (string.IsNullOrWhiteSpace(json))
            return picks;

        ProfileDto? stored;
        try
        {
            stored = JsonSerializer.Deserialize<ProfileDto>(json, Options);
        }
        catch (JsonException e)
        {
            log?.Warning($"Unreadable picked organs in a profile: {e.Message}");
            return picks;
        }

        foreach (var pick in stored?.Organs ?? new List<PickDto?>())
        {
            if (pick?.Id is not { Length: > 0 } id)
                continue;

            // One without a part it knows goes where the organ belongs when the profile is validated.
            if (!WGAugmentPlace.TryParse(pick.Host ?? string.Empty, out var host))
                host = WGAugmentSlot.Chest;

            var settings = pick.Settings?.Where(setting => setting.Value != null).ToDictionary(setting => setting.Key, setting => setting.Value);
            picks.Add(new WGOrganPick(id, host, settings));
        }

        return picks;
    }

    private sealed record ProfileDto
    {
        [JsonPropertyName("v")] public int V { get; init; }
        [JsonPropertyName("organs")] public List<PickDto?>? Organs { get; init; }
    }

    private sealed record PickDto
    {
        [JsonPropertyName("id")] public string? Id { get; init; }
        [JsonPropertyName("host")] public string? Host { get; init; }
        [JsonPropertyName("settings")] public Dictionary<string, string>? Settings { get; init; }
    }
}
