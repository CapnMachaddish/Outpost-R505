using Robust.Shared.Map;

namespace Content.Server._WG.Numob;

/// <summary>Where and when a mob may throw a grenade. Set on the HTN task that throws it.</summary>
/// <param name="BlastRadius">Nobody the thrower spares may stand within this of where it lands, nor may it.</param>
/// <param name="HostileRange">The farthest a hostile may be for it to throw at it.</param>
/// <param name="ThrowRange">The farthest it throws.</param>
/// <param name="LandNear">The farthest from the hostile it may land.</param>
/// <param name="MinUnseen">Seconds the hostile must have been out of its sight.</param>
/// <param name="GroupCooldown">Seconds before anyone of its group (<see cref="MobGroupKey"/>) throws again.</param>
/// <param name="MinFuse">The least fuse, in seconds, left when it lands: the time to react to the shout.</param>
public readonly record struct MobGrenadeRules(
    float BlastRadius,
    float HostileRange,
    float ThrowRange,
    float LandNear,
    float MinUnseen,
    float GroupCooldown,
    float MinFuse);

/// <summary>A hostile to throw at and where it is taken to be.</summary>
public readonly record struct MobGrenadeTarget(EntityUid Uid, MapCoordinates Position);

/// <summary>
/// Raised on a mob before it plans or arms a grenade. A handler may stop the throw and give the time it holds an armed
/// grenade before letting go. Throws share a cooldown by the mob's <see cref="MobGroupKey"/>.
/// </summary>
[ByRefEvent]
public record struct MobGrenadeAttemptEvent(bool Cancelled = false, float CookTime = 0f);

/// <summary>
/// Raised on a mob planning a grenade, to name the hostiles worth one, best first. A handler that sets
/// <see cref="Handled"/> replaces numob's own pick: its hostile, once out of sight for the rules' time.
/// </summary>
[ByRefEvent]
public record struct MobGrenadeTargetsEvent(MobGrenadeRules Rules, EntityUid? Preferred, List<MobGrenadeTarget> Targets)
{
    public bool Handled;
}

/// <summary>
/// Raised on a thrower for each living mob near a throw, to ask whether the blast must spare it. Unhandled, it spares
/// everyone not hostile to the thrower. Either way a mob already down is not spared by a thrower whose
/// <see cref="MobGrenadeComponent.SpareDowned"/> is off.
/// </summary>
[ByRefEvent]
public record struct MobGrenadeSpareEvent(EntityUid Other, bool Spare = false, bool Handled = false);
