using Content.Shared._WG.BodyRig;
using Content.Shared._WG.EmoteVoices;
using Content.Shared._WG.Genitals.Profile;
using Content.Shared._WG.InnateOrgans;
using Content.Shared._WG.Voice;
using Content.Shared.Speech;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Cloning;

/// <summary>Per-character data a genetic record keeps, since the body may be gone by the time it is cloned.</summary>
public sealed class WGCloneTemplate
{
    public SpeechVoice? Voice;

    public List<ProtoId<EmoteVoicePrototype>>? EmoteVoices;

    public float EmotePitch = EmoteVoiceRules.DefaultPitch;

    public bool HasSpeech;

    public ProtoId<SpeechSoundsPrototype>? SpeechSounds;

    public bool HasGenitals;

    public GenitalProfile? Genitals;

    /// <summary>The custom body, whose hash is in the appearance.</summary>
    public BodyRigData? Body;

    /// <summary>The organs picked for the character.</summary>
    public List<WGOrganPick>? InnateOrgans;

    /// <summary>The height a reshaped slime came with, or null for one that kept it.</summary>
    public float? OwnHeight;
}
