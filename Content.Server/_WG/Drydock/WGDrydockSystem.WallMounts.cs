using Content.Server.Storage.Components;
using Content.Shared._WG.Drydock;
using Content.Shared.Storage;
using Content.Shared.Wall;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.Drydock;

/// <summary>
/// Signs, wall lockers, buttons and their frames hang on a wall without being anchored to its tile, so a break has to
/// look for them apart from the rest.
/// </summary>
public sealed partial class WGDrydockSystem
{
    private readonly HashSet<Entity<WallMountComponent>> _wallMounts = new();

    /// <summary>Adds the unanchored wall mounts hung on one tile of a hull.</summary>
    private void AddLooseWallMounts(EntityUid ship, MapGridComponent grid, Vector2i index, List<EntityUid> found)
    {
        _wallMounts.Clear();
        _lookup.GetLocalEntitiesIntersecting(ship, index, _wallMounts, gridComp: grid);
        foreach (var mount in _wallMounts)
        {
            // A mount off the middle of its tile also touches the next one.
            if (IsLooseWallMount(mount, ship) && _map.TileIndicesFor(ship, grid, Transform(mount).Coordinates) == index)
                found.Add(mount);
        }
    }

    /// <summary>Adds what breaking every unanchored wall mount on a hull recovers.</summary>
    private void AddLooseWallMountYield(EntityUid ship, MapGridComponent grid, WGDrydockMaterialPaymentComponent pay,
        Dictionary<string, int> yield)
    {
        _wallMounts.Clear();
        _lookup.GetLocalEntitiesIntersecting(ship, grid.LocalAABB, _wallMounts);
        foreach (var mount in _wallMounts)
        {
            if (IsLooseWallMount(mount, ship) && MetaData(mount).EntityPrototype is { } proto
                && !_map.GetTileRef(ship, grid, Transform(mount).Coordinates).Tile.IsEmpty)
                AddBreakYield(pay, proto, yield);
        }
    }

    private bool IsLooseWallMount(EntityUid uid, EntityUid ship)
    {
        var xform = Transform(uid);
        return !xform.Anchored && xform.ParentUid == ship;
    }

    /// <summary>Takes everything out of a wall locker or shelf, so its contents drift off instead of going with it.</summary>
    private void SpillStorage(EntityUid uid)
    {
        if (TryComp<EntityStorageComponent>(uid, out var locker))
            _container.EmptyContainer(locker.Contents);

        if (TryComp<StorageComponent>(uid, out var shelf))
            _container.EmptyContainer(shelf.Container);
    }
}
