using Content.Shared._WG.EmoteVoices;
using Content.Shared.Chat.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.EmoteVoices;

/// <summary>The emote voices a character chose, laid over their species' emote sounds.</summary>
[RegisterComponent]
[Access(typeof(EmoteVoiceSystem))]
public sealed partial class EmoteVoiceComponent : Component
{
    /// <summary>The chosen voices, laid over the species' emote sounds.</summary>
    [DataField]
    public List<ProtoId<EmoteVoicePrototype>> Voices = new();

    /// <summary>Pitch of every vocal emote as a multiple of its usual pitch.</summary>
    [DataField]
    public float Pitch = EmoteVoiceRules.DefaultPitch;

    /// <summary>The emotes the voices allowed that the species could not use, taken back when the voices change.</summary>
    [DataField]
    public List<ProtoId<EmotePrototype>> Granted = new();
}
