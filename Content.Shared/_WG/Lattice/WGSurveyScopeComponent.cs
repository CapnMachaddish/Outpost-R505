using Robust.Shared.GameStates;

namespace Content.Shared._WG.Lattice;

/// <summary>On a ship: a working survey array reads through the Coda's static on its scopes, out to a range.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGSurveyScopeComponent : Component
{
    /// <summary>How far from the ship its scopes read clear, in metres.</summary>
    [DataField, AutoNetworkedField]
    public float Range = 1500f;
}
