#nullable enable
using Content.IntegrationTests.Pair;
using Content.Server.Atmos.Components;
using Content.Server.Body.Components;
using Content.Shared._WG.Vehicles.Core;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.RaceGoblin;

/// <summary>What the goblin tests share: a deck to stand on, bodies that don't mind the missing air, and full hands.</summary>
public static class GoblinTestKit
{
    public const string Goblin = "MobGoblin";
    public const string Rubbish = "FoodPacketChipsTrash";

    /// <summary>A test map with a deck of eight tiles by five.</summary>
    public static async Task<TestMapData> Deck(TestPair pair)
    {
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        await server.WaitPost(() =>
        {
            var plating = new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            for (var x = 0; x < 8; x++)
            {
                for (var y = 0; y < 5; y++)
                {
                    server.System<SharedMapSystem>().SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), plating);
                }
            }
        });
        return map;
    }

    /// <summary>Spawns something in the middle of a tile of the deck.</summary>
    public static EntityUid Place(IEntityManager entMan, TestMapData map, string? prototype, int x, int y)
    {
        return entMan.SpawnAttachedTo(prototype, new EntityCoordinates(map.Grid.Owner, x + 0.5f, y + 0.5f));
    }

    /// <summary>Spawns a body that needs no air.</summary>
    public static EntityUid PlaceBody(IEntityManager entMan, TestMapData map, string prototype, int x, int y)
    {
        var body = Place(entMan, map, prototype, x, y);
        entMan.RemoveComponent<BarotraumaComponent>(body);
        entMan.RemoveComponent<RespiratorComponent>(body);
        return body;
    }

    /// <summary>Has a body finish a timed job with a tool at once. What the job was for doesn't matter.</summary>
    public static void Work(IEntityManager entMan, EntityUid body, EntityUid tool)
    {
        Assert.That(entMan.System<SharedDoAfterSystem>().TryStartDoAfter(
            new DoAfterArgs(entMan, body, TimeSpan.Zero, new VehicleLockBreakDoAfterEvent(), body, null, tool)), Is.True, "Precondition: the job is done.");
    }

    /// <summary>Puts a new item in a body's hands.</summary>
    public static EntityUid Give(IEntityManager entMan, TestMapData map, EntityUid body, string prototype)
    {
        var item = Place(entMan, map, prototype, 1, 1);
        Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(body, item, checkActionBlocker: false), Is.True,
            $"Precondition: {prototype} is not in hand.");
        return item;
    }
}
