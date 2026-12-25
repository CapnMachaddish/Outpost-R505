#nullable enable
using Content.Server._WG.RaceSkrell.Mind;
using Content.Server.Body.Components;
using Content.Server.Temperature.Components;
using Content.Shared.Bed.Sleep;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Drugs;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceSkrell;

/// <summary>A Skrell carries half as much water again, loses it slowly, and needs a reserve of it for its powers.</summary>
[TestFixture]
[TestOf(typeof(WGSkrellMindSystem))]
public sealed class DeepWellTest
{
    [Test]
    public async Task TheWellIsDeepAndTheBodyIsNoWeaker()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await SkrellTestKit.Deck(pair);

        await server.WaitAssertion(() =>
        {
            var skrell = SkrellTestKit.PlaceSafe(entMan, map, SkrellTestKit.Skrell, 1, 1);
            var human = SkrellTestKit.PlaceSafe(entMan, map, "MobHuman", 2, 1);

            var thirst = entMan.GetComponent<ThirstComponent>(skrell);
            entMan.System<ThirstSystem>().SetThirst(skrell, thirst, 5000f);
            Assert.That(thirst.CurrentThirst, Is.EqualTo(900f));
            Assert.That(thirst.BaseDecayRate, Is.EqualTo(0.1f).Within(0.001f));
            Assert.That(thirst.ThirstThresholds[ThirstThreshold.Thirsty],
                Is.EqualTo(entMan.GetComponent<WGSkrellMindComponent>(skrell).Reserve),
                "the thirst warning and the end of the powers don't come together");

            var temperature = entMan.GetComponent<TemperatureComponent>(skrell);
            var humanTemperature = entMan.GetComponent<TemperatureComponent>(human);
            Assert.That(temperature.HeatDamage.DamageDict["Heat"], Is.EqualTo(humanTemperature.HeatDamage.DamageDict["Heat"]));

            var regulator = entMan.GetComponent<ThermalRegulatorComponent>(skrell);
            var humanRegulator = entMan.GetComponent<ThermalRegulatorComponent>(human);
            Assert.That(regulator.SweatHeatRegulation, Is.EqualTo(humanRegulator.SweatHeatRegulation));
            Assert.That(regulator.ShiveringHeatRegulation, Is.EqualTo(humanRegulator.ShiveringHeatRegulation));
            Assert.That(regulator.ImplicitHeatRegulation, Is.EqualTo(humanRegulator.ImplicitHeatRegulation));

            var set = server.ResolveDependency<IPrototypeManager>().Index<DamageModifierSetPrototype>("Skrell");
            Assert.That(set.Coefficients["Blunt"], Is.EqualTo(1.1f).Within(0.001f));
            Assert.That(set.Coefficients["Slash"], Is.EqualTo(1.05f).Within(0.001f));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PowersAreRefusedToTheDryTheDruggedAndTheSleeping()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await SkrellTestKit.Deck(pair);

        await server.WaitAssertion(() =>
        {
            var minds = entMan.System<WGSkrellMindSystem>();
            var skrell = SkrellTestKit.PlaceSafe(entMan, map, SkrellTestKit.Skrell, 1, 1);
            foreach (var power in entMan.GetComponent<WGSkrellMindComponent>(skrell).Powers.Keys)
            {
                SkrellTestKit.SetWater(entMan, skrell, 600f);
                Assert.That(minds.CanUse(skrell, power, out _, out var why), Is.True, $"{power}: {why}");

                SkrellTestKit.SetWater(entMan, skrell, 299f);
                Assert.That(minds.CanUse(skrell, power, out _, out _), Is.False, $"{power} works with less than 300 water");
                SkrellTestKit.SetWater(entMan, skrell, 600f);

                entMan.AddComponent<SeeingRainbowsComponent>(skrell);
                Assert.That(minds.CanUse(skrell, power, out _, out _), Is.False, $"{power} works on someone drugged");
                entMan.RemoveComponent<SeeingRainbowsComponent>(skrell);

                entMan.AddComponent<SleepingComponent>(skrell);
                Assert.That(minds.CanUse(skrell, power, out _, out _), Is.False, $"{power} works on a sleeper");
                // Taking the component off would leave the body knocked down: only waking gets it back up.
                Assert.That(entMan.System<SleepingSystem>().TryWaking(skrell), Is.True);
                Assert.That(minds.CanUse(skrell, power, out _, out why), Is.True, $"{power} after waking: {why}");
                SkrellTestKit.Cuff(entMan, map, skrell);
                Assert.That(minds.CanUse(skrell, power, out _, out _), Is.False, $"{power} works in cuffs");
                SkrellTestKit.Uncuff(entMan, skrell);
            }
        });
        await pair.CleanReturnAsync();
    }
}
