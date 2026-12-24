using Robust.Shared.GameStates;

namespace Content.Shared._WG.RaceOni.ShoulderLoad;

/// <summary>A crate on someone's shoulder.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGShoulderedComponent : Component
{
    /// <summary>Whose shoulder it is on.</summary>
    [DataField, AutoNetworkedField]
    public EntityUid Carrier;
}
