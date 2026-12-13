using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.GearMounts;

/// <summary>Clothing for the gear mounts of custom bodies. Needs the MOUNT slot in its Clothing component.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WGMountGearComponent : Component
{
    /// <summary>The mounts it fits.</summary>
    [DataField(required: true)]
    public HashSet<ProtoId<WGGearMountPrototype>> Fits = new();

    /// <summary>The state of its own sprite it is drawn with when worn.</summary>
    [DataField]
    public string State = "equipped-MOUNT";
}
