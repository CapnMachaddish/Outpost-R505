using Robust.Shared.Input;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.MeleeCombat;

/// <summary>
/// Raised on the weapon, then on the user, whenever a melee number is read. Traits, augments, gear and skills change
/// <see cref="Value"/> here; nothing in combat reads a number another way.
/// </summary>
[ByRefEvent]
public record struct WGMeleeStatEvent(WGMeleeStat Stat, EntityUid User, EntityUid? Weapon, float Value);

/// <summary>
/// Raised on an NPC before it raises a reflex guard against <see cref="Attacker"/>. Cancel it to let another system
/// answer the blow.
/// </summary>
[ByRefEvent]
public record struct WGNpcGuardAttemptEvent(EntityUid Attacker, bool Heavy, bool Cancelled = false);

/// <summary>Raised on a body as a blow gets past every defence, before its damage.</summary>
[ByRefEvent]
public readonly record struct WGMeleeLandedEvent(EntityUid Attacker, EntityUid Weapon, bool Heavy, WGMeleeModePrototype Mode);

/// <summary>Raised on a body whose own held guard stopped a blow and paid for it.</summary>
[ByRefEvent]
public readonly record struct WGMeleeGuardedEvent(EntityUid Attacker, EntityUid Weapon, bool Heavy, WGMeleeModePrototype Mode);

/// <summary>Raised on a body that parried a light blow.</summary>
[ByRefEvent]
public readonly record struct WGMeleeParriedEvent(EntityUid Attacker, EntityUid Weapon);

/// <summary>Raised on a body as its finished heavy blow swings, whatever it goes on to hit.</summary>
[ByRefEvent]
public readonly record struct WGMeleeHeavyReleasedEvent(EntityUid Weapon, WGMeleeModePrototype Mode);

/// <summary>Sent by a client to start winding up a heavy blow with a weapon.</summary>
[Serializable, NetSerializable]
public sealed class WGHeavyWindupStartEvent(NetEntity weapon) : EntityEventArgs
{
    public NetEntity Weapon = weapon;
}

/// <summary>Sent by a client to cycle the held weapon's attack mode, from the HUD.</summary>
[Serializable, NetSerializable]
public sealed class WGCycleMeleeModeEvent : EntityEventArgs;

/// <summary>A moment of a fight the client draws an effect for.</summary>
public enum WGMeleeEffect : byte
{
    Guarded,
    Parried,
    Deflected,
    Clashed,
    GuardBroken,
    Dodged,
    HeavyReleased,
    LightStrike,
    RiposteStrike,
    Feinted,
    FeintCaught,
}

/// <summary>
/// Tells nearby clients to draw a melee effect. <see cref="Subject"/> is the defender, the dodger or the swinger;
/// <see cref="Other"/> the body on the other side of the blow; <see cref="Direction"/> the dodge's or swing's heading.
/// </summary>
[Serializable, NetSerializable]
public sealed class WGMeleeEffectEvent(WGMeleeEffect effect, NetEntity subject, NetEntity? other, NetEntity? weapon,
    System.Numerics.Vector2 direction) : EntityEventArgs
{
    public WGMeleeEffect Effect = effect;
    public NetEntity Subject = subject;
    public NetEntity? Other = other;
    public NetEntity? Weapon = weapon;
    public System.Numerics.Vector2 Direction = direction;
}

/// <summary>Melee keys, bound in the human input context.</summary>
[KeyFunctions]
public static class WGMeleeKeys
{
    /// <summary>Held to guard; tapped in time to parry; pressed during a windup to feint.</summary>
    public static readonly BoundKeyFunction WGMeleeGuard = "WGMeleeGuard";

    /// <summary>Dashes the way the body is moving.</summary>
    public static readonly BoundKeyFunction WGMeleeDodge = "WGMeleeDodge";

    /// <summary>Cycles the held weapon's attack mode.</summary>
    public static readonly BoundKeyFunction WGMeleeCycleMode = "WGMeleeCycleMode";
}
