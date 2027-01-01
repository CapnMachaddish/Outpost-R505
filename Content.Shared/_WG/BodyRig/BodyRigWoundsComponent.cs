using Robust.Shared.GameStates;

namespace Content.Shared._WG.BodyRig;

/// <summary>How hurt each part of a humanoid's custom body looks, which the client draws over the part.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class BodyRigWoundsComponent : Component
{
    /// <summary>For each body part, two tiers from 0 to 3: brute, then burn.</summary>
    [DataField, AutoNetworkedField]
    public List<byte> Tiers = new();

    /// <summary>The wearer's blood colour, which brute wounds are drawn in.</summary>
    [DataField, AutoNetworkedField]
    public Color Blood = Color.White;
}
