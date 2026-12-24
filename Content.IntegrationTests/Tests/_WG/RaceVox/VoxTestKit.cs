#nullable enable
using Content.IntegrationTests.Pair;
using Content.Server.Atmos.EntitySystems;
using Content.Shared.Atmos;
using Content.Shared.Damage;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.RaceVox;

/// <summary>What the Vox tests share: a deck to stand on and the air over it.</summary>
public static class VoxTestKit
{
    public const string Vox = "MobVox";

    /// <summary>A test map with a deck of eight tiles by five and this much oxygen and nitrogen over it, at room temperature.</summary>
    public static async Task<TestMapData> Deck(TestPair pair, float oxygen, float nitrogen)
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

            SetAir(server.EntMan, map, oxygen, nitrogen);
        });
        return map;
    }

    /// <summary>A deck under pure nitrogen, where a Vox breathes freely.</summary>
    public static Task<TestMapData> VoxDeck(TestPair pair)
    {
        return Deck(pair, 0f, Atmospherics.MolesCellStandard);
    }

    /// <summary>A deck under station air.</summary>
    public static Task<TestMapData> AirDeck(TestPair pair)
    {
        return Deck(pair, Atmospherics.OxygenMolesStandard, Atmospherics.NitrogenMolesStandard);
    }

    public static void SetAir(IEntityManager entMan, TestMapData map, float oxygen, float nitrogen, float temperature = Atmospherics.T20C)
    {
        var air = new GasMixture(Atmospherics.CellVolume) { Temperature = temperature };
        air.AdjustMoles(Gas.Oxygen, oxygen);
        air.AdjustMoles(Gas.Nitrogen, nitrogen);
        entMan.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, air);
    }

    /// <summary>Spawns something in the middle of a tile of the deck.</summary>
    public static EntityUid Place(IEntityManager entMan, TestMapData map, string prototype, int x, int y)
    {
        return entMan.SpawnAttachedTo(prototype, new EntityCoordinates(map.Grid.Owner, x + 0.5f, y + 0.5f));
    }

    public static float Poison(IEntityManager entMan, EntityUid uid)
    {
        return entMan.GetComponent<DamageableComponent>(uid).Damage.DamageDict.TryGetValue("Poison", out var damage) ? damage.Float() : 0f;
    }
}
