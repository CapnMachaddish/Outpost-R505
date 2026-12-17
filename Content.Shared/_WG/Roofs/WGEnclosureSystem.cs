using Content.Shared._CE.ZLevels.Core.EntitySystems;
using Content.Shared.Doors.Components;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;

namespace Content.Shared._WG.Roofs;

/// <summary>
/// Where a vessel or station is roofed: the floor of its enclosed rooms, worked out again whenever a tile changes or
/// something is anchored or unanchored on it, so building, deconstructing and breaches show at once.
/// </summary>
public sealed class WGEnclosureSystem : EntitySystem
{
    /// <summary>Collision layers that together make a structure full height, such as a diagonal wall.</summary>
    private const int FullHeight = (int) (CollisionGroup.HighImpassable | CollisionGroup.MidImpassable | CollisionGroup.LowImpassable);

    /// <summary>Per grid, whether each tile asked about holds a wall, window or door.</summary>
    private readonly Dictionary<EntityUid, Dictionary<Vector2i, bool>> _structures = new();

    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedRoofSystem _roof = default!;
    [Dependency] private CESharedZLevelsSystem _zLevels = default!;
    [Dependency] private ITileDefinitionManager _tileDefs = default!;

    private readonly Dictionary<EntityUid, HashSet<Vector2i>> _enclosed = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<GridRemovalEvent>(OnGridRemoved);
        SubscribeLocalEvent<TileChangedEvent>(OnTileChanged);
        SubscribeLocalEvent<AnchorStateChangedEvent>(OnAnchorChanged);
    }

    private void OnTileChanged(ref TileChangedEvent args)
    {
        _enclosed.Remove(args.Entity);
        foreach (var change in args.Changes)
        {
            ForgetStructure(args.Entity, change.GridIndices);
        }
    }

    private void OnAnchorChanged(ref AnchorStateChangedEvent args)
    {
        if (args.Transform.GridUid is not { } grid)
            return;
        _enclosed.Remove(grid);
        if (TryComp(grid, out MapGridComponent? gridComp))
            ForgetStructure(grid, _maps.LocalToTile(grid, gridComp, args.Transform.Coordinates));
    }

    private void OnGridRemoved(GridRemovalEvent args)
    {
        _enclosed.Remove(args.EntityUid);
        _structures.Remove(args.EntityUid);
    }

    /// <summary>The roofed tiles of a vessel or station grid, worked out afresh if it has changed since last asked.</summary>
    public HashSet<Vector2i> Enclosed(Entity<MapGridComponent> grid)
    {
        if (_enclosed.TryGetValue(grid, out var roofed))
            return roofed;

        roofed = new HashSet<Vector2i>();
        _enclosed[grid] = roofed;

        var floor = new HashSet<Vector2i>();
        var tiles = _maps.GetAllTilesEnumerator(grid, grid.Comp);
        while (tiles.MoveNext(out var tile))
            floor.Add(tile.Value.GridIndices);

        WGRoofTiles.Enclosed(floor,
            index => _maps.TryGetTileRef(grid, grid.Comp, index, out var tile)
                     && _tileDefs[tile.Tile.TypeId] is ContentTileDefinition { MapAtmosphere: true },
            index => IsStructure(grid, grid.Comp, index),
            roofed);
        return roofed;
    }

    /// <summary>Test the tile under a person or furnishing, including a buckled occupant.</summary>
    public bool Indoors(EntityUid uid)
    {
        var xform = Transform(uid);
        return xform.GridUid is { } grid && TryComp<MapGridComponent>(grid, out var map)
            && Indoors((grid, map), _maps.TileIndicesFor(grid, map, xform.Coordinates));
    }

    /// <summary>Planet buildings have roof bits. Ordinary ships and stations use the enclosed deck.</summary>
    public bool Indoors(Entity<MapGridComponent> grid, Vector2i tile)
    {
        if (HasComp<ImplicitRoofComponent>(grid))
            return Enclosed(grid).Contains(tile);

        return TryComp<RoofComponent>(grid, out var roof) && !Underground(grid)
            && _roof.IsRooved((grid, grid.Comp, roof), tile);
    }

    /// <summary>Ground overhead in a cavern is not a building ceiling.</summary>
    public bool Underground(EntityUid grid)
    {
        return HasComp<MapComponent>(grid) && _zLevels.TryMapUp(grid, out var above)
               && HasComp<MapGridComponent>(above.Owner);
    }

    /// <summary>
    /// A wall, window, door (open or shut) or other full-height structure anchored on the tile. Remembered until
    /// something is anchored or unanchored there or the tile changes.
    /// </summary>
    public bool IsStructure(EntityUid grid, MapGridComponent gridComp, Vector2i index)
    {
        if (!_structures.TryGetValue(grid, out var tiles))
            _structures[grid] = tiles = new Dictionary<Vector2i, bool>();
        if (tiles.TryGetValue(index, out var known))
            return known;

        var structure = false;
        var anchored = _maps.GetAnchoredEntitiesEnumerator(grid, gridComp, index);
        while (anchored.MoveNext(out var uid))
        {
            if (HasComp<DoorComponent>(uid) || TryComp(uid, out PhysicsComponent? body) && WallLike(body))
            {
                structure = true;
                break;
            }
        }
        tiles[index] = structure;
        return structure;
    }

    /// <summary>A hard body on the wall or window layer, or one that blocks at every height.</summary>
    private static bool WallLike(PhysicsComponent body)
    {
        var layer = body.CollisionLayer;
        return body.Hard && ((layer & (int) CollisionGroup.Impassable) != 0 || (layer & FullHeight) == FullHeight);
    }

    /// <summary>Forgets whether a tile holds a structure, so it's looked at again.</summary>
    private void ForgetStructure(EntityUid grid, Vector2i index)
    {
        if (_structures.TryGetValue(grid, out var tiles))
            tiles.Remove(index);
    }
}
