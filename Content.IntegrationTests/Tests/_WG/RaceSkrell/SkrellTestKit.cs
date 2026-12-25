#nullable enable
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.RaceHuman;
using Content.Server.Atmos.EntitySystems;
using Content.Shared.Atmos;
using Content.Shared.Cuffs;
using Content.Shared.Cuffs.Components;
using Content.Shared.Damage;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.RaceSkrell;

/// <summary>What the Skrell tests share: a deck to stand on, the air over it and people on it.</summary>
public static class SkrellTestKit
{
    public const string Skrell = "RMCMobSkrell";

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

    /// <summary>Fills the map with this much oxygen, and nitrogen up to a normal pressure, at room temperature.</summary>
    public static void SetAir(IEntityManager entMan, TestMapData map, float oxygen)
    {
        var air = new GasMixture(Atmospherics.CellVolume) { Temperature = Atmospherics.T20C };
        air.AdjustMoles(Gas.Oxygen, oxygen);
        air.AdjustMoles(Gas.Nitrogen, Atmospherics.MolesCellStandard - oxygen);
        entMan.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, air);
    }

    /// <summary>Spawns something in the middle of a tile of the deck.</summary>
    public static EntityUid Place(IEntityManager entMan, TestMapData map, string prototype, int x, int y)
    {
        return entMan.SpawnAttachedTo(prototype, new EntityCoordinates(map.Grid.Owner, x + 0.5f, y + 0.5f));
    }

    /// <summary>As <see cref="Place"/>, for someone who has to stay well on the airless map.</summary>
    public static EntityUid PlaceSafe(IEntityManager entMan, TestMapData map, string prototype, int x, int y)
    {
        var body = Place(entMan, map, prototype, x, y);
        VacuumProof.Protect(entMan, body);
        return body;
    }

    /// <summary>How much water someone has left.</summary>
    public static float Water(IEntityManager entMan, EntityUid uid)
    {
        return entMan.GetComponent<ThirstComponent>(uid).CurrentThirst;
    }

    public static void SetWater(IEntityManager entMan, EntityUid uid, float water)
    {
        entMan.System<ThirstSystem>().SetThirst(uid, entMan.GetComponent<ThirstComponent>(uid), water);
    }

    public static void Cuff(IEntityManager entMan, TestMapData map, EntityUid uid)
    {
        // Cuffs only go on from within reach.
        var where = entMan.GetComponent<TransformComponent>(uid).LocalPosition;
        var cuffs = entMan.SpawnAttachedTo("Handcuffs", new EntityCoordinates(map.Grid.Owner, where));
        Assert.That(entMan.System<SharedCuffableSystem>().TryAddNewCuffs(uid, uid, cuffs), Is.True);
    }

    public static void Uncuff(IEntityManager entMan, EntityUid uid)
    {
        entMan.DeleteEntity(entMan.GetComponent<CuffableComponent>(uid).LastAddedCuffs);
    }

    public static float Suffocation(IEntityManager entMan, EntityUid uid)
    {
        return entMan.GetComponent<DamageableComponent>(uid).Damage.DamageDict.TryGetValue("Asphyxiation", out var damage) ? damage.Float() : 0f;
    }
}
