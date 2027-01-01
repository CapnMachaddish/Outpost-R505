using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Cooking;

/// <summary>Pouring from a kettle in hand that still has coffee grounds or tea powder in it.</summary>
[TestFixture]
public sealed class KettlePourTest
{
    private const string Coffee = "WGCoffeeFresh";
    private const string Grounds = "CoffeeGrounds";
    private const string Water = "Water";

    [Test]
    public async Task ARefilledKettleOfGroundsPoursAndBrewsAgain()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var solutions = entMan.System<SharedSolutionContainerSystem>();
        var map = await WolfmedGameTest.CreateTestMap(pair);

        EntityUid cook = default, hearth = default, kettle = default;

        FixedPoint2 Holds(EntityUid vessel, string reagent)
        {
            Assert.That(solutions.TryGetDrainableSolution(vessel, out _, out var solution), Is.True, "The vessel holds no liquid.");
            return solution!.GetTotalPrototypeQuantity(reagent);
        }

        void Add(string reagent, int amount)
        {
            Assert.That(solutions.TryGetDrainableSolution(kettle, out var soln, out _), Is.True, "The kettle has no solution.");
            Assert.That(solutions.TryAddReagent(soln!.Value, reagent, FixedPoint2.New(amount)), Is.True, $"The kettle had no room for {reagent}.");
        }

        void PutOnHob()
        {
            var ev = new InteractUsingEvent(cook, kettle, hearth, map.GridCoords);
            entMan.EventBus.RaiseLocalEvent(hearth, ev);
            Assert.That(ev.Handled, Is.True, "The kettle didn't go on the hob.");
        }

        async Task BoilUntilNoWater()
        {
            var left = FixedPoint2.New(1);
            for (var second = 0; second < 90 && left > FixedPoint2.Zero; second++)
            {
                await pair.RunTicksSync(pair.SecondsToTicks(1));
                await server.WaitPost(() => left = Holds(kettle, Water));
            }
        }

        await server.WaitAssertion(() =>
        {
            cook = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            hearth = entMan.SpawnAttachedTo("KitchenElectricRange", map.GridCoords);
            entMan.System<SharedPowerReceiverSystem>().SetNeedsPower(hearth, false);
            kettle = entMan.SpawnAttachedTo("WGCookKettle", map.GridCoords);

            // 40u of water takes 10u of grounds; the other 20u are left over.
            Add(Water, 40);
            Add(Grounds, 30);
            PutOnHob();
        });

        await BoilUntilNoWater();
        await server.WaitAssertion(() =>
        {
            Assert.That(Holds(kettle, Coffee), Is.EqualTo(FixedPoint2.New(40)), "The first batch didn't brew.");
            Assert.That(Holds(kettle, Grounds), Is.EqualTo(FixedPoint2.New(20)), "The spare grounds didn't stay in the kettle.");

            // Taken off the hob, refilled and poured by hand into a jug.
            entMan.System<SharedTransformSystem>().AttachToGridOrMap(kettle);
            Add(Water, 40);
            var jug = entMan.SpawnAttachedTo("Jug", map.GridCoords);
            entMan.System<SharedInteractionSystem>().InteractDoAfter(cook, kettle, jug, map.GridCoords, canReach: true);
            Assert.That(Holds(jug, Coffee) + Holds(jug, Water), Is.EqualTo(FixedPoint2.New(5)), "A refilled kettle with grounds in it didn't pour.");
            Assert.That(Holds(jug, Grounds), Is.EqualTo(FixedPoint2.Zero), "Grounds still to steep went out with the pour.");
            Assert.That(Holds(kettle, Grounds), Is.EqualTo(FixedPoint2.New(20)), "The kettle didn't keep its grounds.");
            PutOnHob();
        });

        await BoilUntilNoWater();
        await server.WaitAssertion(() =>
        {
            Assert.That(Holds(kettle, Water), Is.EqualTo(FixedPoint2.Zero), "The second batch didn't brew.");
            Assert.That(Holds(kettle, Coffee), Is.EqualTo(FixedPoint2.New(75)), "The second batch came out short.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A trace of water too small to steep anything doesn't hold spent powder in the kettle.</summary>
    [Test]
    public async Task ATraceOfWaterHoldsNothingBack()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var solutions = entMan.System<SharedSolutionContainerSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var user = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var kettle = entMan.SpawnAttachedTo("WGCookKettle", map.GridCoords);
            var jug = entMan.SpawnAttachedTo("Jug", map.GridCoords);
            Assert.That(solutions.TryGetDrainableSolution(kettle, out var soln, out _), Is.True, "The kettle has no solution.");
            solutions.TryAddReagent(soln!.Value, "TeaPowder", FixedPoint2.New(10));
            solutions.TryAddReagent(soln.Value, Water, FixedPoint2.New(0.01f));

            entMan.System<SharedInteractionSystem>().InteractDoAfter(user, kettle, jug, map.GridCoords, canReach: true);
            Assert.That(solutions.TryGetDrainableSolution(jug, out _, out var poured), Is.True, "The jug has no solution.");
            Assert.That(poured!.Volume, Is.EqualTo(FixedPoint2.New(5)), "A trace of water kept spent powder in the kettle.");
        });

        await pair.CleanReturnAsync();
    }
}
