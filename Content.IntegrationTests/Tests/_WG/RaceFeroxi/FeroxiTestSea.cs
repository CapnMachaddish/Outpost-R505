#nullable enable
using System.Collections.Generic;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.GroundCover;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._WG.Liquids;
using Content.Shared.Gravity;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._WG.RaceFeroxi;

/// <summary>Open water with air above it on a test grid.</summary>
public static class FeroxiTestSea
{
    public const string Sea = "WGSea";
    public const string Bed = "WGChannelBed";

    /// <summary>Lays a sheet of one tile around the origin of the grid.</summary>
    public static void Lay(TestPair pair, TestMapData map, string tile = Sea, int half = 25)
    {
        var entMan = pair.Server.EntMan;
        entMan.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, GroundCoverTest.Air(293f));
        var gravity = entMan.EnsureComponent<GravityComponent>(map.Grid);
        gravity.Enabled = gravity.Inherent = true;
        entMan.Dirty(map.Grid.Owner, gravity);
        if (tile == Bed)
            entMan.EnsureComponent<WGSwimBelowComponent>(map.Grid);

        var id = pair.Server.ResolveDependency<ITileDefinitionManager>()[tile].TileId;
        var tiles = new List<(Vector2i, Tile)>();
        for (var x = -half; x <= half; x++)
        {
            for (var y = -3; y <= 3; y++)
            {
                tiles.Add((new Vector2i(x, y), new Tile(id)));
            }
        }

        entMan.System<SharedMapSystem>().SetTiles(map.Grid, map.Grid.Comp, tiles);
    }

    /// <summary>Spawns something in the middle of a tile.</summary>
    public static EntityUid SpawnAt(TestPair pair, TestMapData map, string proto, int x, int y = 0)
    {
        var entMan = pair.Server.EntMan;
        return entMan.SpawnAttachedTo(proto, entMan.System<SharedMapSystem>().GridTileToLocal(map.Grid, map.Grid.Comp, new Vector2i(x, y)));
    }
}
