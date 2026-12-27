using Robust.Shared.GameStates;

namespace Content.Shared._WG.Xenonids.Falls;

/// <summary>A xenonid knocked down by a fall between levels: it crawls until it is back on its feet.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(WGXenoFallSystem))]
public sealed partial class WGXenoFallSlowComponent : Component
{
    /// <summary>Speed while lying down, the share of its own that <c>LayingDownComponent</c> leaves other species.</summary>
    [DataField, AutoNetworkedField]
    public float SpeedModifier = 0.3f;
}
