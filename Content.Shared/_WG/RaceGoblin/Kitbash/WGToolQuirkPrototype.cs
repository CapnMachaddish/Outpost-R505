using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.RaceGoblin.Kitbash;

/// <summary>Something odd about a tool that a goblin put together. It never changes what the tool can do.</summary>
[Prototype("wgToolQuirk")]
public sealed partial class WGToolQuirkPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>What a close look says about it.</summary>
    [DataField(required: true)]
    public LocId Examine;

    /// <summary>What its user reads when it acts up.</summary>
    [DataField]
    public LocId? Popup;

    /// <summary>What everyone near hears when it acts up.</summary>
    [DataField]
    public SoundSpecifier? Sound;

    /// <summary>Something harmless to look at, spawned when it acts up.</summary>
    [DataField]
    public EntProtoId? Effect;

    /// <summary>How likely it is to act up each time the tool is used.</summary>
    [DataField]
    public float Chance = 1f;
}
