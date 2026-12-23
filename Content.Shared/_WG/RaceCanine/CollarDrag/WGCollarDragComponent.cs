using Robust.Shared.GameStates;

namespace Content.Shared._WG.RaceCanine.CollarDrag;

/// <summary>A body dragging a downed packmate by the collar: hands free, full speed, and no use for anything but doors.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGCollarDragComponent : Component
{
    [AutoNetworkedField]
    public EntityUid Friend;

    /// <summary>Whether pulling took a hand before.</summary>
    [ViewVariables]
    public bool NeededHands = true;
}
