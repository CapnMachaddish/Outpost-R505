#nullable enable
using System.Linq;
using Content.Server.Kitchen.Components;
using Content.Server.Kitchen.EntitySystems;
using Content.Server.Power.Components;
using Content.Shared._NF.Kitchen.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Kitchen.Components;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Fishing;

/// <summary>The food-o-mat makes a carp recipe from caught fish fillets, and uses them up.</summary>
[TestFixture]
[TestOf(typeof(MicrowaveSystem))]
public sealed class FishFilletRecipeTest
{
    private const string Machine = "KitchenAssembler";
    private const string Fillet = "WGFoodFishFillet";
    private const string Vessel = "Beaker";
    private const string Dish = "FoodMealSashimi";

    [Test]
    public async Task FilletCountsAsCarp()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid machine = default, first = default, second = default;

        int Dishes() => entMan.EntityQuery<MetaDataComponent>().Count(m => m.EntityPrototype?.ID == Dish);

        await server.WaitAssertion(() =>
        {
            machine = entMan.SpawnAttachedTo(Machine, map.GridCoords);
            entMan.System<SharedPowerReceiverSystem>().SetNeedsPower(machine, false);
            var microwave = entMan.GetComponent<MicrowaveComponent>(machine);

            first = entMan.SpawnAttachedTo(Fillet, map.GridCoords);
            second = entMan.SpawnAttachedTo(Fillet, map.GridCoords);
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
            Assert.That(Dishes(), Is.Zero);
            entMan.System<MicrowaveSystem>().TryStartAssembly(machine, microwave, new AssemblerStartCookMessage());
            Assert.That(entMan.HasComponent<ActiveMicrowaveComponent>(machine), Is.True, "The food-o-mat found no recipe for two fillets and salt.");
        });

        await pair.RunSeconds(25);

        await server.WaitAssertion(() =>
        {
            Assert.That(Dishes(), Is.EqualTo(1));
            Assert.That(entMan.Deleted(first) && entMan.Deleted(second), Is.True, "The fillets were not used up.");
        });

        await pair.CleanReturnAsync();
    }
}
