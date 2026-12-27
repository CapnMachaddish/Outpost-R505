using Content.Shared.Damage.Prototypes;
using Content.Shared.Item;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.MeleeCombat;

/// <summary>Every tunable number in melee combat, by name. Read through <see cref="WGMeleeStatEvent"/>.</summary>
public enum WGMeleeStat : byte
{
    /// <summary>Width of the guarded cone, in degrees.</summary>
    GuardArc,
    /// <summary>Stamina spent per point of damage a guard stops.</summary>
    GuardStaminaRatio,
    /// <summary>Stamina per second spent holding guard.</summary>
    GuardHoldDrain,
    /// <summary>Stamina raising guard costs, given back by a parry or a deflection.</summary>
    GuardRaiseCost,
    /// <summary>Movement multiplier while guarding.</summary>
    GuardSpeed,
    /// <summary>Seconds without spending stamina (no guard, swing, windup, dodge or feint) before a fighter catches its breath.</summary>
    BreathDelay,
    /// <summary>Stamina per second a fighter catching its breath recovers, on top of the usual recovery.</summary>
    BreathRegen,
    /// <summary>Guard cost multiplier for a body with no weapon.</summary>
    UnarmedGuardMultiplier,
    /// <summary>Exposure after a broken guard, in seconds.</summary>
    GuardBreakTime,
    /// <summary>Seconds after raising guard in which a blow is parried.</summary>
    ParryWindow,
    /// <summary>Seconds after raising guard before another raise opens a parry window.</summary>
    ParryCooldown,
    /// <summary>Seconds after a successful parry before another raise opens a parry window.</summary>
    ParryRecovery,
    /// <summary>Stamina a successful parry gives the defender back.</summary>
    ParryStaminaRefund,
    /// <summary>Stamina a fighter needs left for a raised guard to open a parry window.</summary>
    ParryMinStamina,
    /// <summary>Stamina a parried attacker loses.</summary>
    ParryAttackerStamina,
    /// <summary>Seconds a parried attacker can't attack.</summary>
    ParryAttackLock,
    /// <summary>Seconds an exposed body stays exposed.</summary>
    ExposedTime,
    /// <summary>Extra share of melee damage an exposed body takes.</summary>
    ExposedDamageBonus,
    /// <summary>Movement multiplier while exposed.</summary>
    ExposedSpeed,
    /// <summary>Seconds after a successful parry or deflection during which blows from other attackers are turned aside.</summary>
    ParryAutoDefendTime,
    /// <summary>Seconds a riposte stays ready after a parry or deflection.</summary>
    RiposteTime,
    /// <summary>Extra share of damage on a riposte.</summary>
    RiposteDamageBonus,
    /// <summary>Flat stamina per light swing.</summary>
    LightStaminaCost,
    /// <summary>Stamina per point of damage a light swing adds to its cost.</summary>
    LightDamageStamina,
    /// <summary>Share of a light blow's swing cost a held guard pays to stop it.</summary>
    LightGuardShare,
    /// <summary>Extra stamina per light swing already in the chain.</summary>
    LightChainCost,
    /// <summary>Seconds past its weapon's swing interval a light swing may wait and still extend the chain.</summary>
    LightChainGrace,
    /// <summary>Stamina per heavy windup.</summary>
    HeavyStaminaCost,
    /// <summary>Windup, in seconds, of a weapon swinging once a second; scales with the weapon's attack rate.</summary>
    WindupTime,
    /// <summary>Shortest windup, in seconds.</summary>
    WindupMin,
    /// <summary>Longest windup, in seconds.</summary>
    WindupMax,
    /// <summary>Movement multiplier while winding up.</summary>
    WindupSpeed,
    /// <summary>Damage multiplier of a finished heavy.</summary>
    HeavyDamageMultiplier,
    /// <summary>Armour penetration a finished heavy adds to its mode's.</summary>
    HeavyArmorPenetration,
    /// <summary>Stamina lost when a blow breaks a windup.</summary>
    InterruptStamina,
    /// <summary>
    /// Share of a windup past which it's committed: a blow that lands no longer breaks it, it can no longer be feinted
    /// or dodge-cancelled, and turning slows.
    /// </summary>
    WindupCommitShare,
    /// <summary>Degrees per second a body can turn while winding up, before the commit point.</summary>
    WindupTurnSpeed,
    /// <summary>Degrees per second a body can turn past the commit point.</summary>
    WindupCommitTurnSpeed,
    /// <summary>Tiles a released heavy steps forward along its facing when grounded.</summary>
    HeavyLungeDistance,
    /// <summary>Speed of the forward step on a released heavy.</summary>
    HeavyLungeSpeed,
    /// <summary>Guard cost multiplier for a heavy blow met by a held guard.</summary>
    HeavyGuardDrain,
    /// <summary>Guard cost multiplier for a heavy blow turned aside by a fresh guard.</summary>
    DeflectGuardCost,
    /// <summary>Stamina a deflected attacker loses.</summary>
    DeflectAttackerStamina,
    /// <summary>Seconds a deflected attacker can't attack.</summary>
    DeflectAttackLock,
    DodgeStaminaCost,
    /// <summary>Extra stamina per dodge already in the chain.</summary>
    DodgeChainCost,
    DodgeCooldown,
    /// <summary>Seconds without dodging before the chain resets.</summary>
    DodgeChainReset,
    /// <summary>Tiles a dodge covers.</summary>
    DodgeDistance,
    DodgeSpeed,
    /// <summary>Seconds of a dodge in which blows miss.</summary>
    DodgeEvadeTime,
    /// <summary>Stamina back when a dodge slips a blow, once per dodge.</summary>
    DodgeEvadeRefund,
    FeintStaminaCost,
    FeintCooldown,
    /// <summary>Seconds a feinted body stays vulnerable.</summary>
    FeintVulnerableTime,
    /// <summary>Seconds after a guard drops in which a feint still catches it.</summary>
    FeintGuardMemory,
    /// <summary>Stamina a feint gives back when it catches someone.</summary>
    FeintCatchRefund,
    /// <summary>Seconds a body caught by a feint can't attack.</summary>
    FeintCatchLock,
    /// <summary>Tiles past the weapon's reach that a feint still catches a guard.</summary>
    FeintReach,
    /// <summary>Clash power one side needs over the other, as a ratio, to disarm it.</summary>
    ClashMargin,
    /// <summary>Clash power multiplier for a wielded weapon.</summary>
    ClashWieldedBonus,
    /// <summary>Stamina each side loses in a drawn clash.</summary>
    ClashDrawStamina,
    /// <summary>Seconds into a windup from which a heavy blow on it clashes instead of breaking it.</summary>
    ClashReadyTime,
    /// <summary>Seconds each side can't attack after a clash.</summary>
    ClashAttackLock,
    /// <summary>Degrees a raised shield block adds to the guard cone; read with the shield as the weapon.</summary>
    ShieldGuardArc,
    /// <summary>Guard cost multiplier while a shield block is raised; read with the shield as the weapon.</summary>
    ShieldGuardCost,
    /// <summary>Fraction of the stamina bar spent before a fighter starts to slow.</summary>
    WindedFrom,
    /// <summary>Movement multiplier of a fighter on the edge of collapse; it eases in from <see cref="WindedFrom"/>.</summary>
    WindedSpeed,
    /// <summary>Seconds a light melee hit staggers a gunner's shooting (halved for one-handed sidearms).</summary>
    GunLightFlinchTime,
    /// <summary>Seconds a heavy melee hit staggers a gunner's shooting (halved for one-handed sidearms).</summary>
    GunHeavyFlinchTime,
    /// <summary>Damage a melee hit has to deal, after armour, to stagger a gunner's shooting.</summary>
    GunFlinchMinDamage,
    /// <summary>Tiles within which an active melee fighter crowds a two-handed long gun.</summary>
    GunCqcRange,
    /// <summary>Extra degrees of spread added to a crowded two-handed long gun per shot.</summary>
    GunCqcSpread,
    /// <summary>Fire-delay multiplier on a two-handed long gun while crowded in melee.</summary>
    GunCqcFireDelayMultiplier,
}

/// <summary>The base melee numbers a combatant starts from.</summary>
[Prototype("wgMeleeTuning")]
public sealed partial class WGMeleeTuningPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public Dictionary<WGMeleeStat, float> Stats = new();

    /// <summary>Modes a weapon offers by the damage type it deals most of.</summary>
    [DataField]
    public Dictionary<ProtoId<DamageTypePrototype>, List<ProtoId<WGMeleeModePrototype>>> AutoModes = new();

    /// <summary>Modes of a weapon none of <see cref="AutoModes"/> fits.</summary>
    [DataField]
    public List<ProtoId<WGMeleeModePrototype>> FallbackModes = new();
}

/// <summary>How a blow is thrown: what its damage turns into and what it does to guards, armour and wounds.</summary>
[Prototype("wgMeleeMode")]
public sealed partial class WGMeleeModePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    [DataField(required: true)]
    public LocId Description;

    /// <summary>Colour of the mode's name on the HUD.</summary>
    [DataField]
    public Color Color = Color.White;

    /// <summary>The pattern a windup in this mode shows, so it reads by shape as well as colour.</summary>
    [DataField]
    public WGMeleeModeMark Mark = WGMeleeModeMark.None;

    /// <summary>Damage moved from one type to another before the blow lands.</summary>
    [DataField]
    public List<WGDamageConversion> Convert = new();

    [DataField]
    public float DamageMultiplier = 1f;

    /// <summary>Armour penetration added to the weapon's own.</summary>
    [DataField]
    public float ArmorPenetration;

    [DataField]
    public float WindupMultiplier = 1f;

    /// <summary>Multiplies the swing's stamina cost.</summary>
    [DataField]
    public float StaminaMultiplier = 1f;

    /// <summary>Multiplies what guarding against this blow costs.</summary>
    [DataField]
    public float GuardDrainMultiplier = 1f;

    /// <summary>Multiplies the weapon's reach in this mode.</summary>
    [DataField]
    public float RangeMultiplier = 1f;

    /// <summary>Multiplies the weapon's heavy arc angle in this mode.</summary>
    [DataField]
    public float AngleMultiplier = 1f;

    /// <summary>
    /// When true, this mode's damage and stamina multipliers apply only to heavy blows, so toggling it doesn't penalize
    /// light attacks.
    /// </summary>
    [DataField]
    public bool HeavyOnly;

    /// <summary>Whether a fresh guard can deflect this mode's heavy blow; if not, it pays as a held guard would.</summary>
    [DataField]
    public bool Deflectable = true;

    /// <summary>Stamina the target loses per point of damage that lands.</summary>
    [DataField]
    public float StaggerStamina;

    /// <summary>
    /// Tiles a heavy blow in this mode throws whoever the attacker holds, or 0 for none. It does nothing to anyone else.
    /// </summary>
    [DataField]
    public float ThrowDistance;

    /// <summary>Tiles a heavy blow in this mode walks its target back, guard or no guard, or 0 for none.</summary>
    [DataField]
    public float PushDistance;

    /// <summary>The body can't be shoved off its feet in this mode, and can't dodge.</summary>
    [DataField]
    public bool Rooted;

    /// <summary>Parrying a light blow in this mode catches the arm that threw it.</summary>
    [DataField]
    public bool Catches;

    /// <summary>A heavy blow in this mode shows two wedges and lands in one, dodges drift, and one standing still is a fall.</summary>
    [DataField]
    public bool Sways;

    /// <summary>The shape of the ring on the floor around a body that fights in this mode with empty hands.</summary>
    [DataField]
    public WGStanceRing Ring = WGStanceRing.None;

    /// <summary>
    /// Whether the heavy attack key winds this blow up with bare hands. Without it that key shoves, and the mode's heavy
    /// blow is out of a player's reach. It takes two empty hands. Otherwise the first mode without it is used.
    /// </summary>
    [DataField]
    public bool BareHanded;

    [DataField]
    public float ClashMultiplier = 1f;

    /// <summary>Picked by a weapon's damage only for items this size or larger, or wieldable ones.</summary>
    [DataField]
    public ProtoId<ItemSizePrototype>? MinItemSize;

    /// <summary>Wolfmed wound rules this blow opens more easily: rule id to a multiplier on its damage threshold.</summary>
    [DataField]
    public Dictionary<string, float> WoundRules = new();
}

/// <summary>The pattern on a heavy blow's telegraph. The numbers are the telegraph shader's.</summary>
public enum WGMeleeModeMark : sbyte
{
    None = -1,
    Slash = 0,
    Stab = 1,
    Strike = 2,
    Sunder = 3,
}

/// <summary>The ring a fighting school draws on the floor.</summary>
public enum WGStanceRing : byte
{
    None,
    Triangle,
    Wave,
    Bell,
    Broken,
}

[DataDefinition]
public sealed partial class WGDamageConversion
{
    [DataField(required: true)]
    public ProtoId<DamageTypePrototype> From;

    [DataField(required: true)]
    public ProtoId<DamageTypePrototype> To;

    /// <summary>Share of <see cref="From"/> moved.</summary>
    [DataField(required: true)]
    public float Share;
}
