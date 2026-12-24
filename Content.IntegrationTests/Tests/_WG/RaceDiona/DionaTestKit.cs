using System.Numerics;
using Content.Server.Atmos.Components;
using Content.Server.Body.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.RaceDiona;

/// <summary>What the Diona tests share: a floor seven tiles square, and bodies that stay well on the airless map.</summary>
public static class DionaTestKit
{
    /// <summary>Lays a floor of one kind of tile.</summary>
    public static void LayFloor(IEntityManager entMan, ITileDefinitionManager tiles, Entity<MapGridComponent> grid, string tile)
    {
        var maps = entMan.System<SharedMapSystem>();
        var floor = new Tile(tiles[tile].TileId);
        for (var x = 0; x < 7; x++)
        {
            for (var y = 0; y < 7; y++)
            {
                maps.SetTile(grid, new Vector2i(x, y), floor);
            }
        }
    }

    /// <summary>The middle of a tile.</summary>
    public static EntityCoordinates At(EntityUid grid, int x, int y)
    {
        return new EntityCoordinates(grid, new Vector2(x + 0.5f, y + 0.5f));
    }

    /// <summary>Takes away what the airless map would hurt.</summary>
    public static void Protect(IEntityManager entMan, EntityUid body)
    {
        entMan.RemoveComponent<AtmosExposedComponent>(body);
        entMan.RemoveComponent<BarotraumaComponent>(body);
        entMan.RemoveComponent<RespiratorComponent>(body);
    }
}
