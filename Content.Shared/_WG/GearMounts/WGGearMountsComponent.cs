using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.GearMounts;

/// <summary>The gear mounts a body has now, each of which is an inventory slot.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
[Access(typeof(WGGearMountSystem))]
public sealed partial class WGGearMountsComponent : Component
{
    [DataField, AutoNetworkedField]
    public List<WGGearMount> Mounts = new();
}

/// <summary>A gear mount on one part of a custom body.</summary>
/// <param name="Part">The part's index in the body.</param>
/// <param name="PartName">What the body's player called the part.</param>
[Serializable, NetSerializable, DataRecord]
public readonly partial record struct WGGearMount(int Part, ProtoId<WGGearMountPrototype> Type, string PartName)
{
    /// <summary>Unique to the part and the type, so a slot that becomes another type drops what it holds.</summary>
    public string Slot => SlotName(Part, Type);

    public static string SlotName(int part, string type)
    {
        return $"wgmount-{part}-{type}";
    }
}
