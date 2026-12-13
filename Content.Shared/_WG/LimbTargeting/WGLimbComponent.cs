using Robust.Shared.GameStates;

namespace Content.Shared._WG.LimbTargeting;

/// <summary>A limb of a body whose zones may hold several: its place among them and how easily it is hit.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGLimbComponent : Component
{
    /// <summary>Limbs of one zone are numbered in this order.</summary>
    [ViewVariables, AutoNetworkedField]
    public int Order;

    /// <summary>A hit on a zone lands on one of its limbs by this weight.</summary>
    [ViewVariables, AutoNetworkedField]
    public float Size = 1f;

    /// <summary>How large it is to aim at, to another of its kind.</summary>
    [ViewVariables, AutoNetworkedField]
    public float Aim = 1f;
}
