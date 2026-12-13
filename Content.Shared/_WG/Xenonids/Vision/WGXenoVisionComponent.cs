using Robust.Shared.GameStates;

namespace Content.Shared._WG.Xenonids.Vision;

/// <summary>
/// RMC's night vision overlay (its <c>NightVision.overlay</c>): while this entity's night vision is on, it sees
/// <see cref="RMCNightVisionVisibleComponent"/> entities and every mob through walls.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGXenoVisionComponent : Component
{
    /// <summary>Also shows non-xenos inside containers such as lockers.</summary>
    [DataField, AutoNetworkedField]
    public bool SeeThroughContainers;
}
