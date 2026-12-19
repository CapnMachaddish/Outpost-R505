#nullable enable
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures;
using Content.Server.Botany;
using Content.Server.Construction.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Kitchen;
using Content.Shared.VendingMachines;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.AvaliCuisine;

/// <summary>The pantry vendor's stock and the chains that lead to it all resolve.</summary>
[TestFixture]
[TestOf(typeof(VendingMachineInventoryPrototype))]
public sealed class WGAvaliCuisineTest : GameTest
{
    private static readonly (string Glass, string Reagent)[] Drinks =
    {
        ("WGDrinkGlassShakiri", "WGShakiri"),
        ("WGDrinkGlassShakiriSpritz", "WGShakiriSpritz"),
        ("WGDrinkGlassCrimsonHurricane", "WGCrimsonHurricane"),
        ("WGDrinkGlassShakiriRogers", "WGShakiriRogers"),
    };

    [Test]
    public async Task PantryStockAndProductionChainsTest()
    {
        await Server.WaitIdleAsync();
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            Assert.That(SProtoMan.TryIndex("WGAvaliPantryInventory", out VendingMachineInventoryPrototype? inventory),
                "the pantry inventory loads");
            foreach (var (id, count) in inventory!.StartingInventory)
            {
                Assert.That(count, Is.GreaterThan(0u), $"{id} has stock");
                Assert.That(SProtoMan.HasIndex<EntityPrototype>(id), $"{id} is a real prototype");
            }

            foreach (var seedId in new[] { "WGKiri", "WGMuli", "WGNakati", "WGPiru" })
            {
                Assert.That(SProtoMan.TryIndex(seedId, out SeedPrototype? seed), seedId);
                Assert.That(seed!.ProductPrototypes, Is.Not.Empty, $"{seedId} has produce");
                foreach (var product in seed.ProductPrototypes)
                    Assert.That(SProtoMan.HasIndex<EntityPrototype>(product), $"{product} is a real prototype");
            }

            foreach (var stock in inventory.StartingInventory.Keys)
            {
                var spawned = SEntMan.SpawnAttachedTo(stock, map.GridCoords);
                Assert.That(SEntMan.EntityExists(spawned), $"{stock} spawns");
            }

            var vendor = SEntMan.SpawnAttachedTo("WGVendingMachineAvaliPantry", map.GridCoords);
            Assert.That(SEntMan.GetComponent<VendingMachineComponent>(vendor).Inventory, Is.Not.Empty,
                "the vendor fills its shelves");
            Assert.That(SEntMan.EntityExists(SEntMan.SpawnAttachedTo("WGVendingMachineAvaliPantryFlatpack", map.GridCoords)),
                "the vendor flatpack spawns");

            var flatDough = SEntMan.SpawnAttachedTo("WGFoodFlatPiruDough", map.GridCoords);
            var construction = SEntMan.GetComponent<ConstructionComponent>(flatDough);
            Assert.Multiple(() =>
            {
                Assert.That(construction.Graph, Is.EqualTo("WGPiruDough"));
                Assert.That(construction.Node, Is.EqualTo("flattened"));
            });

            var recipes = SProtoMan.EnumeratePrototypes<FoodRecipePrototype>()
                .Where(recipe => recipe.Group == "Avali")
                .ToList();
            Assert.That(recipes, Is.Not.Empty, "the oven and food-o-mat recipes load");
            foreach (var recipe in recipes)
            {
                Assert.That(SProtoMan.HasIndex<EntityPrototype>(recipe.Result), $"{recipe.ID} makes {recipe.Result}");
                foreach (var (id, _) in recipe.IngredientsSolids)
                    Assert.That(SProtoMan.HasIndex<EntityPrototype>(id), $"{recipe.ID} takes {id}");
                foreach (var (id, _) in recipe.IngredientsReagents)
                    Assert.That(SProtoMan.HasIndex<ReagentPrototype>(id), $"{recipe.ID} takes {id}");
            }
        });

        var solutions = SEntMan.System<SharedSolutionContainerSystem>();
        foreach (var (glass, reagent) in Drinks)
        {
            await Server.WaitAssertion(() =>
            {
                var drink = SEntMan.SpawnAttachedTo(glass, map.GridCoords);
                Assert.That(solutions.TryGetSolution(drink, "drink", out _, out var solution), glass);
                Assert.That(solution!.Contents.Any(quantity => quantity.Reagent.Prototype == reagent),
                    $"{glass} holds {reagent}");
            });
        }
    }
}
