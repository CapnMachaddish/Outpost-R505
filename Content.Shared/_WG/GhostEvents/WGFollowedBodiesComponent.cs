using Robust.Shared.GameStates;

namespace Content.Shared._WG.GhostEvents;

/// <summary>
/// The bodies of the one target a follower is on that changed its body, the present one last. Any other follow empties it. It
/// tells the auto-observer on the ghost's client that the ghost was carried along, and not sent elsewhere by its player.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WGFollowedBodiesComponent : Component
{
    [AutoNetworkedField]
    public List<NetEntity> Bodies = new();

    public override bool SendOnlyToOwner => true;
}

/// <summary>Raised on a follower just before it is moved to the new body of what it follows.</summary>
[ByRefEvent]
public readonly record struct WGFollowCarryOverEvent(EntityUid OldBody, EntityUid NewBody);
