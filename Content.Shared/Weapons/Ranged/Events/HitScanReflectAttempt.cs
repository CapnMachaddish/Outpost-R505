using System.Numerics;
using Content.Shared.Damage;
using Content.Shared.Weapons.Reflect;

namespace Content.Shared.Weapons.Ranged.Events;

/// <summary>
/// Shot may be reflected by setting <see cref="Reflected"/> to true
/// and changing <see cref="Direction"/> where shot will go next
/// </summary>
[ByRefEvent]
public record struct HitScanReflectAttemptEvent(EntityUid? Shooter, EntityUid SourceItem, ReflectType Reflective,
    // WOLFGATE(EnergyShield) START: the beam itself, so a running energy field can meet it before a reflector does
    // Vector2 Direction, bool Reflected, DamageSpecifier? Damage); // WD EDIT
    Vector2 Direction, bool Reflected, DamageSpecifier? Damage, EntityUid? Beam = null); // WD EDIT
    // WOLFGATE END
