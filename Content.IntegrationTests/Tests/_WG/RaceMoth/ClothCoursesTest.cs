#nullable enable
using System.Linq;
using Content.IntegrationTests.Tests._WG.Cooking;
using Content.Server._WG.Cooking;
using Content.Server._WG.RaceMoth;
using Content.Server.EntityEffects.EffectConditions;
using Content.Server.EntityEffects.Effects;
using Content.Server.Nutrition.Components;
using Content.Server.Nutrition.EntitySystems;
using Content.Shared._WG.Cooking;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Interaction;
using Content.Shared.Nutrition;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.RaceMoth;

/// <summary>
/// A hearth cooks plain clothes into a dish that does what the garment did, for moths alone. It refuses armor, sealed
/// suits and anything with something in it, and nothing in a pocket ever burns.
/// </summary>
[TestFixture]
[TestOf(typeof(WGClothCourseSystem))]
public sealed class ClothCoursesTest
{
    private const string Coat = "ClothingOuterWinterCoat";
    private const string HoodedCoat = "ClothingOuterWinterCargo";
    private const string Uniform = "ClothingUniformJumpsuitColorGrey";
    private const string Shirt = "ClothingUniformJumpsuitHawaiBlue";

    [Test]
    public async Task TheGarmentDecidesTheDish()
    {
        await using var pair = await PoolManager.GetServerClient();
        var entMan = pair.Server.EntMan;
        var map = await pair.CreateTestMap();
        var cloth = entMan.System<WGClothCourseSystem>();

        await pair.Server.WaitAssertion(() =>
        {
            string? Dish(string garment) => cloth.CourseFor(entMan.SpawnAttachedTo(garment, map.GridCoords))?.Dish.Id;

            Assert.Multiple(() =>
            {
                Assert.That(Dish(Coat), Is.EqualTo("WGFoodCoatRoast"));
                Assert.That(Dish(HoodedCoat), Is.EqualTo("WGFoodCoatRoast"), "a coat's own hood counted as something in it");
                Assert.That(Dish(Shirt), Is.EqualTo("WGFoodShirtsleeveSalad"));
                Assert.That(Dish("WGClothingUniformMoyoColdSuit"), Is.EqualTo("WGFoodShirtsleeveSalad"));
                Assert.That(Dish(Uniform), Is.EqualTo("WGFoodWorkwearStew"));

                Assert.That(Dish("ClothingOuterHardsuitBasic"), Is.Null, "cooked a hardsuit");
                Assert.That(Dish("ClothingNeckCloakCap"), Is.Null, "cooked the captain's cloak");
                Assert.That(Dish("FoodMothCottonSoup"), Is.Null, "took a dish for a garment");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CooksPlainClothesAndNothingInTheirPockets()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var containers = entMan.System<SharedContainerSystem>();
        var map = await pair.CreateTestMap();
        EntityUid hearth = default, cook = default, coat = default, coin = default;

        bool PutIn(EntityUid garment)
        {
            var ev = new InteractUsingEvent(cook, garment, hearth, entMan.GetComponent<TransformComponent>(hearth).Coordinates);
            entMan.EventBus.RaiseLocalEvent(hearth, ev);
            Assert.That(ev.Handled, Is.True, "The hearth ignored a garment.");
            return Oven().ContainedEntities.Contains(garment);
        }

        BaseContainer Oven() => containers.GetContainer(hearth, WGHearthComponent.Oven);

        string[] Baked() => Oven().ContainedEntities
            .Select(uid => entMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID ?? "?")
            .OrderBy(id => id)
            .ToArray();

        await server.WaitAssertion(() =>
        {
            cook = entMan.SpawnAttachedTo("WGCookBowl", map.GridCoords);
            hearth = entMan.SpawnAttachedTo("WGHearthStove", map.GridCoords);
            WGHearthFire.Light(entMan, hearth);

            // A coat with something in its pocket is refused, by hand and by anything else that fills an oven.
            coat = entMan.SpawnAttachedTo(Coat, map.GridCoords);
            coin = entMan.SpawnAttachedTo("FoodEgg", map.GridCoords);
            Assert.That(containers.Insert(coin, containers.GetContainer(coat, "storagebase")), Is.True, "Precondition: nothing in the pocket.");
            Assert.That(PutIn(coat), Is.False, "a coat with something in it went on the fire");
            Assert.That(containers.Insert(coat, Oven()), Is.False, "an arm can bake a coat with something in it");

            containers.Remove(coin, containers.GetContainer(coat, "storagebase"));
            Assert.That(PutIn(coat), Is.True, "an empty coat was refused");
            Assert.That(PutIn(entMan.SpawnAttachedTo(Uniform, map.GridCoords)), Is.True, "a uniform was refused");

            // Something slipped into the pocket while it cooks stops the cooking.
            Assert.That(containers.Insert(coin, containers.GetContainer(coat, "storagebase"), force: true), Is.True);
        });

        await pair.RunTicksSync(pair.SecondsToTicks(30));
        await server.WaitAssertion(() =>
            Assert.That(Baked(), Is.EqualTo(new[] { Coat, Uniform }.OrderBy(id => id)), "clothes cooked in half a minute"));

        await pair.RunTicksSync(pair.SecondsToTicks(14));
        await server.WaitAssertion(() =>
        {
            Assert.That(Baked(), Is.EqualTo(new[] { Coat, "WGFoodWorkwearStew" }.OrderBy(id => id)), "the uniform didn't cook, or the coat did");
            Assert.That(entMan.Deleted(coin), Is.False, "the fire ate what was in the coat");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NothingInAPocketIsLost()
    {
        await using var pair = await PoolManager.GetServerClient();
        var entMan = pair.Server.EntMan;
        var containers = entMan.System<SharedContainerSystem>();
        var map = await pair.CreateTestMap();

        await pair.Server.WaitAssertion(() =>
        {
            EntityUid Filled(string id, string slot)
            {
                var garment = entMan.SpawnAttachedTo(id, map.GridCoords);
                var egg = entMan.SpawnAttachedTo("FoodEgg", map.GridCoords);
                Assert.That(containers.Insert(egg, containers.GetContainer(garment, slot), force: true), Is.True, $"Precondition: {id} holds nothing.");
                return garment;
            }

            // A trench coat isn't tagged as cloth, but an oven takes it all the same.
            var cloth = entMan.System<WGClothCourseSystem>();
            Assert.Multiple(() =>
            {
                Assert.That(cloth.Refusal(Filled(HoodedCoat, "storagebase")), Is.EqualTo("wg-cloth-course-full"));
                Assert.That(cloth.Refusal(Filled("ClothingOuterCoatTrench", "storagebase")), Is.EqualTo("wg-cloth-course-full"));
                Assert.That(cloth.Refusal(Filled("ClothingShoesBootsJack", "item")), Is.EqualTo("wg-cloth-course-full"));
            });

            // Nor does a moth swallow what is in a pocket.
            var food = entMan.System<FoodSystem>();
            var moth = entMan.SpawnAttachedTo("MobMoth", map.GridCoords);
            var full = Filled(HoodedCoat, "storagebase");
            var empty = entMan.SpawnAttachedTo(HoodedCoat, map.GridCoords);
            Assert.That(food.TryFeed(moth, moth, full, entMan.GetComponent<FoodComponent>(full)).Success, Is.False, "ate a coat with something in it");
            Assert.That(food.TryFeed(moth, moth, empty, entMan.GetComponent<FoodComponent>(empty)).Success, Is.True, "refused an empty coat");
        });

        await pair.CleanReturnAsync();
    }

    [TestCase("WGFoodCoatRoast")]
    [TestCase("WGFoodShirtsleeveSalad")]
    [TestCase("WGFoodWorkwearStew")]
    public async Task WhatIsInADishFeedsMothsAlone(string id)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var dish = entMan.SpawnAttachedTo(id, map.GridCoords);
            Assert.That(entMan.System<SharedSolutionContainerSystem>().TryGetSolution(dish, "food", out _, out var held), Is.True);
            Assert.That(held!.Contents, Has.Count.EqualTo(1));

            var reagent = server.ProtoMan.Index<ReagentPrototype>(held.Contents[0].Reagent.Prototype);
            var effects = reagent.Metabolisms!.SelectMany(group => group.Value.Effects).ToArray();
            Assert.That(effects, Has.Length.EqualTo(1));
            Assert.That(effects[0], Is.InstanceOf<SatiateHunger>());
            Assert.That(effects[0].Conditions, Has.Length.EqualTo(1));
            Assert.That(effects[0].Conditions![0], Is.InstanceOf<OrganType>());
            Assert.That(((OrganType) effects[0].Conditions![0]).Type, Is.EqualTo("Moth"));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OnlyAMothGetsAnythingOutOfIt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var entMan = pair.Server.EntMan;
        var map = await pair.CreateTestMap();

        await pair.Server.WaitAssertion(() =>
        {
            void Finish(EntityUid eater, string dish)
            {
                var ev = new AfterFullyEatenEvent(eater);
                entMan.EventBus.RaiseLocalEvent(entMan.SpawnAttachedTo(dish, map.GridCoords), ref ev);
            }

            var moth = entMan.SpawnAttachedTo("MobMoth", map.GridCoords);
            var human = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            Finish(moth, "WGFoodCoatRoast");
            Finish(human, "WGFoodCoatRoast");
            Assert.That(entMan.GetComponent<WGWellFedComponent>(moth).Traits, Is.EqualTo(new[] { WGMealTrait.Warming }));
            Assert.That(entMan.HasComponent<WGWellFedComponent>(human), Is.False, "a human got a moth's meal");
            Assert.That(entMan.HasComponent<WGComfortComponent>(human), Is.False, "fluff was a comfort to a human");

            // The dish takes the one meal slot, and any other meal takes it back.
            Finish(moth, "WGFoodWorkwearStew");
            Assert.That(entMan.GetComponent<WGWellFedComponent>(moth).Traits, Is.EqualTo(new[] { WGMealTrait.Hearty }));
        });

        await pair.CleanReturnAsync();
    }
}
