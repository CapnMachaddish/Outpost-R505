using Content.Shared.Actions;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.Synthetics;

/// <summary>A surge pump's hold on its chassis: an action for a short burst of speed, paid for in charge and core heat.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class WGServoSurgeComponent : Component
{
    /// <summary>Speed during a burst, as a multiple of an ordinary body's. Other speed boosts don't add to it.</summary>
    [DataField, AutoNetworkedField]
    public float Speed = 1.5f;

    [DataField]
    public TimeSpan Duration = TimeSpan.FromSeconds(6);

    /// <summary>Share of a full power cell one burst drains.</summary>
    [DataField]
    public float ChargeShare = 0.1f;

    /// <summary>Overheating one burst puts in the torso. Overclocked servos add 4 every five seconds.</summary>
    [DataField]
    public float Heat = 10f;

    /// <summary>The action; its use delay is the cooldown.</summary>
    [DataField]
    public EntProtoId ActionId = "WGActionServoSurge";

    [ViewVariables]
    public EntityUid? Action;

    /// <summary>When the running burst ends; null between bursts.</summary>
    [DataField, AutoNetworkedField, AutoPausedField]
    public TimeSpan? EndsAt;
}

/// <summary>Raised on a body when it fires its surge pump.</summary>
public sealed partial class WGServoSurgeActionEvent : InstantActionEvent;
