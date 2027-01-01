using Robust.Shared.GameStates;

namespace Content.Shared._WG.ScopeToggle;

/// <summary>Marks someone looking through a gun's scope.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(WGScopeToggleSystem))]
public sealed partial class WGScopedInComponent : Component
{
    [ViewVariables, AutoNetworkedField]
    public EntityUid? Gun;
}
