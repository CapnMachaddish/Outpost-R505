#nullable enable
using System.Linq;
using Content.Server._WG.Cooking;
using Content.Server.Kitchen.Components;
using Content.Server.Kitchen.EntitySystems;
using Content.Server.Power.Components;
using Content.Shared._NF.Kitchen.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Kitchen.Components;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Fishing;

/// <summary>
/// The kitchen makes a carp recipe from caught fish fillets and uses them up. Only a dish with real carp in it carries
/// carp's toxin.
/// </summary>
[TestFixture]
[TestOf(typeof(MicrowaveSystem))]
public sealed class FishFilletRecipeTest
{
    private const string Machine = "KitchenAssembler";
    private const string Fillet = "WGFoodFishFillet";
    private const string Carp = "FoodMeatFish";
    private const string Vessel = "Beaker";
    private const string Dish = "FoodMealSashimi";

    [TestCase(Fillet, Fillet, 0)]
    [TestCase(Carp, Carp, 15)]
    [TestCase(Fillet, Carp, 15)]
    public async Task FoodOMatMakesSashimi(string one, string other, int toxin)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid machine = default, first = default, second = default;

        await server.WaitAssertion(() =>
        {
            machine = entMan.SpawnAttachedTo(Machine, map.GridCoords);
            entMan.System<SharedPowerReceiverSystem>().SetNeedsPower(machine, false);
            var microwave = entMan.GetComponent<MicrowaveComponent>(machine);

            first = entMan.SpawnAttachedTo(one, map.GridCoords);
            second = entMan.SpawnAttachedTo(other, map.GridCoords);
            var salt = entMan.SpawnAttachedTo(Vessel, map.GridCoords);
            var solutions = entMan.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetRefillableSolution(salt, out var soln, out _), Is.True);
            Assert.That(solutions.TryAddReagent(soln!.Value, "TableSalt", FixedPoint2.New(1)), Is.True);

            var containers = entMan.System<SharedContainerSystem>();
            foreach (var item in new[] { first, second, salt })
                Assert.That(containers.Insert(item, microwave.Storage), Is.True);
        });

        // A machine that needs no power still only turns on at the next power update, and those come at intervals.
        await PoolManager.WaitUntil(server, () => entMan.GetComponent<ApcPowerReceiverComponent>(machine).Powered, maxTicks: 300);

        await server.WaitAssertion(() =>
        {
            var microwave = entMan.GetComponent<MicrowaveComponent>(machine);
            Assert.That(entMan.GetComponent<ApcPowerReceiverComponent>(machine).Powered, Is.True, "The food-o-mat never turned on.");
            Assert.That(Made(entMan, map.MapId, Dish), Is.Empty);
            entMan.System<MicrowaveSystem>().TryStartAssembly(machine, microwave, new AssemblerStartCookMessage());
            Assert.That(entMan.HasComponent<ActiveMicrowaveComponent>(machine), Is.True, "The food-o-mat found no recipe for two fillets and salt.");
        });

        await pair.RunSeconds(25);

        await server.WaitAssertion(() =>
        {
            var dishes = Made(entMan, map.MapId, Dish);
            Assert.That(dishes, Has.Length.EqualTo(1));
            Assert.That(entMan.Deleted(first) && entMan.Deleted(second), Is.True, "The fillets were not used up.");
            Assert.That(Toxin(entMan, dishes[0]), Is.EqualTo(FixedPoint2.New(toxin)));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The prep board puts sashimi together ready, and Cuban carp unbaked for the oven.</summary>
    [TestCase(Fillet, 0, 0)]
    [TestCase(Carp, 15, 3)]
    public async Task BoardAndOvenDishes(string fish, int sashimi, int cuban)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid hearth = default;

        await server.WaitAssertion(() =>
        {
            var cook = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            hearth = entMan.SpawnAttachedTo("KitchenElectricRange", map.GridCoords);
            entMan.System<SharedPowerReceiverSystem>().SetNeedsPower(hearth, false);
            var cooking = entMan.System<WGCookingSystem>();
            var containers = entMan.System<SharedContainerSystem>();
            var solutions = entMan.System<SharedSolutionContainerSystem>();

            EntityUid Assemble(string recipe, string? salted, params string[] solids)
            {
                var board = entMan.SpawnAttachedTo("WGPrepBoard", map.GridCoords);
                var items = solids.Select(id => entMan.SpawnAttachedTo(id, map.GridCoords)).ToList();
                if (salted != null)
                {
                    var salt = entMan.SpawnAttachedTo(salted, map.GridCoords);
                    Assert.That(solutions.TryGetRefillableSolution(salt, out var soln, out _), Is.True);
                    Assert.That(solutions.TryAddReagent(soln!.Value, "TableSalt", FixedPoint2.New(1)), Is.True);
                    items.Add(salt);
                }

                foreach (var item in items)
                    entMan.EventBus.RaiseLocalEvent(board, new InteractUsingEvent(cook, item, board, map.GridCoords));

                var made = cooking.Assemble((board, entMan.GetComponent<WGPrepBoardComponent>(board)), cook, recipe, true);
                Assert.That(made, Is.Not.Null, $"{recipe} didn't come together.");
                containers.Remove(made!.Value, containers.GetContainer(board, WGPrepBoardComponent.Contents));
                return made.Value;
            }

            Assert.That(Toxin(entMan, Assemble("RecipeSashimi", Vessel, fish, fish)), Is.EqualTo(FixedPoint2.New(sashimi)));

            var raw = Assemble("RecipeCubanCarp", null,
                "FoodDough", "FoodCheeseSlice", "FoodCheeseSlice", "FoodChiliPepper", fish, fish);
            entMan.EventBus.RaiseLocalEvent(hearth, new InteractUsingEvent(cook, raw, hearth, map.GridCoords));
            Assert.That(containers.GetContainer(hearth, WGHearthComponent.Oven).Contains(raw), Is.True, "The oven didn't take it.");
        });

        // It bakes in 45 seconds and would burn a minute after that.
        await pair.RunSeconds(60);

        await server.WaitAssertion(() =>
        {
            var dishes = Made(entMan, map.MapId, "FoodMealCubancarp");
            Assert.That(dishes, Has.Length.EqualTo(1), "The Cuban carp never baked.");
            Assert.That(Toxin(entMan, dishes[0]), Is.EqualTo(FixedPoint2.New(cuban)));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The dishes on the test's own map: the server can still hold some from an earlier test.</summary>
    private static EntityUid[] Made(IEntityManager entMan, MapId map, string prototype)
    {
        var made = new System.Collections.Generic.List<EntityUid>();
        var query = entMan.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var meta, out var xform))
        {
            if (xform.MapID == map && meta.EntityPrototype?.ID == prototype)
                made.Add(uid);
        }

        return made.ToArray();
    }

    private static FixedPoint2 Toxin(IEntityManager entMan, EntityUid dish)
    {
        var total = FixedPoint2.Zero;
        foreach (var (_, soln) in entMan.System<SharedSolutionContainerSystem>().EnumerateSolutions(dish))
        {
            total += soln.Comp.Solution.GetTotalPrototypeQuantity("CarpoToxin");
        }

        return total;
    }
}
