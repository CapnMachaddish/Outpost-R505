namespace Content.Server._WG.Numob;

/// <summary>Lets a mob in melee answer what its target does: a heavy windup, an opening, a held guard.</summary>
[RegisterComponent]
public sealed partial class MobMeleeReactComponent : Component
{
    /// <summary>Seconds between looks at the target.</summary>
    [DataField]
    public float Interval = 0.05f;

    /// <summary>The mob only answers a target this close.</summary>
    [DataField]
    public float Range = 3.5f;

    /// <summary>Degrees in front of the mob in which it sees what its target does.</summary>
    [DataField]
    public float SeeArc = 180f;

    /// <summary>Shortest time into a heavy windup before the mob answers it.</summary>
    [DataField]
    public float ReactMin = 0.3f;

    /// <summary>Longest time into a heavy windup before the mob answers it.</summary>
    [DataField]
    public float ReactMax = 0.55f;

    /// <summary>Weight of raising guard against a heavy windup.</summary>
    [DataField]
    public float Guard = 1f;

    /// <summary>Weight of timing the guard to parry the blow.</summary>
    [DataField]
    public float Parry;

    /// <summary>Weight of stepping out of the blow's reach.</summary>
    [DataField]
    public float StepBack;

    /// <summary>Weight of dodging away from the blow.</summary>
    [DataField]
    public float Dodge;

    /// <summary>Weight of answering with a heavy attack of its own.</summary>
    [DataField]
    public float Clash;

    /// <summary>Seconds before the blow lands that a parry raises guard.</summary>
    [DataField]
    public float ParryLead = 0.15f;

    /// <summary>Seconds a guard or a step back lasts past the end of the windup.</summary>
    [DataField]
    public float Linger = 0.4f;

    /// <summary>How far past the target's reach the mob steps back.</summary>
    [DataField]
    public float StepMargin = 0.5f;

    /// <summary>Chance to answer an opening in the target with a heavy attack.</summary>
    [DataField]
    public float PunishChance = 0.5f;

    /// <summary>Seconds a target counts as open after its heavy attack ends.</summary>
    [DataField]
    public float PunishWindow = 0.8f;

    /// <summary>Chance that a heavy attack started on a guarding target is a feint.</summary>
    [DataField]
    public float FeintChance;

    /// <summary>Stamina damage at which the mob backs off to recover. Zero turns resting off.</summary>
    [DataField]
    public float RestAbove = 70f;

    /// <summary>Stamina damage at which a resting mob comes back in.</summary>
    [DataField]
    public float RestBelow = 40f;

    /// <summary>How far from its target a resting mob stays, as a share of the target's reach.</summary>
    [DataField]
    public float RestRange = 2f;

    [ViewVariables]
    public TimeSpan NextCheck;

    /// <summary>The start of the target's windup the mob has picked an answer for.</summary>
    [ViewVariables]
    public TimeSpan SeenWindup;

    /// <summary>The answer waiting for its moment.</summary>
    [ViewVariables]
    public MobMeleeAnswer Pending;

    /// <summary>When the waiting answer is made.</summary>
    [ViewVariables]
    public TimeSpan ActAt;

    /// <summary>The mob dodges at its next look, once it is moving away.</summary>
    [ViewVariables]
    public bool DodgeNext;

    /// <summary>Whether the target was winding up at the last look.</summary>
    [ViewVariables]
    public bool TargetWinding;

    /// <summary>The target counts as open until this time.</summary>
    [ViewVariables]
    public TimeSpan OpenUntil;

    /// <summary>Whether the target was open at the last look.</summary>
    [ViewVariables]
    public bool WasOpen;

    /// <summary>Whether the mob is backing off to recover.</summary>
    [ViewVariables]
    public bool Resting;

    /// <summary>
    /// Chance to go in with a heavy attack when the target starts to use an item on itself or someone, such as
    /// healing, within <see cref="Range"/>.
    /// </summary>
    [DataField]
    public float ItemPunishChance;

    /// <summary>Chance to answer a target that raises its guard with a heavy attack, which breaks a guard.</summary>
    [DataField]
    public float GuardBreakChance;

    /// <summary>Chance to start a heavy attack when the mob gets behind its target.</summary>
    [DataField]
    public float BackstabChance;

    /// <summary>Degrees in front of the target outside which the mob counts as behind it.</summary>
    [DataField]
    public float BehindArc = 200f;

    /// <summary>
    /// Whether a mob that can tell what its target holds still guards, parries, steps back and dodges against a
    /// target with no weapon.
    /// </summary>
    [DataField]
    public bool CautionUnarmed;

    /// <summary>Whether the target was using an item, guarding, or had its back to the mob at the last look.</summary>
    [ViewVariables]
    public bool WasBusy;

    [ViewVariables]
    public bool WasGuarding;

    [ViewVariables]
    public bool WasBehind;
}

/// <summary>What a mob does about a heavy attack wound up at it.</summary>
public enum MobMeleeAnswer : byte
{
    None,
    Guard,
    Parry,
    StepBack,
    Dodge,
    Clash,
}
