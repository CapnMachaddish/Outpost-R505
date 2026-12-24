using Content.Server.Atmos.Components;
using Content.Server.Body.Components;
using Content.Shared.Damage.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.RaceFelinid;

/// <summary>What the Felinid tests share: a floor five tiles square, and bodies that stay awake on the airless map.</summary>
public static class FelinidTestKit
{
    /// <summary>Lays the floor, with its first tile where the test map's grid has its own.</summary>
    public static void LayFloor(IEntityManager entMan, ITileDefinitionManager tiles, Entity<MapGridComponent> grid)
    {
        var maps = entMan.System<SharedMapSystem>();
        var floor = new Tile(tiles["Plating"].TileId);
        for (var x = 0; x < 5; x++)
        {
            for (var y = 0; y < 5; y++)
            {
                maps.SetTile(grid, new Vector2i(x, y), floor);
            }
        }
    }

    /// <summary>Spawns something at the middle of a tile.</summary>
    public static EntityUid Place(IEntityManager entMan, EntityUid grid, string prototype, int x, int y)
    {
        return entMan.SpawnAttachedTo(prototype, new EntityCoordinates(grid, x + 0.5f, y + 0.5f));
    }

    /// <summary>Spawns a body that doesn't run out of air. Godmode alone doesn't stop that.</summary>
    public static EntityUid PlaceBody(IEntityManager entMan, EntityUid grid, string prototype, int x, int y)
    {
        var body = Place(entMan, grid, prototype, x, y);
        entMan.RemoveComponent<BarotraumaComponent>(body);
        entMan.RemoveComponent<RespiratorComponent>(body);
        entMan.System<SharedGodmodeSystem>().EnableGodmode(body);
        return body;
    }
}
