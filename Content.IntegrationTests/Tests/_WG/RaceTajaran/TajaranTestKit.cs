using Content.Server.Atmos.Components;
using Content.Server.Body.Components;
using Content.Shared.Damage.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.RaceTajaran;

/// <summary>What the Tajaran tests share.</summary>
public static class TajaranTestKit
{
    /// <summary>Keeps a body awake on the airless test map. Godmode alone doesn't stop a brain running out of air.</summary>
    public static void Protect(IEntityManager entMan, EntityUid body)
    {
        entMan.RemoveComponent<BarotraumaComponent>(body);
        entMan.RemoveComponent<RespiratorComponent>(body);
        entMan.System<SharedGodmodeSystem>().EnableGodmode(body);
    }

    /// <summary>Lays a strip of floor to the east of a grid's first tile.</summary>
    public static void LayFloor(IEntityManager entMan, ITileDefinitionManager tiles, Entity<MapGridComponent> grid, int length, string tile = "Plating")
    {
        var maps = entMan.System<SharedMapSystem>();
        var floor = new Tile(tiles[tile].TileId);
        for (var x = 0; x < length; x++)
        {
            for (var y = 0; y < 3; y++)
                maps.SetTile(grid, new Vector2i(x, y), floor);
        }
    }
}