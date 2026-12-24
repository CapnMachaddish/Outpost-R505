#nullable enable
using System.Linq;
using Content.Shared.Gravity;
using Content.Shared.Stacks;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._WG.RaceDwarf;

/// <summary>What the dwarf tests share: a floor with gravity to stand on, and a count of the ore lying about.</summary>
public static class DwarfTestFloor
{
    /// <summary>Lays a strip of floor from <paramref name="left"/> to <paramref name="right"/>, five tiles deep.</summary>
    public static void Lay(IEntityManager entities, TestMapData map, int left, int right)
    {
        var maps = entities.System<SharedMapSystem>();
        for (var x = left; x <= right; x++)
        {
            for (var y = -2; y <= 2; y++)
            {
                maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);
            }
        }

        var gravity = entities.EnsureComponent<GravityComponent>(map.Grid.Owner);
        gravity.Enabled = true;
        gravity.Inherent = true;
    }

    /// <summary>The middle of a tile on the test grid.</summary>
    public static EntityCoordinates At(TestMapData map, int x, int y = 0)
    {
        return new EntityCoordinates(map.Grid.Owner, x + 0.5f, y + 0.5f);
    }

    /// <summary>Every unit of a stack in the world.</summary>
    public static int Units(IEntityManager entities, string stack)
    {
        return entities.EntityQuery<StackComponent>(true).Where(comp => comp.StackTypeId == stack).Sum(comp => comp.Count);
    }
}
