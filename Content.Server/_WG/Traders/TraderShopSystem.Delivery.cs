using System.Linq;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Robust.Shared.Prototypes;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.Server._WG.Traders;

/// <summary>Where a bought good that isn't a hand item is set down: on clear floor beside the buyer, never on the desk.</summary>
public sealed partial class TraderShopSystem
{
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;

    /// <summary>How many tiles from the buyer a bulky good may be set down.</summary>
    private const int DeliveryReach = 2;

    /// <summary>What a bulky good may not be set down on: walls, windows, tables, machines, people and other vehicles.</summary>
    private const CollisionGroup DeliveryBlockers = CollisionGroup.Opaque | CollisionGroup.Impassable
        | CollisionGroup.MidImpassable | CollisionGroup.HighImpassable | CollisionGroup.LowImpassable;

    /// <summary>Whether a good is too big for the desk: anything that isn't a hand item, such as a tug or a trolley.</summary>
    public bool IsBulky(string protoId)
    {
        return _proto.TryIndex<EntityPrototype>(protoId, out var proto)
               && !proto.TryGetComponent<ItemComponent>(out _, _componentFactory);
    }

    /// <summary>
    /// The nearest clear floor tile to the buyer on their side of the trader, within sight and not already
    /// <paramref name="taken"/>. False when the buyer isn't on a grid or there is none, and the good goes in a parcel.
    /// </summary>
    public bool TryFindFloorSpot(EntityUid trader, EntityUid customer, HashSet<Vector2i> taken, out EntityCoordinates spot)
    {
        spot = default;
        if (TerminatingOrDeleted(customer)
            || Transform(customer).GridUid is not { } grid
            || !TryComp<MapGridComponent>(grid, out var gridComp))
            return false;

        var origin = _map.TileIndicesFor(grid, gridComp, Transform(customer).Coordinates);
        var traderXform = Transform(trader);
        Vector2i? traderTile = traderXform.GridUid == grid
            ? _map.TileIndicesFor(grid, gridComp, traderXform.Coordinates)
            : null;
        var buyerReach = traderTile.HasValue ? DistanceSquared(origin, traderTile.Value) : 0;
        var from = _transform.GetMapCoordinates(customer);

        var candidates = new List<Vector2i>();
        for (var dx = -DeliveryReach; dx <= DeliveryReach; dx++)
        {
            for (var dy = -DeliveryReach; dy <= DeliveryReach; dy++)
            {
                if (dx != 0 || dy != 0)
                    candidates.Add(origin + new Vector2i(dx, dy));
            }
        }

        // Nearest the buyer first; of equals, the one furthest from the trader.
        foreach (var tile in candidates
                     .OrderBy(t => DistanceSquared(t, origin))
                     .ThenByDescending(t => traderTile.HasValue ? DistanceSquared(t, traderTile.Value) : 0))
        {
            // Not on the trader's side of the buyer: that is the desk and behind it.
            if (taken.Contains(tile) || traderTile.HasValue && DistanceSquared(tile, traderTile.Value) < buyerReach)
                continue;

            if (!_map.TryGetTileRef(grid, gridComp, tile, out var tileRef) || tileRef.Tile.IsEmpty || _turf.IsSpace(tileRef))
                continue;

            if (_turf.IsTileBlocked(grid, tile, DeliveryBlockers, gridComp))
                continue;

            var coords = _map.GridTileToLocal(grid, gridComp, tile);
            if (!_interaction.InRangeUnobstructed(from, _transform.ToMapCoordinates(coords), DeliveryReach + 1.5f))
                continue;

            taken.Add(tile);
            spot = coords;
            return true;
        }

        return false;
    }

    private static int DistanceSquared(Vector2i a, Vector2i b)
    {
        var dx = a.X - b.X;
        var dy = a.Y - b.Y;
        return dx * dx + dy * dy;
    }
}
