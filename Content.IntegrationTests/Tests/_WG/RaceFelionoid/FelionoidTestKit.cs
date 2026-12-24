#nullable enable
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server.Atmos.Components;
using Content.Server.Body.Components;
using Content.Server.Gravity;
using Content.Shared.Gravity;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.RaceFelionoid;

/// <summary>What the Felionoid tests share: a deck with gravity, and bodies that don't mind the missing air.</summary>
public static class FelionoidTestKit
{
    public const string Felionoid = "MobFelionoid";
    public const string Human = "MobHuman";

    /// <summary>A test map with a deck of twelve tiles by five and gravity on it.</summary>
    public static async Task<TestMapData> Deck(TestPair pair)
    {
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        await server.WaitPost(() =>
        {
            var plating = server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId;
            for (var x = 0; x < 12; x++)
            {
                for (var y = 0; y < 5; y++)
                {
                    server.System<SharedMapSystem>().SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), new Tile(plating));
                }
            }

            var gravity = server.EntMan.EnsureComponent<GravityComponent>(map.Grid.Owner);
            server.System<GravitySystem>().EnableGravity(map.Grid.Owner, gravity);
        });
        await pair.RunTicksSync(3);
        return map;
    }

    /// <summary>Spawns something in the middle of a tile of the deck.</summary>
    public static EntityUid Place(IEntityManager entMan, TestMapData map, string prototype, int x, int y)
    {
        return entMan.SpawnAttachedTo(prototype, new EntityCoordinates(map.Grid.Owner, new Vector2(x + 0.5f, y + 0.5f)));
    }

    /// <summary>Spawns a body that needs no air.</summary>
    public static EntityUid PlaceBody(IEntityManager entMan, TestMapData map, string prototype, int x, int y)
    {
        var body = Place(entMan, map, prototype, x, y);
        entMan.RemoveComponent<BarotraumaComponent>(body);
        entMan.RemoveComponent<RespiratorComponent>(body);
        return body;
    }
}
