#nullable enable
using Content.Shared.Gravity;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._WG.RaceReptilian;

/// <summary>Widens a one-tile test map into a floor with gravity, so bodies stand beside each other on one grid.</summary>
public static class ReptilianTestFloor
{
    public static void Lay(IEntityManager entities, TestMapData map, int reach)
    {
        var maps = entities.System<SharedMapSystem>();
        for (var x = -reach; x <= reach; x++)
        {
            for (var y = -reach; y <= reach; y++)
            {
                maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);
            }
        }

        var gravity = entities.EnsureComponent<GravityComponent>(map.Grid.Owner);
        gravity.Enabled = true;
        gravity.Inherent = true;
    }
}
