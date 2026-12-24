using System.Collections.Generic;
using Content.IntegrationTests.Pair;
using Content.Server.Atmos.Components;
using Content.Server.Body.Components;
using Content.Server.Parallax;
using Content.Shared.Damage.Systems;
using Content.Shared.Parallax.Biomes;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using static Content.IntegrationTests.Tests._WG.Planets.PlanetFixture;

namespace Content.IntegrationTests.Tests._WG.RaceHarpy;

/// <summary>What the Harpy tests share: a floor, and bodies that stay awake on the airless map.</summary>
public static class HarpyTestKit
{
    /// <summary>A tile that takes weather, off a planet too.</summary>
    public const string OpenTile = "FloorPlanetGrass";

    /// <summary>A tile indoors.</summary>
    public const string IndoorTile = "FloorSteel";

    /// <summary>
    /// Builds a planet with a bare floor 32 tiles square around its middle, where nothing grows. Returns its levels, ground
    /// first; the fixture's <c>Teardown</c> takes them down.
    /// </summary>
    public static async Task<List<EntityUid>> BuildPlanet(TestPair pair)
    {
        await EnableFeature(pair);
        var layers = await BuildStandalone(pair);
        var entMan = pair.Server.EntMan;
        await pair.Server.WaitPost(() =>
            entMan.System<BiomeSystem>().SetEnabled((layers[0], entMan.GetComponent<BiomeComponent>(layers[0])), false));
        await LayTiles(pair, layers[0], new Vector2i(-16, -16), new Vector2i(16, 16));
        return layers;
    }

    /// <summary>Lays a square floor, with its first tile where the test map's grid has its own.</summary>
    public static void LayFloor(IEntityManager entMan, ITileDefinitionManager tiles, Entity<MapGridComponent> grid, string tile, int size = 5)
    {
        var maps = entMan.System<SharedMapSystem>();
        var floor = new Tile(tiles[tile].TileId);
        for (var x = 0; x < size; x++)
        {
            for (var y = 0; y < size; y++)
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

    /// <summary>Spawns a body that doesn't run out of air. Godmode, unless it has to be hurt.</summary>
    public static EntityUid PlaceBody(IEntityManager entMan, EntityUid grid, string prototype, int x, int y, bool godmode = true)
    {
        var body = Place(entMan, grid, prototype, x, y);
        var meta = entMan.GetComponent<MetaDataComponent>(body);
        if (meta.EntityLifeStage < EntityLifeStage.MapInitialized)
            entMan.RunMapInit(body, meta);

        entMan.RemoveComponent<BarotraumaComponent>(body);
        entMan.RemoveComponent<RespiratorComponent>(body);
        if (godmode)
            entMan.System<SharedGodmodeSystem>().EnableGodmode(body);

        return body;
    }
}