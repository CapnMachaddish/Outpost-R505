using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Content.Shared._WG.EmoteVoices;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.EmoteVoices;

/// <summary>
/// DB mapping for the extra emotes and the emote pitch, two keys beside the voice settings in profile.speech_voice.
/// A profile without them reads as no extras at the usual pitch. Reading never throws.
/// </summary>
public static class EmoteVoiceJson
{
    private const string ExtrasKey = "ExtraEmotes";
    private const string PitchKey = "EmotePitch";

    /// <summary>The stored voice settings with the emote choices added; unchanged when both are the defaults.</summary>
    public static string AddTo(string voice, IReadOnlyCollection<ProtoId<EmoteVoicePrototype>> extras, float pitch)
    {
        if (extras.Count == 0 && pitch.Equals(EmoteVoiceRules.DefaultPitch) || Parse(voice) is not { } json)
            return voice;

        json[ExtrasKey] = new JsonArray(extras.Select(e => (JsonNode?) JsonValue.Create(e.Id)).ToArray());
        json[PitchKey] = pitch;
        return json.ToJsonString();
    }

    /// <summary>The stored extra emotes. Unknown ids are dropped later by validation.</summary>
    public static List<ProtoId<EmoteVoicePrototype>> ExtrasFromStored(string? stored)
    {
        var extras = new List<ProtoId<EmoteVoicePrototype>>();
        if (Parse(stored)?[ExtrasKey] is not JsonArray array)
            return extras;

        foreach (var node in array)
        {
            if (node is JsonValue value && value.TryGetValue<string>(out var id))
                extras.Add(id);
        }

        return extras;
    }

    /// <summary>The stored emote pitch, or the usual one.</summary>
    public static float PitchFromStored(string? stored)
    {
        return Parse(stored)?[PitchKey] is JsonValue value && value.TryGetValue<float>(out var pitch)
            ? EmoteVoiceRules.SanitizePitch(pitch)
            : EmoteVoiceRules.DefaultPitch;
    }

    private static JsonObject? Parse(string? stored)
    {
        if (string.IsNullOrEmpty(stored))
            return null;

        try
        {
            return JsonNode.Parse(stored) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
