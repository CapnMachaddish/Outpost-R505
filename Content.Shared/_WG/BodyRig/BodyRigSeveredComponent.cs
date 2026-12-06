using Robust.Shared.GameStates;

namespace Content.Shared._WG.BodyRig;

/// <summary>A limb that came off a custom body, which shows the art it had there.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class BodyRigSeveredComponent : Component
{
    /// <summary>The body it came off.</summary>
    [ViewVariables, AutoNetworkedField]
    public string Hash = "";

    /// <summary>Which part of it the limb is.</summary>
    [ViewVariables, AutoNetworkedField]
    public int Part;

    /// <summary>That part and those on it that aren't limbs.</summary>
    [ViewVariables, AutoNetworkedField]
    public ulong Present;

    [ViewVariables, AutoNetworkedField]
    public Color Skin = Color.White;

    [ViewVariables, AutoNetworkedField]
    public Color Eyes = Color.White;
}
