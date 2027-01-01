using System.Linq;
using Content.Shared._WG.EmoteVoices;
using Robust.Shared.Prototypes;

namespace Content.Shared.Preferences;

/// <summary>The scream, laugh, extra emotes and emote pitch chosen in the creator.</summary>
public sealed partial class HumanoidCharacterProfile
{
    /// <summary>Scream chosen in the creator; null keeps the species' own.</summary>
    [DataField]
    public ProtoId<EmoteVoicePrototype>? ScreamVoice { get; private set; }

    /// <summary>Laugh chosen in the creator; null keeps the species' own.</summary>
    [DataField]
    public ProtoId<EmoteVoicePrototype>? LaughVoice { get; private set; }

    /// <summary>Emotes the character can use on top of their species' own, with the sound each one makes.</summary>
    [DataField]
    public List<ProtoId<EmoteVoicePrototype>> ExtraEmotes { get; set; } = new();

    /// <summary>Pitch of every vocal emote as a multiple of its usual pitch.</summary>
    [DataField]
    public float EmotePitch { get; set; } = EmoteVoiceRules.DefaultPitch;

    /// <summary>A copy with the given scream; null keeps the species' own.</summary>
    public HumanoidCharacterProfile WithScreamVoice(ProtoId<EmoteVoicePrototype>? voice)
    {
        return new(this) { ScreamVoice = voice };
    }

    /// <summary>A copy with the given laugh; null keeps the species' own.</summary>
    public HumanoidCharacterProfile WithLaughVoice(ProtoId<EmoteVoicePrototype>? voice)
    {
        return new(this) { LaughVoice = voice };
    }

    /// <summary>A copy with the given extra emotes.</summary>
    public HumanoidCharacterProfile WithExtraEmotes(IEnumerable<ProtoId<EmoteVoicePrototype>> extras)
    {
        return new(this) { ExtraEmotes = new List<ProtoId<EmoteVoicePrototype>>(extras) };
    }

    /// <summary>A copy with the given emote pitch.</summary>
    public HumanoidCharacterProfile WithEmotePitch(float pitch)
    {
        return new(this) { EmotePitch = pitch };
    }

    private bool ExtraEmotesEqual(HumanoidCharacterProfile other)
    {
        return EmotePitch.Equals(other.EmotePitch) && ExtraEmotes.SequenceEqual(other.ExtraEmotes);
    }

    /// <summary>Drops voices that no longer exist or belong to another emote, and brings the pitch into its range.</summary>
    private void EnsureValidEmoteVoices(IPrototypeManager prototypeManager)
    {
        ScreamVoice = EmoteVoiceRules.Sanitize(ScreamVoice, EmoteVoiceRules.Scream, prototypeManager);
        LaughVoice = EmoteVoiceRules.Sanitize(LaughVoice, EmoteVoiceRules.Laugh, prototypeManager);
        ExtraEmotes = EmoteVoiceRules.SanitizeExtras(ExtraEmotes, prototypeManager);
        EmotePitch = EmoteVoiceRules.SanitizePitch(EmotePitch);
    }
}
