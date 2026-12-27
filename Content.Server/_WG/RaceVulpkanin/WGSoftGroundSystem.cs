using Content.Server._WG.Caverns;
using Content.Server._WG.Foraging;
using Content.Server.Parallax;
using Content.Shared._WG.Planets;
using Content.Shared.Maps;
using Content.Shared.Parallax.Biomes;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;

namespace Content.Server._WG.RaceVulpkanin;

/// <summary>Tells planet ground that paws can dig from rock, water, floors and hulls.</summary>
public sealed partial class WGSoftGroundSystem : EntitySystem
{
    [Dependency] private BiomeSystem _biome = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private WGCavernDigSystem _caverns = default!;
    [Dependency] private WGForagingSystem _foraging = default!;

    /// <summary>Plain earth. No tool digs it or the grass and mud that lie on it, but paws can.</summary>
    private const string Earth = "FloorPlanetDirt";

    private static readonly Entity<MapGridComponent>? NoGrid = null;

    /// <summary>The planet ground a body stands on itself, not on a hull or a seat, and its tile.</summary>
    public bool TryGetGround(EntityUid uid, out Entity<BiomeComponent, MapGridComponent> ground, out Vector2i tile)
    {
        ground = default;
        tile = default;
        var xform = Transform(uid);
        if (xform.MapUid is not { } map || xform.GridUid != map || xform.ParentUid != map
            || !TryComp<BiomeComponent>(map, out var biome) || !TryComp<MapGridComponent>(map, out var grid))
            return false;

        ground = (map, biome, grid);
        tile = _map.TileIndicesFor(map, grid, xform.Coordinates);
        return true;
    }

    /// <summary>Whether the ground is there until the end of the round: a world of the sector, not an expedition's.</summary>
    public bool Lasts(EntityUid ground)
    {
        return HasComp<WGPlanetLayerComponent>(ground);
    }

    /// <summary>Whether a tile is dry, soft, natural ground with nothing solid standing on it.</summary>
    public bool CanDig(Entity<BiomeComponent, MapGridComponent> ground, Vector2i tile)
    {
        if (!_foraging.IsDryGround(ground, tile)
            || !_map.TryGetTileRef(ground.Owner, ground.Comp2, tile, out var tileRef)
            || !_biome.TryGetTile(tile, ground.Comp1.Layers, ground.Comp1.Seed, NoGrid, out var natural))
            return false;

        var here = (ContentTileDefinition) _tiles[tileRef.Tile.TypeId];
        if (!IsSoft(here) || !_caverns.DugFrom((ContentTileDefinition) _tiles[natural.Value.TypeId], here))
            return false;

        var anchored = _map.GetAnchoredEntities(ground.Owner, ground.Comp2, tile);
        while (anchored.MoveNext(out var uid))
        {
            if (TryComp<PhysicsComponent>(uid, out var body) && body.CanCollide && body.Hard && body.BodyType == BodyType.Static)
                return false;
        }

        return true;
    }

    private static bool IsSoft(ContentTileDefinition tile)
    {
        return tile.ID == Earth || tile.BaseTurf == Earth || tile.DeconstructTools.Contains(WGCavernDigSystem.DiggingQuality);
    }
}
