using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.Cooking;
using Content.Shared._WG.Cooking;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Storage.EntitySystems;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Cooking;

/// <summary>Batters of poured ingredients alone, picking a dish on the board, kettle drinks in mixed drinks, and what the mess kit packs.</summary>
[TestFixture]
public sealed class BatterAndMessKitTest
{
    [Test]
    public async Task BatterComesTogetherFromWhatIsPoured()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var containers = entMan.System<SharedContainerSystem>();
            var cooking = entMan.System<WGCookingSystem>();
            var cook = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var board = entMan.SpawnAttachedTo("WGPrepBoard", map.GridCoords);
            var boardEnt = (board, entMan.GetComponent<WGPrepBoardComponent>(board));
            var contents = containers.GetContainer(board, WGPrepBoardComponent.Contents);

            string[] OnBoard() => contents.ContainedEntities
                .Select(e => entMan.GetComponent<MetaDataComponent>(e).EntityPrototype?.ID ?? "?").OrderBy(i => i).ToArray();

            void Lay(string id)
            {
                var item = entMan.SpawnAttachedTo(id, map.GridCoords);
                entMan.EventBus.RaiseLocalEvent(board, new InteractUsingEvent(cook, item, board, map.GridCoords));
                Assert.That(contents.Contains(item), Is.True, $"The board didn't take {id}.");
            }

            // A pancake is flour, milk and egg and nothing solid: a bag, a carton and an egg as they are sold.
            foreach (var id in new[] { "ReagentContainerFlour", "DrinkMilkCarton", "FoodEgg" })
                Lay(id);

            Assert.That(entMan.System<UserInterfaceSystem>().TryGetUiState<WGPrepBoardState>(board, WGPrepBoardUiKey.Key, out var state), Is.True);
            var pancake = state!.Recipes.FirstOrDefault(r => r.Recipe == "RecipePancake");
            Assert.That(pancake, Is.Not.Null, "The board doesn't offer pancakes from what is poured.");
            Assert.That(pancake!.Missing, Is.Empty, $"Pancakes are still missing {string.Join(", ", pancake.Missing)}.");
            Assert.That(pancake.Kitchen, Is.True);

            // With dough on the board too, the plain "put together" would make the bigger recipe; asking for bread makes bread.
            Lay("FoodDough");
            var bread = cooking.Assemble(boardEnt, cook, "RecipeBread", true);
            Assert.That(bread, Is.Not.Null, "Asking for bread made nothing.");
            Assert.That(entMan.GetComponent<WGRawDishComponent>(bread!.Value).Recipe, Is.EqualTo("RecipeBread"));
            containers.Remove(bread.Value, contents);

            // A recipe the board can't make yet is not made by asking for it.
            Assert.That(cooking.Assemble(boardEnt, cook, "RecipeWaffles", true), Is.Null, "Waffles came out without soda water.");

            var batter = cooking.Assemble(boardEnt, cook);
            Assert.That(batter, Is.Not.Null, "Flour, milk and an egg made nothing.");
            Assert.That(entMan.GetComponent<WGRawDishComponent>(batter!.Value).Recipe, Is.EqualTo("RecipePancake"));

            // The egg is used up and leaves its shell; the bag and the carton stay with what is left in them.
            Assert.That(OnBoard(), Is.EqualTo(new[] { "DrinkMilkCarton", "ReagentContainerFlour", "WGRawKitchenDish" }));
            Assert.That(entMan.EntityQuery<MetaDataComponent>().Count(m => m.EntityPrototype?.ID == "Eggshells"), Is.EqualTo(1), "The egg left no shell.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task KettleTeaAndCoffeeMixLikeThePlainKind()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var solutions = entMan.System<SharedSolutionContainerSystem>();
            var mixes = new Dictionary<string, (string Brew, string Other)>
            {
                ["IcedTea"] = ("WGTeaBlack", "Ice"),
                ["IcedGreenTea"] = ("WGTeaGreen", "Ice"),
                ["IcedCoffee"] = ("WGCoffeeFresh", "Ice"),
                ["CafeLatte"] = ("WGCoffeeFresh", "Milk"),
                ["SoyLatte"] = ("WGCoffeeFresh", "MilkSoy"),
            };

            foreach (var (drink, (brew, other)) in mixes)
            {
                var beaker = entMan.SpawnAttachedTo("LargeBeaker", map.GridCoords);
                Assert.That(solutions.TryGetRefillableSolution(beaker, out var soln, out var solution), Is.True);
                solutions.TryAddReagent(soln!.Value, brew, FixedPoint2.New(20));
                solutions.TryAddReagent(soln.Value, other, FixedPoint2.New(20));
                Assert.That(solution!.GetTotalPrototypeQuantity(drink), Is.GreaterThan(FixedPoint2.Zero), $"{brew} and {other} made no {drink}.");
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MessKitPacksCookingGearAndFoodOnly()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var containers = entMan.System<SharedContainerSystem>();
            var storage = entMan.System<SharedStorageSystem>();
            var kit = entMan.SpawnAttachedTo("WGMessKit", map.GridCoords);
            var packed = containers.GetContainer(kit, "storagebase").ContainedEntities
                .Select(e => entMan.GetComponent<MetaDataComponent>(e).EntityPrototype?.ID ?? "?").OrderBy(i => i).ToArray();

            // Everything it is sold with fits, the pot included.
            Assert.That(packed, Is.EqualTo(new[]
            {
                "FoodCondimentPacketPepper", "FoodCondimentPacketPepper", "FoodCondimentPacketSalt", "FoodCondimentPacketSalt",
                "Fork", "KitchenKnife", "Spoon", "WGCampStove", "WGCookBowl", "WGCookPan", "WGCookPot", "WGCuttingBoard",
            }));

            // Unpacked, each piece goes back in, and so do other cookware and food.
            foreach (var item in containers.GetContainer(kit, "storagebase").ContainedEntities.ToList())
            {
                containers.Remove(item, containers.GetContainer(kit, "storagebase"));
                Assert.That(storage.CanInsert(kit, item, out var why), Is.True, $"{entMan.ToPrettyString(item)} doesn't go back in the kit: {why}");
            }

            foreach (var id in new[] { "WGCookCup", "WGCookKettle", "FoodPotato", "FoodBreadPlainSlice", "ReagentContainerFlour", "DrinkWaterBottleFull" })
                Assert.That(storage.CanInsert(kit, entMan.SpawnAttachedTo(id, map.GridCoords), out _), Is.True, $"The kit refuses {id}.");

            // Any eating utensil packs, not only the ones it is sold with.
            foreach (var id in new[] { "ForkPlastic", "SpoonPlastic", "KnifePlastic", "BarSpoon", "ChopSticks" })
                Assert.That(storage.CanInsert(kit, entMan.SpawnAttachedTo(id, map.GridCoords), out _), Is.True, $"The kit refuses {id}.");

            // It is no spare bag: tools, weapons and valuables stay out, and so does a blade that only counts as a utensil.
            foreach (var id in new[] { "Crowbar", "Flash", "PowerCellSmall", "Multitool", "Wrench", "CombatKnife", "SurvivalKnife", "Scalpel" })
                Assert.That(storage.CanInsert(kit, entMan.SpawnAttachedTo(id, map.GridCoords), out _), Is.False, $"The kit takes {id}.");
        });

        await pair.CleanReturnAsync();
    }
}
