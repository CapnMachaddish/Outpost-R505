using Robust.Shared.Prototypes;

namespace Content.Server._WG.Numob;

/// <summary>The weapon, ammo and extras a mob is armed with on spawn.</summary>
[Prototype]
public sealed partial class MobWeaponKitPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>The worn item that names this kit.</summary>
    [DataField]
    public EntProtoId? Glove;

    /// <summary>Mob prototypes that get this kit with no marker item.</summary>
    [DataField]
    public List<EntProtoId> Mobs = new();

    /// <summary>The weapon the mob holds, used when its loot gives it no gun.</summary>
    [DataField]
    public EntProtoId? Weapon;

    /// <summary>An item held in the other hand.</summary>
    [DataField]
    public EntProtoId? Offhand;

    /// <summary>A second weapon stowed in a bag.</summary>
    [DataField]
    public EntProtoId? Sidearm;

    /// <summary>What the weapon loads with, and what the spares are.</summary>
    [DataField]
    public EntProtoId? Ammo;

    /// <summary>How many spare ammo items the mob carries.</summary>
    [DataField]
    public int Spares;

    /// <summary>Leaves the worn item that names the kit on the mob.</summary>
    [DataField]
    public bool KeepMarker;
}
