using System.Text.Json;
using System.Text.Json.Serialization;
using Content.Shared._WG.Guidebook.Account;

namespace Content.Server._WG.Guidebook.Account;

/// <summary>Reads and writes <see cref="WGGuideAccountData"/> as the database stores it.</summary>
public static class WGGuideAccountSerializer
{
    private static readonly JsonSerializerOptions Json = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static string Serialize(WGGuideAccountData data)
    {
        return JsonSerializer.Serialize(data, Json);
    }

    /// <summary>
    /// A document from the database, or null when it can't be read. Fields this version doesn't know, such as ones a
    /// newer version wrote, are skipped.
    /// </summary>
    public static WGGuideAccountData? Deserialize(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<WGGuideAccountData>(json, Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
