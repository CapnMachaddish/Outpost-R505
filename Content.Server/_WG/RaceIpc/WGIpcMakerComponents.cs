using Content.Shared._WG.RaceIpc;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.RaceIpc;

/// <summary>A maker's limb kit, which an IPC fits to its own arms or legs.</summary>
[RegisterComponent]
public sealed partial class WGIpcMakerKitComponent : Component
{
    [DataField(required: true)]
    public ProtoId<WGIpcMakerPrototype> Maker;

    [DataField]
    public TimeSpan FitTime = TimeSpan.FromMinutes(2);

    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/Items/ratchet.ogg");
}

/// <summary>
/// A limb a maker's kit was fitted to. It stays with the limb when it comes off. A limb that only looks like the maker's
/// doesn't have it.
/// </summary>
[RegisterComponent]
public sealed partial class WGIpcMakerPartComponent : Component
{
    [DataField]
    public ProtoId<WGIpcMakerPrototype> Maker;

    /// <summary>When the kit was fitted: of two whole pairs on one body, the newer counts.</summary>
    [DataField]
    public TimeSpan FittedAt;
}
