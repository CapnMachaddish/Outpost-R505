#nullable enable
using System.Linq;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Fire;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._ES.TileFires;
using Content.Shared._WG.WolfWeather;
using Content.Shared.Atmos.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Timing;
using static Content.IntegrationTests.Tests._WG.Planets.PlanetFixture;

namespace Content.IntegrationTests.Tests._WG.Fire;

/// <summary>Fire lifetime, exposure to rain and sustained contact with a burning tile.</summary>
[TestFixture]
public sealed class FireExposureTest
{
    /// <summary>Light rain overcomes even a growing fire, but leaves the same fire under a roof alone.</summary>
    [Test]
    public async Task RainReachesOnlyOpenFires()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        await EnableFeature(pair);
        var layers = await BuildStandalone(pair);
        var ground = layers[0];
        EntityUid open = default, covered = default, human = default;
        await server.WaitPost(() =>
        {
            var grid = entities.GetComponent<MapGridComponent>(ground);
            var grass = new Tile(server.ResolveDependency<ITileDefinitionManager>()["FloorPlanetGrass"].TileId);
            var maps = server.System<SharedMapSystem>();
            foreach (var x in new[] { 0, 5, 10 })
                maps.SetTile(ground, grid, new Vector2i(x, 0), grass);

            var roof = entities.EnsureComponent<RoofComponent>(ground);
            server.System<SharedRoofSystem>().SetRoof((ground, grid, roof), new Vector2i(5, 0), true);
            open = entities.SpawnAttachedTo("ESTileFireStage4", new EntityCoordinates(ground, 0.5f, 0.5f));
            covered = entities.SpawnAttachedTo("ESTileFireStage4", new EntityCoordinates(ground, 5.5f, 0.5f));
            human = entities.SpawnAttachedTo("MobHuman", new EntityCoordinates(ground, 10.5f, 0.5f));
            server.System<FlammableSystem>().SetFireStacks(human, 5, ignite: true);
            server.System<SharedWolfWeatherSystem>().SetWeather(ground, "WGRainLight", null, 0);
        });

        await RunWorldSeconds(pair, 12);
        await server.WaitAssertion(() =>
        {
            var fires = server.System<WGGroundFireSystem>();
            Assert.That(fires.RainStopsSpread(open), Is.True);
            Assert.That(fires.RainStopsSpread(covered), Is.False);
        });
        await RunWorldSeconds(pair, 23);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.Deleted(open), "The exposed fire outgrew light rain.");
            Assert.That(entities.GetComponent<FlammableComponent>(covered).OnFire, "It rained through a roof.");
            Assert.That(entities.GetComponent<FlammableComponent>(human).OnFire, Is.False);
        });
        await Teardown(pair, layers);
        await pair.CleanReturnAsync();
    }

    /// <summary>Even a fire that never gets a spread update has a deadline at spawn.</summary>
    [Test]
    public async Task GroundLifetimeStartsAtIgnition()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await EnableFeature(pair);
        var layers = await BuildStandalone(pair);
        await server.WaitAssertion(() =>
        {
            var ground = layers[0];
            var grid = server.EntMan.GetComponent<MapGridComponent>(ground);
            var tile = new Tile(server.ResolveDependency<ITileDefinitionManager>()[FloorTile].TileId);
            server.System<SharedMapSystem>().SetTile(ground, grid, Vector2i.Zero, tile);
            var fire = server.EntMan.SpawnAttachedTo("ESTileFire", new EntityCoordinates(ground, 0.5f, 0.5f));
            var comp = server.EntMan.GetComponent<ESTileFireComponent>(fire);
            var now = server.ResolveDependency<IGameTiming>().CurTime;
            Assert.That(comp.SmolderTime - now, Is.EqualTo(WGGroundFireSystem.Lifetime));
            Assert.That(comp.SmolderDeleteFireChance, Is.EqualTo(1f));
        });
        await Teardown(pair, layers);
        await pair.CleanReturnAsync();
    }

    /// <summary>A surviving smoulder runs out of fuel even in an unlimited supply of air.</summary>
    [Test]
    public async Task SmoulderingFireBurnsOut()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        EntityUid fire = default;
        await server.WaitPost(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            fire = server.EntMan.SpawnAttachedTo("ESTileFire", map.GridCoords);
            var comp = server.EntMan.GetComponent<ESTileFireComponent>(fire);
            comp.SmolderDeleteFireChance = 0f;
            comp.SmolderTime = server.ResolveDependency<IGameTiming>().CurTime;
        });
        await RunWorldSeconds(pair, 20);
        await server.WaitAssertion(() => Assert.That(server.EntMan.Deleted(fire), "The smoulder became permanent."));
        await pair.CleanReturnAsync();
    }

    /// <summary>Measure the Heat that actually reached the patient's body parts.</summary>
    private static float Heat(IEntityManager entities, EntityUid human)
    {
        return entities.System<SharedBodySystem>().GetBodyChildren(human)
            .Sum(p => entities.GetComponent<DamageableComponent>(p.Id).Damage.DamageDict["Heat"].Float());
    }

    /// <summary>A single stack does appreciable damage without extending the ten-second burn.</summary>
    [Test]
    public async Task OneStackBurnsOut()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        EntityUid human = default;
        await server.WaitPost(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            human = server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            server.System<FlammableSystem>().SetFireStacks(human, 1, ignite: true);
        });

        await RunWorldSeconds(pair, 11);
        await server.WaitAssertion(() =>
        {
            var heat = Heat(server.EntMan, human);
            TestContext.Out.WriteLine($"One stack dealt {heat} Heat.");
            Assert.That(heat, Is.InRange(9f, 13f));
            Assert.That(server.EntMan.GetComponent<FlammableComponent>(human).OnFire, Is.False);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Standing still in fire builds stacks and leaving it allows the remaining stacks to fade.</summary>
    [Test]
    public async Task StandingInFireKeepsBurning()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid human = default, fire = default;
        await server.WaitPost(() =>
        {
            server.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, WolfmedIvDripTest.StationAir());
            human = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            fire = entities.SpawnAttachedTo("ESTileFire", map.GridCoords);
        });

        await RunWorldSeconds(pair, 8);
        await server.WaitAssertion(() =>
        {
            var stacks = entities.GetComponent<FlammableComponent>(human).FireStacks;
            var heat = Heat(entities, human);
            TestContext.Out.WriteLine($"After 8 seconds in a small fire, {stacks} stacks and {heat} Heat.");
            Assert.That(stacks, Is.GreaterThan(1f));
            Assert.That(heat, Is.GreaterThan(5f));
            server.System<FlammableSystem>().Extinguish(fire);
        });
        await RunWorldSeconds(pair, 45);
        await server.WaitAssertion(() => Assert.That(entities.GetComponent<FlammableComponent>(human).OnFire, Is.False));
        await pair.CleanReturnAsync();
    }
}
