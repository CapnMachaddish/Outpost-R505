#nullable enable
using System.Numerics;
using Content.Server.Atmos.Components;
using Content.Server.Body.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.RaceSlime;

/// <summary>What the Slime Person tests share: a floor to stand on, and bodies that need no air.</summary>
public static class SlimeTestKit
{
    /// <summary>Widens the one-tile test map, so bodies stand beside each other on one grid.</summary>
    public static void LayFloor(IEntityManager entMan, TestMapData map)
    {
        var maps = entMan.System<SharedMapSystem>();
        for (var x = -2; x <= 2; x++)
        {
            for (var y = -2; y <= 2; y++)
            {
                maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);
            }
        }
    }

    /// <summary>Spawns a body in the middle of the floor that doesn't run out of air or burst.</summary>
    public static EntityUid PlaceBody(IEntityManager entMan, TestMapData map, string prototype, float x = 0f)
    {
        var body = entMan.SpawnAttachedTo(prototype, map.GridCoords.Offset(new Vector2(0.5f + x, 0.5f)));
        entMan.RemoveComponent<BarotraumaComponent>(body);
        entMan.RemoveComponent<RespiratorComponent>(body);
        return body;
    }

    /// <summary>A solution of an entity by name, which has to exist.</summary>
    public static Solution Contents(IEntityManager entMan, EntityUid uid, string name)
    {
        Assert.That(entMan.System<SharedSolutionContainerSystem>().TryGetSolution(uid, name, out _, out var solution), Is.True,
            $"no solution {name} on {entMan.ToPrettyString(uid)}");
        return solution!;
    }
}
