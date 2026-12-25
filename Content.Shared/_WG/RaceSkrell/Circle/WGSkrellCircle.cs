using Content.Shared.Actions;
using Content.Shared.Alert;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._WG.RaceSkrell.Circle;

/// <summary>Asks someone into the circle, lets a member go, or on oneself ends it.</summary>
public sealed partial class WGSkrellCircleActionEvent : EntityTargetActionEvent;

/// <summary>Leaves the circle from the alert that shows it. For the Skrell it ends.</summary>
public sealed partial class WGLeaveCircleAlertEvent : BaseAlertEvent;

/// <summary>Someone in a circle whose friend was knocked out: they are slow for a moment.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class WGSkrellStaggerComponent : Component
{
    [DataField, AutoNetworkedField]
    public float Speed = 1f;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan Until;
}
