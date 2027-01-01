#nullable enable
using System.Collections.Generic;
using Content.Server._WG.Liquids;
using Content.Shared.Atmos;
using Content.Shared.Damage.Components;
using Content.Shared.Gravity;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Liquids;

/// <summary>An animal nobody plays keeps afloat at sea where a person tires, so it doesn't drown (report 2713).</summary>
[TestFixture]
[TestOf(typeof(WGSeaSpillSystem))]
public sealed class AnimalSwimTest
{
    [Test]
    public async Task AnimalsDoNotTireAtTheSurface()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var scene = await pair.CreateTestMap();
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var grid = scene.Grid;
        EntityUid frog = default, human = default;

        await server.WaitPost(() =>
        {
            var air = GroundCover.GroundCoverTest.Air(Atmospherics.T20C);
            server.System<Content.Server.Atmos.EntitySystems.AtmosphereSystem>().SetMapAtmosphere(scene.MapUid, false, air);
            var sea = new List<(Vector2i, Tile)>();
            for (var x = -20; x <= 20; x++)
            for (var y = -20; y <= 20; y++)
                sea.Add((new Vector2i(x, y), new Tile(tiles["WGSea"].TileId)));
            maps.SetTiles(grid, grid.Comp, sea);

            var gravity = em.EnsureComponent<GravityComponent>(grid);
            gravity.Enabled = gravity.Inherent = true;
            em.Dirty(grid, gravity);
            frog = em.SpawnAttachedTo("MobFrog", maps.GridTileToLocal(grid, grid.Comp, Vector2i.Zero));
            human = em.SpawnAttachedTo("MobHuman", maps.GridTileToLocal(grid, grid.Comp, new Vector2i(3, 0)));
        });
        await server.WaitRunTicks(pair.SecondsToTicks(4));

        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<StaminaComponent>(human).StaminaDamage, Is.Positive, "Precondition: a person tires here.");
            Assert.That(em.GetComponent<StaminaComponent>(frog).StaminaDamage, Is.Zero, "The frog is on its way to drowning.");
        });

        await pair.CleanReturnAsync();
    }
}
