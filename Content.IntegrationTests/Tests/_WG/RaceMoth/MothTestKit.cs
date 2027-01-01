using Content.Server.Atmos.Components;
using Content.Server.Body.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.RaceMoth;

/// <summary>What the moth tests share.</summary>
public static class MothTestKit
{
    /// <summary>Keeps a body awake on the airless test map. Godmode won't do: it cancels status effects, a flash among them.</summary>
    public static void Protect(IEntityManager entMan, EntityUid body)
    {
        entMan.RemoveComponent<BarotraumaComponent>(body);
        entMan.RemoveComponent<RespiratorComponent>(body);
    }

    /// <summary>Lays a deck five tiles deep to the east of a grid's first tile.</summary>
    public static void LayDeck(IEntityManager entMan, ITileDefinitionManager tiles, Entity<MapGridComponent> grid, int length)
    {
        var maps = entMan.System<SharedMapSystem>();
        var floor = new Tile(tiles["Plating"].TileId);
        for (var x = 0; x < length; x++)
        {
            for (var y = 0; y < 5; y++)
                maps.SetTile(grid, new Vector2i(x, y), floor);
        }
    }
}
