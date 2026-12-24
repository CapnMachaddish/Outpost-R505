#nullable enable
using Content.IntegrationTests.Pair;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Components;
using Content.Shared.Atmos;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.RaceResomi;

/// <summary>What the Resomi tests share: a deck to stand on, and bodies that don't mind the missing air.</summary>
public static class ResomiTestKit
{
    public const string Resomi = "MobResomi";
    public const string Human = "MobHuman";

    /// <summary>A test map with a deck of eight tiles by five, its first tile where the grid has its own.</summary>
    public static async Task<TestMapData> Deck(TestPair pair, bool air = false)
    {
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        await server.WaitPost(() =>
        {
            for (var x = 0; x < 8; x++)
            {
                for (var y = 0; y < 5; y++)
                {
                    SetTile(server.EntMan, map, x, y, server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
                }
            }

            if (!air)
                return;

            var mix = new GasMixture(Atmospherics.CellVolume) { Temperature = Atmospherics.T20C };
            mix.AdjustMoles(Gas.Oxygen, Atmospherics.OxygenMolesStandard);
            mix.AdjustMoles(Gas.Nitrogen, Atmospherics.NitrogenMolesStandard);
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, mix);
        });
        return map;
    }

    /// <summary>Lays one tile of the deck, or takes it away with a type of 0.</summary>
    public static void SetTile(IEntityManager entMan, TestMapData map, int x, int y, int type)
    {
        entMan.System<SharedMapSystem>().SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), new Tile(type));
    }

    /// <summary>Spawns something in the middle of a tile of the deck.</summary>
    public static EntityUid Place(IEntityManager entMan, TestMapData map, string prototype, int x, int y)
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
}
