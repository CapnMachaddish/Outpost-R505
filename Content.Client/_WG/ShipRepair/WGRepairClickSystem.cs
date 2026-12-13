using Content.Shared._Mono.ShipRepair.Components;
using Content.Shared.Hands.EntitySystems;
using Robust.Client.Player;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Client._WG.ShipRepair;

/// <summary>
/// Keeps a ship repair tool's clicks on a moving ship. A click into a hole in the deck is sent as a spot on the map,
/// which the ship has left by the time the server handles it, so it is sent as a spot on the ship instead.
/// </summary>
public sealed partial class WGRepairClickSystem : EntitySystem
{
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>The click relative to the grid the player stands on, if it hit only the map and they hold a repair tool; else the click as it was.</summary>
    public EntityCoordinates HoldToShip(EntityCoordinates click)
    {
        if (_player.LocalEntity is not { } user
            || !HasComp<MapComponent>(click.EntityId)
            || Transform(user).GridUid is not { } ship
            || ship == click.EntityId
            || !_hands.TryGetActiveItem(user, out var held)
            || !HasComp<ShipRepairToolComponent>(held))
            return click;

        return _transform.WithEntityId(click, ship);
    }
}
