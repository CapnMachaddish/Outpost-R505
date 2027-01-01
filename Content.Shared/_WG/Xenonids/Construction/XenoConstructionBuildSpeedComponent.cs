using Robust.Shared.GameStates;

namespace Content.Shared._WG.Xenonids.Construction;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]

public sealed partial class XenoConstructionBuildSpeedComponent : Component
{
    [DataField, AutoNetworkedField]
    public float BuildTimeMult = 1;

    /// <summary>Overrides the caste's base delay before construction bonuses apply.</summary>
    [DataField, AutoNetworkedField]
    public TimeSpan? BaseTime;
}
