using Robust.Shared.GameStates;
using Robust.Shared.Network;

namespace Content.Shared._WG.RaceMoth;

/// <summary>
/// A lamp some player calls their own, for this round. It shines in the color they picked. A lamp's light isn't
/// networked, so each client colors its own copy from this.
/// </summary>
[RegisterComponent, UnsavedComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class WGOwnLampComponent : Component
{
    [ViewVariables, AutoNetworkedField]
    public Color Color = Color.White;

    /// <summary>The color it gets back when it is nobody's again. Each side keeps its own.</summary>
    [ViewVariables]
    public Color? Original;

    /// <summary>Server: whose it is.</summary>
    [ViewVariables]
    public NetUserId Keeper;

    /// <summary>Server: the name its keeper went by when they picked it.</summary>
    [ViewVariables]
    public string KeeperName = string.Empty;
}
