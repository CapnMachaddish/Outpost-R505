using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;
using Robust.Shared.Utility;

namespace Content.Shared._Goobstation.Weapons.AmmoSelector;

[Prototype("selectableAmmo")]
public sealed partial class SelectableAmmoPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public SpriteSpecifier Icon = default!;

    // WOLFGATE(Weapons) START: Tint greyscale selector icons independently of the gun light
    /// <summary>Optional tint for the radial menu icon.</summary>
    [DataField]
    public Color? IconColor;
    // WOLFGATE END

    [DataField(required: true)]
    public string Desc = default!;

    [DataField(required: true)]
    public EntProtoId ProtoId = default!; // this has to be a string because of how hitscan projectiles work

    [DataField]
    public Color? Color;

    [DataField]
    public float FireCost = 100f;

    [DataField]
    public SoundSpecifier? SoundGunshot;

    // WOLFGATE(Weapons) START: Support individual mode announcements.
    /// <summary>Optional audio path played when the user selects this mode.</summary>
    [DataField]
    public string? SoundSelect;
    // WOLFGATE END

    [DataField]
    public float FireRate = 8f;

    [DataField(customTypeSerializer: typeof(FlagSerializer<SelectableAmmoWeaponFlags>))]
    public int Flags = (int) SelectableAmmoFlags.ChangeWeaponFireCost;
}

public sealed class SelectableAmmoWeaponFlags;

[Serializable, NetSerializable]
[Flags, FlagsFor(typeof(SelectableAmmoWeaponFlags))]
public enum SelectableAmmoFlags
{
    None = 0,
    ChangeWeaponFireCost = 1 << 0,
    ChangeWeaponFireSound = 1 << 1,
    ChangeWeaponFireRate = 1 << 2,
    All = ~None,
}
