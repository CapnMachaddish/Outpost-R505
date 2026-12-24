#nullable enable
using System.Numerics;
using Content.Server._CE.ZLevels.Flight;
using Content.Server._WG.Perch;
using Content.Server._WG.RaceHarpy.Perch;
using Content.Shared._CE.ZLevels.Flight.Components;
using Content.Shared._WG.Perch;
using Content.Shared._WG.RaceHarpy.Perch;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Standing;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using static Content.IntegrationTests.Tests._WG.Planets.PlanetFixture;

namespace Content.IntegrationTests.Tests._WG.RaceHarpy;

/// <summary>A Harpy lands on tall things out of the air, only under open sky, and comes down on the side it came from.</summary>
[TestFixture]
[TestOf(typeof(WGSkyPerchSystem))]
public sealed class SkyPerchTest
{
    [Test]
    public async Task LandsOutOfTheAirAndTakesOffAtOnce()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var layers = await HarpyTestKit.BuildPlanet(pair);
        var ground = layers[0];
        var landing = entMan.System<WGSkyPerchSystem>();
        var flight = entMan.System<CEZFlightSystem>();

        await server.WaitAssertion(() =>
        {
            var locker = HarpyTestKit.Place(entMan, ground, "LockerSteel", 2, 2);
            var far = HarpyTestKit.Place(entMan, ground, "FloraRockSolid", 4, 4);
            var harpy = HarpyTestKit.PlaceBody(entMan, ground, "MobHarpy", 1, 2);
            var percher = Percher(entMan, harpy);
            var flyer = entMan.GetComponent<CEZFlyerComponent>(harpy);
            var start = entMan.GetComponent<TransformComponent>(harpy).LocalPosition;

            Assert.That(entMan.System<WGPerchSystem>().IsFurniture(far), Is.True, "a boulder is no perch");
            Assert.That(landing.TryLand(percher, locker), Is.False, "it landed without flying");
            Assert.That(landing.TryTakeOff(harpy), Is.False, "it took off from a perch it isn't on");

            Assert.That(flight.TryActivateFlight(harpy), Is.True);
            Assert.That(landing.TryLand(percher, far), Is.False, "it landed out of reach");
            Assert.That(landing.TryLand(percher, locker), Is.True);
            Assert.That(entMan.GetComponent<WGPerchedComponent>(harpy).Spot, Is.EqualTo(locker));
            Assert.That(flyer.Active, Is.False, "it still flies while it sits");

            Assert.That(landing.TryTakeOff(harpy), Is.True);
            Assert.That(entMan.HasComponent<WGPerchedComponent>(harpy), Is.False);
            Assert.That(flyer.Active, Is.True, "it needs a wind-up");
            Assert.That((entMan.GetComponent<TransformComponent>(harpy).LocalPosition - start).Length(), Is.LessThan(0.01f),
                "the perch led it somewhere else");
        });

        await Teardown(pair, layers);
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GrassInARoomIsNoSky()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            HarpyTestKit.LayFloor(entMan, server.ResolveDependency<ITileDefinitionManager>(), map.Grid, HarpyTestKit.OpenTile);
            var locker = HarpyTestKit.Place(entMan, map.Grid.Owner, "LockerSteel", 2, 2);
            var harpy = HarpyTestKit.PlaceBody(entMan, map.Grid.Owner, "MobHarpy", 1, 2);
            Assert.That(entMan.System<CEZFlightSystem>().TryActivateFlight(harpy), Is.True);
            Assert.That(entMan.System<WGSkyPerchSystem>().TryLand(Percher(entMan, harpy), locker), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NeedsOpenSkyAndFallsWhenHit()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var layers = await HarpyTestKit.BuildPlanet(pair);
        var ground = layers[0];
        var landing = entMan.System<WGSkyPerchSystem>();

        await server.WaitAssertion(() =>
        {
            var roofs = entMan.System<SharedRoofSystem>();
            var roof = entMan.EnsureComponent<RoofComponent>(ground);
            var grid = entMan.GetComponent<MapGridComponent>(ground);
            var locker = HarpyTestKit.Place(entMan, ground, "LockerSteel", 2, 2);
            var harpy = HarpyTestKit.PlaceBody(entMan, ground, "MobHarpy", 1, 2, godmode: false);
            var percher = Percher(entMan, harpy);

            Assert.That(entMan.System<CEZFlightSystem>().TryActivateFlight(harpy), Is.True);
            roofs.SetRoof((ground, grid, roof), new Vector2i(2, 2), true);
            Assert.That(landing.TryLand(percher, locker), Is.False, "it landed on a locker under a roof");

            roofs.SetRoof((ground, grid, roof), new Vector2i(2, 2), false);
            Assert.That(landing.TryLand(percher, locker), Is.True);
            Assert.That(entMan.GetComponent<WGPercherComponent>(harpy).Guns, Is.EqualTo(WGPerchGuns.OneHanded));

            var scratch = new WolfmedBodyHitEvent(1);
            entMan.EventBus.RaiseLocalEvent(harpy, ref scratch);
            Assert.That(entMan.HasComponent<WGPerchedComponent>(harpy), Is.True, "a scratch knocked it off");

            var hit = new WolfmedBodyHitEvent(5);
            entMan.EventBus.RaiseLocalEvent(harpy, ref hit);
            Assert.That(entMan.HasComponent<WGPerchedComponent>(harpy), Is.False, "a solid hit left it up there");
            Assert.That(entMan.System<StandingStateSystem>().IsDown(harpy), Is.True, "it landed on its feet");
            Assert.That(landing.TryTakeOff(harpy), Is.False, "it flew off while it was down");
        });

        await Teardown(pair, layers);
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ComesDownWhereItFlewInFrom()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var layers = await HarpyTestKit.BuildPlanet(pair);
        var ground = layers[0];
        var landing = entMan.System<WGSkyPerchSystem>();
        var perch = entMan.System<WGPerchSystem>();
        var flight = entMan.System<CEZFlightSystem>();

        EntityUid harpy = default, gap = default;
        await server.WaitAssertion(() =>
        {
            // Over lava: only with a floor it flew over within reach.
            var locker = HarpyTestKit.Place(entMan, ground, "LockerSteel", 2, 2);
            HarpyTestKit.Place(entMan, ground, "FloorLavaEntity", 1, 2);
            var lost = HarpyTestKit.PlaceBody(entMan, ground, "MobHarpy", 1, 2);
            Assert.That(flight.TryActivateFlight(lost), Is.True);
            Assert.That(landing.TryLand(Percher(entMan, lost), locker), Is.False, "it landed with no way back but lava");
            entMan.DeleteEntity(lost);

            harpy = HarpyTestKit.PlaceBody(entMan, ground, "MobHarpy", 1, 1);
            Assert.That(flight.TryActivateFlight(harpy), Is.True);
            entMan.System<SharedTransformSystem>().SetCoordinates(harpy, new EntityCoordinates(ground, 1.5f, 2.5f));
            Assert.That(landing.TryLand(Percher(entMan, harpy), locker), Is.True, "it forgot the floor it flew over");
            Assert.That(perch.Leave(harpy), Is.True);
            Assert.That((Position() - new Vector2(1.5f, 1.5f)).Length(), Is.LessThan(0.01f), "it didn't come down on that floor");

            // A locker that fills the gap in a wall, reached from the west.
            HarpyTestKit.Place(entMan, ground, "WallSolid", 8, 1);
            HarpyTestKit.Place(entMan, ground, "WallSolid", 8, 3);
            gap = HarpyTestKit.Place(entMan, ground, "LockerSteel", 8, 2);
            entMan.System<SharedTransformSystem>().SetCoordinates(harpy, new EntityCoordinates(ground, 7.5f, 2.5f));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            entMan.System<SharedTransformSystem>().SetCoordinates(harpy, new EntityCoordinates(ground, 7.5f, 2.5f));
            if (!entMan.GetComponent<CEZFlyerComponent>(harpy).Active)
                Assert.That(flight.TryActivateFlight(harpy), Is.True);
            Assert.That(landing.TryLand(Percher(entMan, harpy), gap), Is.True);
            HarpyTestKit.Place(entMan, ground, "LockerSteel", 7, 2);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(perch.Leave(harpy), Is.True);
            Assert.That(Position().X, Is.LessThan(8f), "it hopped down on the far side of the wall");
        });

        await Teardown(pair, layers);
        await pair.CleanReturnAsync();

        Vector2 Position() => entMan.GetComponent<TransformComponent>(harpy).LocalPosition;
    }

    [Test]
    public async Task StaysUpWhenWalledInOnItsSide()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var layers = await HarpyTestKit.BuildPlanet(pair);
        var ground = layers[0];
        var landing = entMan.System<WGSkyPerchSystem>();
        var perch = entMan.System<WGPerchSystem>();

        // A locker in the only gap of a wall, with floor on both sides.
        EntityUid harpy = default, gap = default, onWayBack = default;
        await server.WaitPost(() =>
        {
            HarpyTestKit.Place(entMan, ground, "WallSolid", 8, 1);
            HarpyTestKit.Place(entMan, ground, "WallSolid", 8, 3);
            gap = HarpyTestKit.Place(entMan, ground, "LockerSteel", 8, 2);
            harpy = HarpyTestKit.PlaceBody(entMan, ground, "MobHarpy", 7, 2);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.System<CEZFlightSystem>().TryActivateFlight(harpy), Is.True);
            Assert.That(landing.TryLand(Percher(entMan, harpy), gap), Is.True);
            for (var x = 6; x <= 7; x++)
            {
                for (var y = 1; y <= 3; y++)
                {
                    var wall = HarpyTestKit.Place(entMan, ground, "WallSolid", x, y);
                    if (x == 7 && y == 2)
                        onWayBack = wall;
                }
            }
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            perch.Leave(harpy);
            Assert.That(entMan.HasComponent<WGPerchedComponent>(harpy), Is.True, "it left with no room on its side");
            Assert.That((Position() - new Vector2(8.5f, 2.5f)).Length(), Is.LessThan(0.01f), "the perch let it past the wall");
            Assert.That(landing.TryTakeOff(harpy), Is.False, "it flew off with no room on its side");
            entMan.DeleteEntity(onWayBack);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(perch.Leave(harpy), Is.True);
            Assert.That(entMan.HasComponent<WGPerchedComponent>(harpy), Is.False);
            Assert.That((Position() - new Vector2(7.5f, 2.5f)).Length(), Is.LessThan(0.01f), "it forgot the way back");
        });

        await Teardown(pair, layers);
        await pair.CleanReturnAsync();

        Vector2 Position() => entMan.GetComponent<TransformComponent>(harpy).LocalPosition;
    }

    private static Entity<WGSkyPercherComponent> Percher(IEntityManager entMan, EntityUid harpy)
    {
        return (harpy, entMan.GetComponent<WGSkyPercherComponent>(harpy));
    }
}