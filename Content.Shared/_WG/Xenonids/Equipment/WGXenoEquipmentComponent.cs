using Content.Shared.Whitelist;

namespace Content.Shared._WG.Xenonids.Equipment;

/// <summary>What a xenonid may use. Anything on none of the lists is closed to it, so a new machine needs no entry.</summary>
[RegisterComponent, Access(typeof(WGXenoEquipmentSystem))]
public sealed partial class WGXenoEquipmentComponent : Component
{
    /// <summary>The hive's own: used and operated freely, windows included.</summary>
    [DataField(required: true)]
    public EntityWhitelist Hive = new();

    /// <summary>Handled but never operated: bodies, doors and ways through.</summary>
    [DataField(required: true)]
    public EntityWhitelist Handled = new();

    /// <summary>Handled like the above, unless it is one of <see cref="Machines"/>: lockers, beds and chairs.</summary>
    [DataField]
    public EntityWhitelist? Furniture;

    /// <summary>What makes a piece of furniture a machine.</summary>
    [DataField]
    public EntityWhitelist? Machines;
}
