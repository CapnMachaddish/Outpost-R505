using Robust.Shared.Prototypes;

namespace Content.Server._WG.Numob;

/// <summary>When a mob uses one of its own actions (<see cref="MobActionRule"/>).</summary>
public enum MobActionWhen : byte
{
    /// <summary>At the hostile it fights, while the hostile is within range.</summary>
    Hostile,

    /// <summary>On itself, while it is hurt past the rule's threshold in a fight.</summary>
    Hurt,
}

/// <summary>One of the mob's own player actions and when it uses it.</summary>
[DataDefinition]
public sealed partial class MobActionRule
{
    /// <summary>The action, by the prototype it was spawned from.</summary>
    [DataField(required: true)]
    public EntProtoId Action;

    [DataField]
    public MobActionWhen When = MobActionWhen.Hostile;

    /// <summary>How near the hostile has to be, in tiles.</summary>
    [DataField]
    public float MinRange;

    /// <summary>How far the hostile may be, in tiles.</summary>
    [DataField]
    public float MaxRange = 1.5f;

    /// <summary>Whether the mob has to see the hostile.</summary>
    [DataField]
    public bool Sight = true;

    /// <summary>For <see cref="MobActionWhen.Hurt"/>: how hurt the mob has to be, 0 to 1.</summary>
    [DataField]
    public float HurtAbove = 0.3f;

    /// <summary>A stance action, such as fortify: switched on while the rule holds and off once it doesn't.</summary>
    [DataField]
    public bool Toggle;

    /// <summary>A wait after each use on top of the action's own cooldown, so the mob also fights between uses.</summary>
    [DataField]
    public TimeSpan Gap = TimeSpan.FromSeconds(2);

    [ViewVariables]
    public TimeSpan Next;

    /// <summary>The action last found for the rule, checked again before each use.</summary>
    [ViewVariables]
    public EntityUid? Found;
}

/// <summary>
/// Uses the mob's own player actions, such as a caste's leap, spit or fortify, through the same server path a
/// player's action takes (<see cref="MobPlayerActionsSystem"/>). The rules are checked first to last, and the first
/// that fits fires.
/// </summary>
[RegisterComponent]
public sealed partial class MobPlayerActionsComponent : Component
{
    [DataField]
    public List<MobActionRule> Rules = new();

    /// <summary>How often the mob looks at its rules.</summary>
    [DataField]
    public TimeSpan CheckInterval = TimeSpan.FromSeconds(0.5);

    [ViewVariables]
    public TimeSpan NextCheck;
}
