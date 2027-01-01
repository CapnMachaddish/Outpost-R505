using Content.Server.Cargo.Components;
using Content.Shared.Cargo;
using Content.Shared.Item;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server.Cargo.Systems;

/// <summary>Telepads send an order's hand-carried goods together, crated when the order is large enough.</summary>
public sealed partial class CargoSystem
{
    [Dependency] private SharedEntityStorageSystem _wgOrderCrates = default!;

    /// <summary>What a large order comes packed in. It sells for nothing, so an order never brings a crate's price with it.</summary>
    public static readonly EntProtoId WgOrderCrate = "WGCrateCargoOrder";

    /// <summary>The order size from which goods come crated.</summary>
    public const int WgCrateFrom = 5;

    /// <summary>The most goods one beam brings.</summary>
    public const int WgBatchMax = 30;

    /// <summary>
    /// Adds what fits in the same beam to an order that has just had one unit dispatched, and closes the order if that
    /// was the last of it. Returns how many units to send: always 1 for crates, tanks and other goods too big to carry.
    /// </summary>
    private int WgTakeBatch(StationCargoOrderDatabaseComponent database, CargoOrderData order)
    {
        if (!_protoMan.TryIndex<EntityPrototype>(order.ProductId, out var product) || !product.HasComp<ItemComponent>(Factory))
            return 1;

        var extra = Math.Clamp(order.OrderQuantity - order.NumDispatched, 0, WgBatchMax - 1);
        order.NumDispatched += extra;
        if (order.NumDispatched >= order.OrderQuantity)
            database.Orders.Remove(order);

        return extra + 1;
    }

    /// <summary>Spawns a beam's goods and returns what the invoice goes on: the crate if they are packed, else the first of them.</summary>
    private EntityUid WgSpawnBatch(CargoOrderData order, int count, EntityCoordinates spawn, out string name)
    {
        var first = SpawnAtPosition(order.ProductId, spawn);
        name = MetaData(first).EntityName;
        if (!HasComp<ItemComponent>(first))
            return first;

        EntityUid? crate = order.OrderQuantity >= WgCrateFrom ? SpawnAtPosition(WgOrderCrate, spawn) : null;
        for (var i = 0; i < count; i++)
        {
            var item = i == 0 ? first : SpawnAtPosition(order.ProductId, spawn);
            // Whatever the crate won't take stays beside it on the pad.
            if (crate is { } packed)
                _wgOrderCrates.Insert(item, packed);
        }

        return crate ?? first;
    }
}
