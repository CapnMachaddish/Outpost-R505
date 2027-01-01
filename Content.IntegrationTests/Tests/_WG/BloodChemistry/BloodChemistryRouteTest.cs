#nullable enable
using Content.IntegrationTests.Pair;
using Content.Server._WG.BloodChemistry;
using Content.Server.Temperature.Systems;
using Content.Shared.Bed.Sleep;
using Content.Shared.FixedPoint;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.BloodChemistry;

/// <summary>
/// Each natural route adds blood to a drained body that meets its condition, judged against an identical drained body
/// that doesn't. An Avali's route also needs it chilled.
/// </summary>
/// <remarks>
/// Left out: Light and Dark need a lit or daylit map; Hydrated and Rest add nothing Fed and Sleep don't test;
/// Radiation can't be held robustly, as the receiver's value is written only by the radiation system and Wolfmed's
/// marrow factor cuts blood regeneration under a dose (its dose rule is in Content.Tests' WGBloodRouteRadiationTest); a hemophage skips the regeneration step, routes included, but
/// has no hunger for the haemoglobin route and drains its own blood, so a comparison would test the tumor instead.
/// </remarks>
[TestFixture]
[TestOf(typeof(WGBloodChemistrySystem))]
public sealed class BloodChemistryRouteTest
{
    /// <summary>Ten bloodstream updates: a 0.5u route adds about 5u.</summary>
    private const float RunSeconds = 30f;

    /// <summary>Blood a body meeting its route must gain over one that doesn't.</summary>
    private static readonly FixedPoint2 Margin = FixedPoint2.New(2);

    [Test]
    public async Task FedRouteTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await BloodChemistryKit.CreateMap(pair);

        EntityUid fed = default, hungry = default, full = default;
        await server.WaitPost(() =>
        {
            fed = BloodChemistryKit.Subject(entMan, BloodChemistryKit.Human, map);
            BloodChemistryKit.Nourish(entMan, fed, BloodChemistryKit.FullHunger);
            hungry = BloodChemistryKit.Subject(entMan, BloodChemistryKit.Human, map); // Okay, as a mob spawns: short of the route's full stomach
            full = BloodChemistryKit.Subject(entMan, BloodChemistryKit.Human, map, drain: false);
            BloodChemistryKit.Nourish(entMan, full, BloodChemistryKit.FullHunger);
        });

        await server.WaitRunTicks(pair.SecondsToTicks(RunSeconds));

        await server.WaitAssertion(() =>
        {
            var hunger = entMan.System<HungerSystem>();
            var fedBlood = BloodChemistryKit.Blood(entMan, fed);
            var hungryBlood = BloodChemistryKit.Blood(entMan, hungry);
            var fedHunger = hunger.GetHunger(entMan.GetComponent<HungerComponent>(fed));
            var fullHunger = hunger.GetHunger(entMan.GetComponent<HungerComponent>(full));
            Assert.Multiple(() =>
            {
                Assert.That(fedBlood, Is.GreaterThan(hungryBlood + Margin),
                    $"A fed human regenerated no more than a hungry one: {fedBlood} against {hungryBlood}.");
                // Both started at the same hunger and decay alike; only the drained one spends hunger on blood.
                Assert.That(fullHunger - fedHunger, Is.GreaterThan(0.5f),
                    $"The fed route spent no hunger: {fedHunger} against {fullHunger} for a body with full blood.");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DietRouteTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await BloodChemistryKit.CreateMap(pair);

        // 20u lasts the run at the stomach's 0.5u a second; 10u ran out after six of the ten updates.
        EntityUid sugar = default, control = default;
        await server.WaitPost(() =>
        {
            sugar = BloodChemistryKit.Subject(entMan, BloodChemistryKit.Moth, map, reagent: "Sugar", amount: 20);
            control = BloodChemistryKit.Subject(entMan, BloodChemistryKit.Moth, map);
        });

        await server.WaitRunTicks(pair.SecondsToTicks(RunSeconds));

        await server.WaitAssertion(() =>
        {
            var treated = BloodChemistryKit.Blood(entMan, sugar);
            var untreated = BloodChemistryKit.Blood(entMan, control);
            Assert.That(treated, Is.GreaterThan(untreated + Margin),
                $"Sugar in a moth fed no haemolymph route: {treated} against {untreated}.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SleepRouteTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await BloodChemistryKit.CreateMap(pair);
        var sleeping = entMan.System<SleepingSystem>();

        EntityUid asleep = default, awake = default;
        await server.WaitPost(() =>
        {
            asleep = BloodChemistryKit.Subject(entMan, BloodChemistryKit.Human, map, BloodChemistryKit.Haemerythrin);
            awake = BloodChemistryKit.Subject(entMan, BloodChemistryKit.Human, map, BloodChemistryKit.Haemerythrin);
            Assert.That(sleeping.TrySleeping(asleep), Is.True, "The drained human could not fall asleep.");
        });

        // Anything that wakes the sleeper puts it straight back.
        await RunHolding(pair, RunSeconds, () =>
        {
            if (!entMan.HasComponent<SleepingComponent>(asleep))
                sleeping.TrySleeping(asleep);
        });

        await server.WaitAssertion(() =>
        {
            var slept = BloodChemistryKit.Blood(entMan, asleep);
            var woke = BloodChemistryKit.Blood(entMan, awake);
            Assert.Multiple(() =>
            {
                Assert.That(entMan.HasComponent<SleepingComponent>(awake), Is.False, "The control fell asleep.");
                Assert.That(slept, Is.GreaterThan(woke + Margin),
                    $"Sleep fed no haemerythrin route: {slept} against {woke} awake.");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TemperatureRouteTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await BloodChemistryKit.CreateMap(pair);
        var temperature = entMan.System<TemperatureSystem>();

        EntityUid cold = default, warm = default;
        await server.WaitPost(() =>
        {
            cold = BloodChemistryKit.Subject(entMan, BloodChemistryKit.Human, map, BloodChemistryKit.Cryoglobin);
            warm = BloodChemistryKit.Subject(entMan, BloodChemistryKit.Human, map, BloodChemistryKit.Cryoglobin);
        });

        // Below the 280 K bound and clear of the 260 K cold damage; regulation and the air pull it back, so it is reset.
        await RunHolding(pair, RunSeconds, () =>
        {
            temperature.ForceChangeTemperature(cold, 270f);
            temperature.ForceChangeTemperature(warm, 310f);
        });

        await server.WaitAssertion(() =>
        {
            var chilled = BloodChemistryKit.Blood(entMan, cold);
            var normal = BloodChemistryKit.Blood(entMan, warm);
            Assert.That(chilled, Is.GreaterThan(normal + Margin),
                $"Cold fed no cryoglobin route: {chilled} against {normal} at body temperature.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// The ammonoglobin route runs on protein, and for an Avali only while it is chilled to 259 K or below. Protein's own
    /// Food effect restores any body's blood, so the route shows as the chilled pair's gain over the warm pair's.
    /// </summary>
    [Test]
    public async Task AvaliRequirementTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await BloodChemistryKit.CreateMap(pair);
        var temperature = entMan.System<TemperatureSystem>();

        // 20u lasts the run at the stomach's 0.5u a second, so the route holds on every update.
        EntityUid warmProtein = default, warm = default, coldProtein = default, cold = default;
        await server.WaitPost(() =>
        {
            warmProtein = BloodChemistryKit.Subject(entMan, BloodChemistryKit.Avali, map, reagent: "Protein", amount: 20);
            warm = BloodChemistryKit.Subject(entMan, BloodChemistryKit.Avali, map);
            coldProtein = BloodChemistryKit.Subject(entMan, BloodChemistryKit.Avali, map, reagent: "Protein", amount: 20);
            cold = BloodChemistryKit.Subject(entMan, BloodChemistryKit.Avali, map);
        });

        // An Avali rests at 261 K; 265 K keeps it clear of the bound and 250 K well under it, above its 223 K cold damage.
        await RunHolding(pair, RunSeconds, () =>
        {
            temperature.ForceChangeTemperature(warmProtein, 265f);
            temperature.ForceChangeTemperature(warm, 265f);
            temperature.ForceChangeTemperature(coldProtein, 250f);
            temperature.ForceChangeTemperature(cold, 250f);
        });

        await server.WaitAssertion(() =>
        {
            var warmGain = BloodChemistryKit.Blood(entMan, warmProtein) - BloodChemistryKit.Blood(entMan, warm);
            var coldGain = BloodChemistryKit.Blood(entMan, coldProtein) - BloodChemistryKit.Blood(entMan, cold);
            Assert.That(coldGain, Is.GreaterThan(warmGain + Margin),
                $"Protein fed a chilled Avali's route no more than a warm one's: {coldGain} gained chilled, {warmGain} warm.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Runs the server for a time, calling <paramref name="hold"/> every quarter second to keep a condition.</summary>
    private static async Task RunHolding(TestPair pair, float seconds, Action hold)
    {
        const float step = 0.25f;
        var ticks = pair.SecondsToTicks(step);
        for (var elapsed = 0f; elapsed < seconds; elapsed += step)
        {
            await pair.Server.WaitPost(hold);
            await pair.Server.WaitRunTicks(ticks);
        }
    }
}
