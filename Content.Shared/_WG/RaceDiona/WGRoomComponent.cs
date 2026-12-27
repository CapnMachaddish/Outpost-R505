using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.RaceDiona;

/// <summary>A Diona whose vines are all over a room. What they touch is within reach of its hands.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, UnsavedComponent]
public sealed partial class WGRoomComponent : Component
{
    /// <summary>The ship or the ground the vines lie on, and the tiles they cover.</summary>
    [ViewVariables, AutoNetworkedField]
    public EntityUid Grid;

    [ViewVariables, AutoNetworkedField]
    public HashSet<Vector2i> Tiles = new();
}

/// <summary>Starts spreading, or pulls the vines back in.</summary>
public sealed partial class WGBecomeRoomActionEvent : InstantActionEvent;

/// <summary>Raised on a Diona that has pulled its vines back in.</summary>
[Serializable, NetSerializable]
public sealed partial class WGPullInVinesDoAfterEvent : SimpleDoAfterEvent;
