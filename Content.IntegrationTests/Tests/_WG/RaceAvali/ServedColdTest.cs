#nullable enable
using System.Collections.Generic;
using Content.IntegrationTests.Tests._WG.GroundCover;
using Content.Server._WG.Cooking;
using Content.Server._WG.RaceAvali.ServedCold;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Components;
using Content.Server.Temperature.Components;
using Content.Shared._WG.Cooking;
using Content.Shared.Nutrition;
using Content.Shared.Stunnable;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.RaceAvali;

/// <summary>A chilled Avali dish holds an Avali under the line its blood recovers at, and only slows anyone else.</summary>
[TestFixture]
[TestOf(typeof(WGServedColdSystem))]
public sealed class ServedColdTest
{
    /// <summary>The bound of the Avali blood's own temperature requirement in chemistries.yml.</summary>
    private const float BloodLine = 259.15f;

    [Test]
    public async Task DishesChillAndWarm()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var cold = entMan.System<WGServedColdSystem>();
        var atmos = entMan.System<AtmosphereSystem>();

        await server.WaitAssertion(() =>
        {
            var dish = entMan.SpawnAttachedTo("WGFoodKiriCurry", map.GridCoords);
            Entity<WGServedColdComponent> ent = (dish, entMan.GetComponent<WGServedColdComponent>(dish));

            cold.Pass(ent, 55f, true);
            Assert.That(cold.IsChilled(ent), Is.False, "chilled before its minute was up");
            cold.Pass(ent, 5f, true);
            Assert.That(cold.IsChilled(ent), Is.True, "a minute in the cold did not chill it");
            cold.Pass(ent, 175f, false);
            Assert.That(cold.IsChilled(ent), Is.True, "lost its chill early");
            cold.Pass(ent, 5f, false);
            Assert.That(cold.IsChilled(ent), Is.False, "kept its chill past three minutes");

            var xform = entMan.GetComponent<TransformComponent>(dish);
            Assert.That(cold.IsInCold(dish, xform), Is.False, "a vacuum chilled it");
            atmos.SetMapAtmosphere(map.MapUid, false, GroundCoverTest.Air(293f));
            Assert.That(cold.IsInCold(dish, xform), Is.False, "a warm room chilled it");
            atmos.SetMapAtmosphere(map.MapUid, false, GroundCoverTest.Air(250f));
            Assert.That(cold.IsInCold(dish, xform), Is.True, "freezing air did not chill it");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AChilledDishCoolsAnAvali()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var cold = entMan.System<WGServedColdSystem>();
        var meals = entMan.System<WGMealSystem>();

        EntityUid avali = default, human = default;
        var normal = 0f;
        await server.WaitAssertion(() =>
        {
            entMan.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, GroundCoverTest.Air(293f));
            avali = entMan.SpawnAttachedTo("MobAvali", map.GridCoords);
            human = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            normal = entMan.GetComponent<ThermalRegulatorComponent>(avali).NormalBodyTemperature;

            // Not chilled: no effect on either.
            Eat(avali, false);
            Eat(human, false);
            Assert.That(entMan.HasComponent<WGChilledComponent>(avali), Is.False, "a warm dish chilled an Avali");
            Assert.That(entMan.HasComponent<SlowedDownComponent>(human), Is.False, "a warm dish gave brain freeze");

            Eat(avali, true);
            Eat(human, true);
            Assert.That(entMan.HasComponent<WGChilledComponent>(avali), Is.True);
            Assert.That(entMan.HasComponent<SlowedDownComponent>(avali), Is.False, "an Avali got brain freeze");
            Assert.That(entMan.HasComponent<WGWellFedComponent>(human), Is.False, "a human got the meal");
            Assert.That(entMan.HasComponent<SlowedDownComponent>(human), Is.True, "no brain freeze");
        });

        await pair.RunSeconds(15);
        for (var i = 0; i < 10; i++)
        {
            await server.WaitAssertion(() =>
                Assert.That(entMan.GetComponent<TemperatureComponent>(avali).CurrentTemperature, Is.InRange(250f, BloodLine),
                    "the meal does not hold an Avali where its blood recovers in a warm room"));
            await pair.RunTicksSync(17);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<SlowedDownComponent>(human), Is.False, "the brain freeze lasted");
            meals.Give(avali, new List<WGMealTrait> { WGMealTrait.Warming }, 1f, 10f, popup: false);
        });
        await pair.RunSeconds(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGChilledComponent>(avali), Is.False, "another meal did not replace the chilled one");
            Assert.That(entMan.GetComponent<ThermalRegulatorComponent>(avali).NormalBodyTemperature, Is.EqualTo(normal));
        });

        await pair.CleanReturnAsync();
        return;

        void Eat(EntityUid eater, bool chilled)
        {
            var dish = entMan.SpawnAttachedTo("WGFoodKiriCurry", map.GridCoords);
            if (chilled)
                cold.Pass((dish, entMan.GetComponent<WGServedColdComponent>(dish)), 60f, true);

            var ev = new AfterFullyEatenEvent(eater);
            entMan.EventBus.RaiseLocalEvent(dish, ref ev);
        }
    }
}
