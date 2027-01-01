#nullable enable
using System.Numerics;
using Content.Server._CE.ZLevels.Flight;
using Content.Server._WG.RaceHarpy.Wind;
using Content.Server._WG.WolfWeather;
using Content.Shared._CE.ZLevels.Flight.Components;
using Content.Shared._WG.RaceHarpy.Wind;
using Content.Shared._WG.WolfWeather;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Bed.Sleep;
using Content.Shared.Cuffs;
using Content.Shared.Damage.Components;
using Content.Shared.Inventory;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using static Content.IntegrationTests.Tests._WG.Planets.PlanetFixture;

namespace Content.IntegrationTests.Tests._WG.RaceHarpy;

/// <summary>A planet's strong wind holds a flying Harpy up and carries it off, for as long as it is awake, free and steered by a player.</summary>
[TestFixture]
[TestOf(typeof(WGWindRideSystem))]
public sealed class WindRideTest
{
    private static readonly ProtoId<WolfWeatherPrototype> Sandstorm = "WGSandstorm";
    private static readonly ProtoId<WolfWeatherPrototype> Drizzle = "WGRainLight";
    private static readonly ProtoId<WolfWeatherPrototype> Thunder = "WGThunderstorm";

    [Test]
    public async Task HoversForFreeAndDrifts()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var layers = await HarpyTestKit.BuildPlanet(pair);
        var riding = entMan.System<WGWindRideSystem>();
        var flight = entMan.System<CEZFlightSystem>();
        var weather = entMan.System<WolfWeatherSystem>();

        EntityUid harpy = default;
        await server.WaitAssertion(() =>
        {
            harpy = HarpyTestKit.PlaceBody(entMan, layers[0], "MobHarpy", 0, 0, godmode: false);
            server.PlayerMan.SetAttachedEntity(pair.Player!, harpy);

            weather.SetWeather(layers[0], Sandstorm, null);
            Assert.That(riding.TryRide(Rider()), Is.False, "it rides the wind on foot");
            Assert.That(flight.TryActivateFlight(harpy), Is.True);

            weather.SetWeather(layers[0], Drizzle, null);
            Assert.That(riding.TryRide(Rider()), Is.False, "a light breeze holds it up");

            weather.SetWeather(layers[0], Sandstorm, null);
            Assert.That(riding.TryRide(Rider()), Is.True);
        });
        await pair.RunSeconds(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<CEZFlyerComponent>(harpy).Active, Is.True);
            Assert.That(Rider().Comp.Riding, Is.True);
            Assert.That(Tiredness(), Is.Zero, "hovering on the wind tired it");

            // One tile a second, once it is up to speed.
            Assert.That(entMan.GetComponent<TransformComponent>(harpy).LocalPosition.X, Is.GreaterThan(2.5f), "the wind didn't carry it");
            weather.SetWeather(layers[0], null, null);
        });
        await pair.RunSeconds(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(Rider().Comp.Riding, Is.False, "it rides a wind that has died down");
            Assert.That(entMan.GetComponent<CEZFlyerComponent>(harpy).Active, Is.True, "it fell when the wind died down");
            Assert.That(Tiredness(), Is.GreaterThan(0f), "hovering is free without wind");
            server.PlayerMan.SetAttachedEntity(pair.Player!, null);
        });

        await Teardown(pair, layers);
        await pair.CleanReturnAsync();

        Entity<WGWindRiderComponent> Rider() => (harpy, entMan.GetComponent<WGWindRiderComponent>(harpy));
        float Tiredness() => entMan.GetComponent<StaminaComponent>(harpy).StaminaDamage;
    }

    [Test]
    public async Task EndsWhenItCantSteer()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var layers = await HarpyTestKit.BuildPlanet(pair);
        var riding = entMan.System<WGWindRideSystem>();

        await server.WaitPost(() => entMan.System<WolfWeatherSystem>().SetWeather(layers[0], Sandstorm, null));
        await Ends("asleep", harpy => entMan.System<SleepingSystem>().TrySleeping(harpy));
        await Ends("cuffed", harpy => entMan.System<SharedCuffableSystem>()
            .TryAddNewCuffs(harpy, harpy, HarpyTestKit.Place(entMan, layers[0], "Handcuffs", 0, 0)));
        await Ends("without a player", _ =>
        {
            server.PlayerMan.SetAttachedEntity(pair.Player!, null);
            return true;
        });

        await Teardown(pair, layers);
        await pair.CleanReturnAsync();

        async Task Ends(string state, Func<EntityUid, bool> act)
        {
            EntityUid harpy = default;
            await server.WaitAssertion(() =>
            {
                harpy = HarpyTestKit.PlaceBody(entMan, layers[0], "MobHarpy", 0, 0);
                server.PlayerMan.SetAttachedEntity(pair.Player!, harpy);
                Entity<WGWindRiderComponent> rider = (harpy, entMan.GetComponent<WGWindRiderComponent>(harpy));
                Assert.That(entMan.System<CEZFlightSystem>().TryActivateFlight(harpy), Is.True);
                Assert.That(riding.TryRide(rider), Is.True, "it can't ride at all");
                Assert.That(act(harpy), Is.True, $"it isn't {state}");
            });
            await pair.RunTicksSync(3);

            await server.WaitAssertion(() =>
            {
                var rider = entMan.GetComponent<WGWindRiderComponent>(harpy);
                Assert.That(rider.Riding, Is.False, $"it rides the wind {state}");
                Assert.That(rider.Drift, Is.EqualTo(Vector2.Zero), $"the wind carries it {state}");
                server.PlayerMan.SetAttachedEntity(pair.Player!, null);
                entMan.DeleteEntity(harpy);
            });
        }
    }

    [Test]
    public async Task EndsWithAHitARoofOrAHardsuit()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var layers = await HarpyTestKit.BuildPlanet(pair);
        var ground = layers[0];
        var riding = entMan.System<WGWindRideSystem>();
        var flight = entMan.System<CEZFlightSystem>();

        await server.WaitAssertion(() =>
        {
            var roofs = entMan.System<SharedRoofSystem>();
            var roof = entMan.EnsureComponent<RoofComponent>(ground);
            var grid = entMan.GetComponent<MapGridComponent>(ground);
            var harpy = HarpyTestKit.PlaceBody(entMan, ground, "MobHarpy", 2, 2);
            server.PlayerMan.SetAttachedEntity(pair.Player!, harpy);
            Entity<WGWindRiderComponent> rider = (harpy, entMan.GetComponent<WGWindRiderComponent>(harpy));
            var flyer = entMan.GetComponent<CEZFlyerComponent>(harpy);
            entMan.System<WolfWeatherSystem>().SetWeather(ground, Sandstorm, null);

            Assert.That(flight.TryActivateFlight(harpy), Is.True);
            roofs.SetRoof((ground, grid, roof), new Vector2i(2, 2), true);
            Assert.That(riding.TryRide(rider), Is.False, "the wind blows indoors");

            roofs.SetRoof((ground, grid, roof), new Vector2i(2, 2), false);
            Assert.That(riding.TryRide(rider), Is.True);
            var hit = new WolfmedBodyHitEvent(1);
            entMan.EventBus.RaiseLocalEvent(harpy, ref hit);
            Assert.That(rider.Comp.Riding, Is.False);
            Assert.That(flyer.Active, Is.False, "a hit didn't end the flight");

            Assert.That(flight.TryActivateFlight(harpy), Is.True);
            var suit = HarpyTestKit.Place(entMan, ground, "ClothingOuterHardsuitEngineering", 2, 2);
            Assert.That(entMan.System<InventorySystem>().TryEquip(harpy, suit, "outerClothing", force: true), Is.True);
            Assert.That(riding.TryRide(rider), Is.False, "the wind holds up a hardsuit");

            // Someone in the air above takes the odds of the storm below: small, but not none.
            var lightning = server.ProtoMan.Index(Thunder).Lightning!;
            Assert.That(WGWindRideSystem.StrikeOdds(lightning), Is.GreaterThan(0f).And.LessThan(0.01f));
            server.PlayerMan.SetAttachedEntity(pair.Player!, null);
        });

        await Teardown(pair, layers);
        await pair.CleanReturnAsync();
    }
}