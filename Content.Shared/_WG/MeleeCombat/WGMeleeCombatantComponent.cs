using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.MeleeCombat;

/// <summary>
/// A body that fights in melee with guard, parry, dodge, windups and feints. Holds its defensive state, which
/// attackers' clients read to predict how a blow lands.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class WGMeleeCombatantComponent : Component
{
    /// <summary>Base numbers every stat query starts from.</summary>
    [DataField]
    public ProtoId<WGMeleeTuningPrototype> Tuning = "WGMeleeDefault";

    /// <summary>Guard is raised and the body faces its blows.</summary>
    [DataField, AutoNetworkedField]
    public bool Guarding;

    /// <summary>When the guard went up, for feints read against windups.</summary>
    [DataField, AutoNetworkedField, AutoPausedField]
    public TimeSpan GuardRaisedAt;

    /// <summary>When the guard last came down, so a feint still catches a parry tap.</summary>
    [DataField, AutoNetworkedField, AutoPausedField]
    public TimeSpan GuardLoweredAt;

    /// <summary>A blow that lands before this is parried.</summary>
    [DataField, AutoNetworkedField, AutoPausedField]
    public TimeSpan ParryWindowEnd;

    /// <summary>Raising guard before this opens no parry window.</summary>
    [DataField, AutoNetworkedField, AutoPausedField]
    public TimeSpan ParryReadyAt;

    /// <summary>Until then the next blow this body lands is a riposte.</summary>
    [DataField, AutoNetworkedField, AutoPausedField]
    public TimeSpan RiposteUntil;

    /// <summary>Until then blows from attackers other than <see cref="AutoDefendSource"/> are turned aside automatically.</summary>
    [DataField, AutoNetworkedField, AutoPausedField]
    public TimeSpan AutoDefendUntil;

    /// <summary>The attacker whose parry or deflection opened <see cref="AutoDefendUntil"/>.</summary>
    [DataField, AutoNetworkedField]
    public EntityUid? AutoDefendSource;

    /// <summary>The weapon being wound up for a heavy blow, if any.</summary>
    [DataField, AutoNetworkedField]
    public EntityUid? WindupWeapon;

    [DataField, AutoNetworkedField, AutoPausedField]
    public TimeSpan WindupStart;

    [DataField, AutoNetworkedField, AutoPausedField]
    public TimeSpan WindupEnd;

    /// <summary>Set while a finished windup's swing resolves, so its damage takes the heavy bonus.</summary>
    [ViewVariables]
    public bool Releasing;

    /// <summary>When the last finished windup released, so a second blade's multihit follow-up lands as a heavy too.</summary>
    [ViewVariables]
    public TimeSpan? ReleasedAt;

    [DataField, AutoNetworkedField, AutoPausedField]
    public TimeSpan NextDodge;

    /// <summary>Dodges since the chain last reset; each one costs more.</summary>
    [DataField, AutoNetworkedField]
    public int DodgeChain;

    [DataField, AutoNetworkedField, AutoPausedField]
    public TimeSpan DodgeChainResetAt;

    /// <summary>Light swings made back to back since the chain last reset; each one costs more.</summary>
    [DataField, AutoNetworkedField]
    public int LightChain;

    /// <summary>When the light chain resets if no light swing comes first.</summary>
    [DataField, AutoNetworkedField, AutoPausedField]
    public TimeSpan LightChainResetAt;

    /// <summary>When the last dodge began, so a feint can catch a dodge spent against a windup.</summary>
    [DataField, AutoNetworkedField, AutoPausedField]
    public TimeSpan DodgeStartedAt;

    /// <summary>Blows miss this body until then.</summary>
    [DataField, AutoNetworkedField, AutoPausedField]
    public TimeSpan EvadeUntil;

    /// <summary>The current dodge hasn't yet paid back stamina for a slipped blow.</summary>
    [DataField, AutoNetworkedField]
    public bool EvadeRefund;

    [DataField, AutoNetworkedField, AutoPausedField]
    public TimeSpan NextFeint;

    /// <summary>How spent the fighter's stamina was at the last speed refresh, in <see cref="WGMeleeCombatSystem.WindedSteps"/> steps of the bar.</summary>
    [ViewVariables]
    public int WindedStep;

    /// <summary>Server-side: the stamina changed since the tired speed was last looked at, whatever changed it.</summary>
    [ViewVariables]
    public bool StaminaChanged;

    /// <summary>When the fighter last spent stamina on a move; it catches its breath a while after.</summary>
    [DataField, AutoPausedField]
    public TimeSpan LastExertion;

    /// <summary>Set when a clash stops this fighter's swing, so a heavy blow cleaves no one else.</summary>
    [ViewVariables]
    public bool SwingStopped;

    /// <summary>Set when the current light swing lands, so it goes unpaid.</summary>
    [ViewVariables]
    public bool LightLanded;

    /// <summary>Server-side: whether this windup has already played its commit sound.</summary>
    [ViewVariables]
    public bool CommitCued;

    /// <summary>The attack mode of the blow being taken this tick, for Wolfmed's wound rules.</summary>
    [ViewVariables]
    public WGMeleeModePrototype? IncomingMode;

    [ViewVariables]
    public EntityUid? IncomingTool;

    [ViewVariables]
    public Robust.Shared.Timing.GameTick IncomingTick;

    /// <summary>Server-side: an NPC holds guard until then.</summary>
    [ViewVariables]
    public TimeSpan NpcGuardUntil;

    /// <summary>Server-side: light blows an NPC has taken in a row; enough of them and it guards.</summary>
    [ViewVariables]
    public int NpcLightHits;

    [ViewVariables]
    public TimeSpan NpcLightHitsUntil;
}

/// <summary>
/// Timed melee states on any mob, fighter or beast: exposed after a parry, locked out of attacking, slowed, vulnerable
/// to feints.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class WGMeleeStatusComponent : Component
{
    /// <summary>Blows on this body hit harder until then, and it can't guard.</summary>
    [DataField, AutoNetworkedField, AutoPausedField]
    public TimeSpan ExposedUntil;

    [DataField, AutoNetworkedField]
    public float ExposedBonus;

    /// <summary>This body can't attack until then.</summary>
    [DataField, AutoNetworkedField, AutoPausedField]
    public TimeSpan AttackLockUntil;

    /// <summary>This body's shooting is staggered by a melee blow until then.</summary>
    [DataField, AutoNetworkedField, AutoPausedField]
    public TimeSpan ShootStaggerUntil;

    /// <summary>Tick when <see cref="AttackLockUntil"/> was set, so an in-flight cleave can finish hitting its remaining targets.</summary>
    [ViewVariables]
    public Robust.Shared.Timing.GameTick AttackLockedTick;

    [DataField, AutoNetworkedField, AutoPausedField]
    public TimeSpan SlowUntil;

    [DataField, AutoNetworkedField]
    public float SlowFactor = 1f;

    /// <summary>Fell for a feint: no parry, and guarding costs double, until then.</summary>
    [DataField, AutoNetworkedField, AutoPausedField]
    public TimeSpan VulnerableUntil;

    /// <summary>Last speed state applied, so the movement refresh runs only on a change.</summary>
    [ViewVariables]
    public bool WasSlowed;
}

/// <summary>A weapon's attack modes, overriding the ones its damage types give it, and the one in use.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGMeleeModesComponent : Component
{
    /// <summary>Modes this weapon offers; empty means read them off its damage.</summary>
    [DataField]
    public List<ProtoId<WGMeleeModePrototype>> Modes = new();

    [DataField, AutoNetworkedField]
    public int Index;
}
