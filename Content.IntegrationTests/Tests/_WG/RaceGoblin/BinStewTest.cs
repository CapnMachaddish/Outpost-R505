#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.Cooking;
using Content.Server.Cargo.Systems;
using Content.Server.Nutrition.EntitySystems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceGoblin;

/// <summary>Five clean pieces of rubbish boil into goblin stew, and nothing that was in them comes along.</summary>
[TestFixture]
[TestOf(typeof(WGCookingSystem))]
public sealed class BinStewTest
{
    private const string Stew = "WGSoupBinStew";

    [Test]
    public async Task BoilsFiveCleanPieces()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await GoblinTestKit.Deck(pair);
        var solutions = server.System<SharedSolutionContainerSystem>();

        EntityUid cook = default, hearth = default, pot = default;
        await server.WaitAssertion(() =>
        {
            cook = GoblinTestKit.PlaceBody(entMan, map, GoblinTestKit.Goblin, 1, 1);
            hearth = GoblinTestKit.Place(entMan, map, "KitchenElectricRange", 2, 1);
            server.System<SharedPowerReceiverSystem>().SetNeedsPower(hearth, false);
            pot = GoblinTestKit.Place(entMan, map, "WGCookPot", 1, 1);
            Assert.That(solutions.TryGetSolution(pot, "pot", out var water), Is.True);
            solutions.TryAddReagent(water!.Value, "Water", FixedPoint2.New(200));
            Assert.That(Use(pot), Is.True);
        });
        await pair.RunSeconds(25);

        await server.WaitAssertion(() =>
        {
            var jobs = entMan.GetComponent<WGPotComponent>(pot).Jobs;

            var dosed = GoblinTestKit.Place(entMan, map, GoblinTestKit.Rubbish, 1, 1);
            Assert.That(solutions.TryGetSolution(dosed, "food", out var food), Is.True);
            solutions.TryAddReagent(food!.Value, "Amatoxin", FixedPoint2.New(2));
            Assert.That(Use(dosed), Is.True, "the cook isn't told why");
            Assert.That(jobs, Is.Empty, "poisoned rubbish went into the pot");

            // Tagged as trash, and still good for something else.
            foreach (var kept in new[] { "Matchstick", "CrayonRed", "LeftArmHuman" })
            {
                Use(GoblinTestKit.Place(entMan, map, kept, 1, 1));
                Assert.That(jobs, Is.Empty, $"{kept} went into the pot");
            }

            for (var i = 0; i < 5; i++)
            {
                Assert.That(Use(GoblinTestKit.Place(entMan, map, i % 2 == 0 ? GoblinTestKit.Rubbish : "FoodTinBeansTrash", 1, 1)), Is.True);
            }

            Assert.That(jobs.Select(job => job.Recipe), Is.EqualTo(new[] { "WGStewBinStew" }));
        });
        await pair.RunSeconds(70);

        await server.WaitAssertion(() =>
        {
            Assert.That(solutions.TryGetSolution(pot, "pot", out _, out var made), Is.True);
            Assert.That(made!.GetTotalPrototypeQuantity(Stew), Is.EqualTo(FixedPoint2.New(150)));
            Assert.That(made.Contents.Select(reagent => reagent.Reagent.Prototype), Is.EquivalentTo(new[] { Stew, "Water" }),
                "something from the rubbish is in the stew");
        });

        await pair.CleanReturnAsync();

        bool Use(EntityUid used)
        {
            var ev = new InteractUsingEvent(cook, used, hearth, entMan.GetComponent<TransformComponent>(hearth).Coordinates);
            entMan.EventBus.RaiseLocalEvent(hearth, ev);
            return ev.Handled;
        }
    }

    [Test]
    public async Task SaysWhatItIsAndSellsForNothing()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await GoblinTestKit.Deck(pair);

        await server.WaitAssertion(() =>
        {
            var stew = server.ResolveDependency<IPrototypeManager>().Index<ReagentPrototype>(Stew);
            Assert.That(stew.Recognizable, Is.True, "a look doesn't tell what it is");

            var pricing = server.System<PricingSystem>();
            var bowl = GoblinTestKit.Place(entMan, map, "WGCookBowl", 1, 1);
            var empty = pricing.GetPrice(bowl);
            var solutions = server.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetRefillableSolution(bowl, out var inside, out _), Is.True);
            Assert.That(solutions.TryAddReagent(inside!.Value, Stew, FixedPoint2.New(20)), Is.True);
            Assert.That(pricing.GetPrice(bowl), Is.EqualTo(empty).Within(0.001));

            // Every mouthful tastes of something, and not always of the same thing.
            var goblin = GoblinTestKit.PlaceBody(entMan, map, GoblinTestKit.Goblin, 1, 1);
            var tastes = new HashSet<string>();
            for (var i = 0; i < 60; i++)
            {
                tastes.Add(server.System<FlavorProfileSystem>().GetLocalizedFlavorsMessage(goblin, new Solution(Stew, FixedPoint2.New(5))));
            }

            Assert.That(tastes, Has.Count.GreaterThan(3));
        });

        await pair.CleanReturnAsync();
    }
}
