#nullable enable
using Content.IntegrationTests.Pair;
using Content.Server.Atmos.Components;
using Content.Server.Body.Components;
using Content.Server.Stack;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Stacks;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.RaceArachnid;

/// <summary>What the Arachnid tests share: a deck to stand on, and bodies that don't mind the missing air.</summary>
public static class ArachnidTestKit
{
    public const string Arachnid = "MobArachnid";

    /// <summary>A test map with a deck of eight tiles by five, its first tile where the grid has its own.</summary>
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
    public static EntityUid Place(IEntityManager entMan, TestMapData map, string prototype, int x, int y)
    {
        return entMan.SpawnAttachedTo(prototype, new EntityCoordinates(map.Grid.Owner, x + 0.5f, y + 0.5f));
    }

    /// <summary>Spawns a body that needs no air.</summary>
    public static EntityUid PlaceBody(IEntityManager entMan, TestMapData map, string prototype, int x, int y)
    {
        return Protect(entMan, Place(entMan, map, prototype, x, y));
    }

    /// <summary>Lets a body do without air, and keeps the cold of space from slowing it.</summary>
    public static EntityUid Protect(IEntityManager entMan, EntityUid body)
    {
        entMan.RemoveComponent<AtmosExposedComponent>(body);
        entMan.RemoveComponent<BarotraumaComponent>(body);
        entMan.RemoveComponent<RespiratorComponent>(body);
        return body;
    }

    /// <summary>Puts a stack of silk in a body's hand.</summary>
    public static EntityUid GiveSilk(IEntityManager entMan, EntityUid body, int count)
    {
        var silk = entMan.SpawnAttachedTo("MaterialWebSilk1", entMan.GetComponent<TransformComponent>(body).Coordinates);
        entMan.System<StackSystem>().SetCount(silk, count);
        Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(body, silk, checkActionBlocker: false), Is.True,
            "Precondition: the silk is not in hand.");
        return silk;
    }

    /// <summary>How much is left of a stack; none if it was used up.</summary>
    public static int Left(IEntityManager entMan, EntityUid stack)
    {
        return entMan.TryGetComponent<StackComponent>(stack, out var comp) && !entMan.Deleted(stack) ? comp.Count : 0;
    }
}
