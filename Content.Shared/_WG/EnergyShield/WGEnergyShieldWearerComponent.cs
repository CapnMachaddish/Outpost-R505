using Robust.Shared.GameStates;
using Robust.Shared.Timing;

namespace Content.Shared._WG.EnergyShield;

/// <summary>On a body while one of its energy shields is switched on; a body runs one at a time.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGEnergyShieldWearerComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid Shield;

    /// <summary>The last hit the field took, so Wolfmed's routed pass of the same hit is not charged twice.</summary>
    [ViewVariables]
    public EntityUid? LastTool;

    [ViewVariables]
    public GameTick LastTick;
}
