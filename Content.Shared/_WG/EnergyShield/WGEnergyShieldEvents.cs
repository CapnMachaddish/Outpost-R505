using Content.Shared._Shitmed.Targeting;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.EnergyShield;

/// <summary>How a hit reached the wearer.</summary>
public enum WGShieldHitKind : byte
{
    /// <summary>Melee, explosions, environment and anything else without a ranged tool.</summary>
    Other,
    Projectile,
    Hitscan,
    Thrown,
}

/// <summary>
/// Raised on an energy shield before it takes a hit or stamina, so other systems (traits, augments, weapon modes) can
/// change whether it stops it and what it costs.
/// </summary>
[ByRefEvent]
public record struct WGEnergyShieldBlockAttemptEvent(
    EntityUid Wearer,
    EntityUid? Origin,
    EntityUid? Tool,
    WGShieldHitKind Kind,
    bool Stamina,
    bool Blocked,
    float CostMultiplier = 1f);

/// <summary>
/// Sent to clients near a wearer when a hit meets the field, so the field ripples on the limb that took it.
/// <see cref="Through"/> marks a blow the field let through rather than stopped.
/// </summary>
[Serializable, NetSerializable]
public sealed class WGEnergyShieldHitEvent(NetEntity wearer, TargetBodyPart part, int limb, bool through)
    : EntityEventArgs
{
    public NetEntity Wearer = wearer;
    public TargetBodyPart Part = part;

    /// <summary>The part of a custom body the hit is on (its limb's <c>WGLimbComponent.Order</c>), or -1.</summary>
    public int Limb = limb;

    public bool Through = through;
}
