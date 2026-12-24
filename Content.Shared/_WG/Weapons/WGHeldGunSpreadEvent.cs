using Content.Shared.Weapons.Ranged.Components;

namespace Content.Shared._WG.Weapons;

/// <summary>
/// Raised on whoever holds a gun once the gun has worked out its own spread, two-handed grip and attachments included,
/// so what the holder does to it applies to the spread the gun really has.
/// </summary>
[ByRefEvent]
public record struct WGHeldGunSpreadEvent(Entity<GunComponent> Gun, Angle MinAngle, Angle MaxAngle, Angle AngleIncrease);
