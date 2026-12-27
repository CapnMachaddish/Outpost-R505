using Content.Shared.DoAfter;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceHarpy.Repertoire;

/// <summary>
/// A sound a Harpy can learn by listening, and what makes it. Only harmless ones: no guns, bombs, alarms, announcements or
/// xenonids.
/// </summary>
[Prototype("wgMimicSound")]
public sealed partial class WGMimicSoundPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>What it sounds like, such as "an airlock".</summary>
    [DataField(required: true)]
    public LocId Name;

    [DataField(required: true)]
    public SoundSpecifier Sound = default!;

    /// <summary>What it can be learned from: these entities and everything made after them.</summary>
    [DataField(required: true)]
    public List<EntProtoId> Sources = new();
}

/// <summary>A Harpy has listened to something for long enough.</summary>
[Serializable, NetSerializable]
public sealed partial class WGMimicListenDoAfterEvent : SimpleDoAfterEvent;