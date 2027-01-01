using Robust.Shared.GameStates;

namespace Content.Shared._WG.Augments;

/// <summary>
/// The keys of a body part's <c>OnAdd</c> once an autosurgeon or an extraction has changed it. <c>OnAdd</c> isn't
/// networked, so the client's surgery checks read the upgrades a part carries from here.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGPartUpgradeKeysComponent : Component
{
    [DataField, AutoNetworkedField]
    public HashSet<string> Keys = new();
}
