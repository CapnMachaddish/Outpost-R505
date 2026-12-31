using Content.Shared.Actions;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._WG.ScopeToggle;

/// <summary>A gun's scope switch, apart from the scope's own components because an optic replaces those on every gun refresh.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(WGScopeToggleSystem))]
public sealed partial class WGScopeToggleComponent : Component
{
    /// <summary>Whether wielding the gun moves the view.</summary>
    [ViewVariables, AutoNetworkedField]
    public bool On;

    [DataField]
    public EntProtoId Action = "WGActionToggleScope";

    [DataField, AutoNetworkedField]
    public EntityUid? ActionEntity;
}

/// <summary>Raised on a gun when its Toggle Scope button is pressed.</summary>
public sealed partial class WGToggleScopeActionEvent : InstantActionEvent;
