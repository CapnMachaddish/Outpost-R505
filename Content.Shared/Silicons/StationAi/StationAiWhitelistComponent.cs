using Robust.Shared.GameStates;

namespace Content.Shared.Silicons.StationAi;

/// <summary>
/// Indicates an entity that has <see cref="StationAiHeldComponent"/> can interact with this.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, Access(typeof(SharedStationAiSystem))]
public sealed partial class StationAiWhitelistComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool Enabled = true;

    // WOLFGATE(Cyborgs) START: a console that works on other ships or moves money
    /// <summary>Whether an AI's open window only keeps working while its cameras cover this machine.</summary>
    [DataField("wgNeedsCamera")]
    public bool WGNeedsCamera;
    // WOLFGATE END
}
