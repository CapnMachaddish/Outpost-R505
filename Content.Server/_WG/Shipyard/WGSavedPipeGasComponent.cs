using Content.Shared.Atmos;

namespace Content.Server._WG.Shipyard;

/// <summary>
/// The gas of a sold ship's pipe network, kept on one of its pipes: a network is rebuilt on load and starts empty.
/// </summary>
[RegisterComponent, Access(typeof(UsedShipReinitSystem))]
public sealed partial class WGSavedPipeGasComponent : Component
{
    /// <summary>The gas of each network, by the pipe's own node in it.</summary>
    [DataField]
    public Dictionary<string, GasMixture> Gas = new();

    /// <summary>Set on the loaded copy, so the ship being sold doesn't take its gas back first.</summary>
    [ViewVariables]
    public bool Loaded;
}
