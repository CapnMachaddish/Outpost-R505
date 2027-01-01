namespace Content.Server._WG.Numob;

/// <summary>Lets a mob in melee wind up heavy attacks.</summary>
[RegisterComponent]
public sealed partial class MobHeavyAttackComponent : Component
{
    /// <summary>Chance to start a heavy attack each time the cooldown ends with the target in reach.</summary>
    [DataField]
    public float Chance = 0.3f;

    /// <summary>The chance used against a guarding target.</summary>
    [DataField]
    public float GuardChance = 0.7f;

    /// <summary>Wait between heavy attack rolls.</summary>
    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromSeconds(4);

    /// <summary>
    /// A target that looks at the mob must have this long before its weapon is ready, or no heavy starts.
    /// </summary>
    [DataField]
    public float SafeTime = 0.5f;

    /// <summary>Degrees in front of a target in which it counts as looking at the mob.</summary>
    [DataField]
    public float FrontArc = 120f;

    /// <summary>No heavy attack starts with another hostile the mob sees this close.</summary>
    [DataField]
    public float CrowdRange = 2f;

    /// <summary>The windup is dropped when it ends with the target this far past the swing's reach.</summary>
    [DataField]
    public float AbortMargin = 0.75f;

    /// <summary>How far into a windup a feint breaks it off, as a share of the windup.</summary>
    [DataField]
    public float FeintShare = 0.35f;

    /// <summary>Earliest time of the next heavy attack roll.</summary>
    [ViewVariables]
    public TimeSpan NextTry;

    /// <summary>Who the windup under way is aimed at.</summary>
    [ViewVariables]
    public EntityUid? Target;

    /// <summary>Who a heavy attack is wanted at as soon as the weapon is ready.</summary>
    [ViewVariables]
    public EntityUid? WantTarget;

    /// <summary>When the wanted heavy attack is given up.</summary>
    [ViewVariables]
    public TimeSpan WantUntil;

    /// <summary>When the windup under way is broken off as a feint. Zero when it is a real blow.</summary>
    [ViewVariables]
    public TimeSpan FeintAt;
}
