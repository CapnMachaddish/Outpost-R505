using Content.Shared.Alert;
using Content.Shared.Chat.Prototypes;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.FarCall;

/// <summary>One kind of loud call: how far it carries, how it sounds, what people read, and whether its own kind can answer.</summary>
[Prototype("wgFarCall")]
public sealed partial class WGFarCallPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>The action that makes the call. Its use delay is the cooldown, which starts once the call is out.</summary>
    [DataField(required: true)]
    public EntProtoId Action;

    /// <summary>How far the call carries in the open, in tiles.</summary>
    [DataField]
    public float Range = 80f;

    /// <summary>Tiles of range each airtight tile on the way takes off.</summary>
    [DataField]
    public float WallLoss = 6f;

    /// <summary>How long the caller stands still before the call is out.</summary>
    [DataField]
    public TimeSpan WindUp = TimeSpan.FromSeconds(2);

    /// <summary>The emote whose sound in the caller's own voice is the call.</summary>
    [DataField]
    public ProtoId<EmotePrototype>? Emote;

    /// <summary>The sound of a caller with no voice of its own for <see cref="Emote"/>.</summary>
    [DataField]
    public SoundSpecifier? Sound;

    /// <summary>Volume added to the sound for someone right beside the caller. It falls off with distance.</summary>
    [DataField]
    public float Volume = 4f;

    /// <summary>Shown over a caller getting ready. Gets $user.</summary>
    [DataField(required: true)]
    public LocId Ready;

    /// <summary>What anyone in earshot reads. Gets $where.</summary>
    [DataField(required: true)]
    public LocId Heard;

    /// <summary>What those with the same call read instead. Gets $name and $where.</summary>
    [DataField(required: true)]
    public LocId HeardKin;

    /// <summary>The alert those with the same call can click to answer. None makes a call nobody answers.</summary>
    [DataField]
    public ProtoId<AlertPrototype>? AnswerAlert;

    /// <summary>How long the call can be answered for.</summary>
    [DataField]
    public TimeSpan AnswerTime = TimeSpan.FromSeconds(20);

    /// <summary>What the caller reads for each answer. Gets $name and $where.</summary>
    [DataField]
    public LocId? Answered;
}
