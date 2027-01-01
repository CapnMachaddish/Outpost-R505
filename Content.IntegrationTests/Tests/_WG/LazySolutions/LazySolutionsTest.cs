#nullable enable
using System.IO;
using System.Linq;
using Content.Server._WG.LazySolutions;
using Content.Server._WG.WolfChem.Narcotics;
using Content.Server.Body.Systems;
using Content.Server.Cargo.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Tag;
using Robust.Shared.Containers;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.LazySolutions;

/// <summary>What is in food, organs and materials stays data until something asks for it, and is then as it always was.</summary>
[TestFixture]
[TestOf(typeof(WGLazySolutionsCVars))]
public sealed class LazySolutionsTest
{
    private static readonly string[] Waiting = { "SheetSteel1", "FoodApple", "FoodBreadPlain", "OrganHumanHeart", "CableApcStack1", "PowerCellSmall", "Cigarette" };

    [Test]
    public async Task SolutionsWaitUntilAskedFor()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var solutions = server.System<SharedSolutionContainerSystem>();
        var pricing = server.System<PricingSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            foreach (var id in Waiting)
            {
                server.CfgMan.SetCVar(WGLazySolutionsCVars.Enabled, false);
                var made = entMan.SpawnAttachedTo(id, map.GridCoords);
                server.CfgMan.SetCVar(WGLazySolutionsCVars.Enabled, true);
                var lazy = entMan.SpawnAttachedTo(id, map.GridCoords);

                var comp = entMan.GetComponent<SolutionContainerManagerComponent>(lazy);
                Assert.That(Made(entMan, lazy), Is.Zero, $"{id} made a solution nobody asked for");
                Assert.That(comp.Solutions, Is.Not.Null.And.Not.Empty, $"{id} lost its solutions");
                Assert.That(entMan.HasComponent<ContainerManagerComponent>(lazy), Is.True, $"{id} has no containers to walk, as it had before");

                Assert.That(pricing.GetPrice(lazy), Is.EqualTo(pricing.GetPrice(made)).Within(0.001), $"{id} is priced differently");
                Assert.That(Made(entMan, lazy), Is.Zero, $"pricing {id} made its solutions");

                foreach (var name in comp.Solutions!.Keys.ToArray())
                {
                    Assert.That(solutions.TryGetSolution(made, name, out _, out var expected), $"{id} has no {name} made the old way");
                    Assert.That(solutions.TryGetSolution(lazy, name, out var entity, out var actual), $"{id} gives no {name} when asked");
                    Assert.That(Reagents(actual!), Is.EquivalentTo(Reagents(expected!)), $"{id}'s {name} holds something else");
                    Assert.That(actual!.MaxVolume, Is.EqualTo(expected!.MaxVolume), $"{id}'s {name} has another size");
                    Assert.That(solutions.TryGetSolution(lazy, name, out var again), Is.True);
                    Assert.That(again!.Value.Owner, Is.EqualTo(entity!.Value.Owner), $"{id}'s {name} was made twice");
                }

                Assert.That(comp.Solutions, Is.Null, $"{id} still lists solutions it has made");
                entMan.DeleteEntity(made);
                entMan.DeleteEntity(lazy);
            }

            // A beaker's fill shows on it, and a pill's is read when it is dropped in a glass, so the client needs them.
            foreach (var id in new[] { "Beaker", "PillDylovene" })
            {
                var shown = entMan.SpawnAttachedTo(id, map.GridCoords);
                Assert.That(Made(entMan, shown), Is.GreaterThan(0), $"{id} should have its solution at once");
                entMan.DeleteEntity(shown);
            }

            // Ambrosia holds a street drug, which marks it as soon as its solution is made.
            var ambrosia = entMan.SpawnAttachedTo("FoodAmbrosiaVulgaris", map.GridCoords);
            Assert.That(server.System<TagSystem>().HasTag(ambrosia, WGNarcoticGoodsSystem.Tag), Is.True, "ambrosia is no longer contraband");
            entMan.DeleteEntity(ambrosia);

            // Filled past its size, it is worth what it keeps.
            var overfull = entMan.SpawnAttachedTo("FoodPizzaVegetable", map.GridCoords);
            Assert.That(Made(entMan, overfull), Is.Zero, "precondition: the pizza waits");
            var unmade = pricing.GetPrice(overfull);
            solutions.TryGetSolution(overfull, "food", out _);
            Assert.That(pricing.GetPrice(overfull), Is.EqualTo(unmade).Within(0.5), "an untouched pizza is worth more than one looked into");
            entMan.DeleteEntity(overfull);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Water tiles hold their endless pool as data until somebody draws from it, and then give as much as they always did.</summary>
    [TestCase("FloorWaterEntity")]
    [TestCase("MonoFloorWaterEntity")]
    [TestCase("CEWaterCrocus")]
    [TestCase("WGBloodRiver")]
    public async Task WaterWaitsUntilSomebodyDrawsFromIt(string id)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var solutions = server.System<SharedSolutionContainerSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(WGLazySolutionsCVars.Enabled, true);
            server.CfgMan.SetCVar(WGLazySolutionsCVars.Pools, false);
            var made = entMan.SpawnAttachedTo(id, map.GridCoords);
            server.CfgMan.SetCVar(WGLazySolutionsCVars.Pools, true);
            var lazy = entMan.SpawnAttachedTo(id, map.GridCoords);
            Assert.That(Made(entMan, made), Is.EqualTo(1), $"{id} has no pool with the switch off");
            Assert.That(Made(entMan, lazy), Is.Zero, $"{id} made its pool though nobody drew from it");
            Assert.That(solutions.WGDrainWaits(made), Is.False);
            Assert.That(solutions.WGDrainWaits(lazy), Is.True, "the server wouldn't show the popup of the first pour");

            var expected = Draw(made);
            Assert.That(expected, Is.Not.Empty, "precondition: the bucket was filled");
            Assert.That(Draw(lazy), Is.EqualTo(expected), $"{id} filled the bucket with something else");
            Assert.That(Made(entMan, lazy), Is.EqualTo(1));
            Assert.That(solutions.WGDrainWaits(lazy), Is.False, "a second pour would show its popup twice");
            Assert.That(Draw(lazy), Is.EqualTo(expected), $"{id} ran dry");
            entMan.DeleteEntity(made);
            entMan.DeleteEntity(lazy);
        });

        await pair.CleanReturnAsync();
        return;

        string[] Draw(EntityUid water)
        {
            var bucket = entMan.SpawnAttachedTo("Bucket", map.GridCoords);
            var pour = new AfterInteractEvent(bucket, bucket, water, map.GridCoords, true);
            entMan.EventBus.RaiseLocalEvent(bucket, pour);
            Assert.That(pour.Handled, Is.True, $"{id} can't be drawn from");
            Assert.That(solutions.TryGetSolution(bucket, "bucket", out _, out var held), Is.True);
            var reagents = Reagents(held!);
            entMan.DeleteEntity(bucket);
            return reagents;
        }
    }

    /// <summary>A body has nothing to gather lost blood in until it bleeds, and then loses and spills as much as before.</summary>
    [Test]
    public async Task LostBloodGathersOnceABodyBleeds()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var solutions = server.System<SharedSolutionContainerSystem>();
        var containers = server.System<SharedContainerSystem>();
        var blood = server.System<BloodstreamSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            const string lost = "bloodstreamTemporary";
            server.CfgMan.SetCVar(WGLazySolutionsCVars.Enabled, true);
            server.CfgMan.SetCVar(WGLazySolutionsCVars.Pools, false);
            var made = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            server.CfgMan.SetCVar(WGLazySolutionsCVars.Pools, true);
            var lazy = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            Assert.That(containers.TryGetContainer(made, $"solution@{lost}", out _), Is.True);
            Assert.That(containers.TryGetContainer(lazy, $"solution@{lost}", out _), Is.False, "the body made it before it bled");
            Assert.That(containers.TryGetContainer(lazy, "solution@bloodstream", out _), Is.True, "the body's own blood has to be there at once");

            // A little that stays with the body, then enough for a puddle.
            foreach (var amount in new[] { 0.5f, 20f })
            {
                Assert.That(blood.TryModifyBloodLevel(made, -amount), Is.True);
                Assert.That(blood.TryModifyBloodLevel(lazy, -amount), Is.True);
                Assert.That(solutions.TryGetSolution(made, lost, out _, out var expected), Is.True);
                Assert.That(solutions.TryGetSolution(lazy, lost, out _, out var actual), Is.True, "the lost blood went nowhere");
                Assert.That(actual!.Volume, Is.EqualTo(expected!.Volume));
                Assert.That(actual.MaxVolume, Is.EqualTo(expected.MaxVolume), "it has another size");
                Assert.That(blood.GetBloodLevelPercentage(lazy), Is.EqualTo(blood.GetBloodLevelPercentage(made)).Within(0.0001f));
            }

            entMan.DeleteEntity(made);
            entMan.DeleteEntity(lazy);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>With every switch off everything has its solutions at once; with only the first on, cells, smokes and water still do.</summary>
    [Test]
    public async Task SwitchedOffNothingWaits()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var solutions = server.System<SharedSolutionContainerSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(WGLazySolutionsCVars.Enabled, false);
            server.CfgMan.SetCVar(WGLazySolutionsCVars.Items, false);
            server.CfgMan.SetCVar(WGLazySolutionsCVars.Pools, false);
            foreach (var id in Waiting)
            {
                var item = entMan.SpawnAttachedTo(id, map.GridCoords);
                var comp = entMan.GetComponent<SolutionContainerManagerComponent>(item);
                var made = Made(entMan, item);
                Assert.That(made, Is.GreaterThan(0), $"{id} has no solution");
                Assert.That(comp.Solutions, Is.Null.Or.Empty, $"{id} still lists solutions to make");
                Assert.That(solutions.EnumerateSolutions(item).Count(), Is.EqualTo(made), $"{id} doesn't give the solutions it holds");
                Assert.That(Made(entMan, item), Is.EqualTo(made), $"asking {id} for its solutions made more");
                entMan.DeleteEntity(item);
            }

            // The second switch is for power cells and smokes alone, the third for water and lost blood.
            server.CfgMan.SetCVar(WGLazySolutionsCVars.Enabled, true);
            foreach (var (id, waits) in new[] { ("FoodApple", true), ("PowerCellSmall", false), ("Cigarette", false), ("FloorWaterEntity", false) })
            {
                var item = entMan.SpawnAttachedTo(id, map.GridCoords);
                var name = id == "PowerCellSmall" ? "battery" : id == "Cigarette" ? "smokable" : id == "FloorWaterEntity" ? "pool" : "food";
                var left = entMan.GetComponent<SolutionContainerManagerComponent>(item).Solutions?.ContainsKey(name) == true;
                Assert.That(left, Is.EqualTo(waits), $"{id}'s {name}");
                entMan.DeleteEntity(item);
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Appraising a ship for sale, narcotics check included, makes nothing aboard.</summary>
    [Test]
    public async Task AppraisingAGridMakesNothing()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(WGLazySolutionsCVars.Enabled, true);
            var apple = entMan.SpawnAttachedTo("FoodApple", map.GridCoords);
            var narcotics = server.System<WGNarcoticGoodsSystem>();
            server.System<PricingSystem>().AppraiseGrid(map.Grid.Owner, uid => narcotics.StreetValue(uid) <= 0);
            Assert.That(Made(entMan, apple), Is.Zero, "the shipyard's appraisal made the apple's solution");
            entMan.DeleteEntity(apple);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Asking for all of them, or for more room in one, makes them with what they held.</summary>
    [Test]
    public async Task EnumeratingAndEnsuringKeepTheContents()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var solutions = server.System<SharedSolutionContainerSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(WGLazySolutionsCVars.Enabled, true);
            var apple = entMan.SpawnAttachedTo("FoodApple", map.GridCoords);
            var held = entMan.GetComponent<SolutionContainerManagerComponent>(apple).Solutions!["food"].Volume;
            Assert.That(held, Is.GreaterThan(FixedPoint2.Zero));
            Assert.That(solutions.EnumerateSolutions(apple).Single(found => found.Name == "food").Solution.Comp.Solution.Volume, Is.EqualTo(held));

            var other = entMan.SpawnAttachedTo("FoodApple", map.GridCoords);
            Assert.That(solutions.EnsureSolution(other, "food", out bool existed, out var ensured, FixedPoint2.New(500)), Is.True);
            Assert.That(existed, Is.True, "the apple's food was passed off as new");
            Assert.That(ensured!.Volume, Is.EqualTo(held), "making room emptied the apple");
            Assert.That(ensured.MaxVolume, Is.EqualTo(FixedPoint2.New(500)));

            entMan.DeleteEntity(apple);
            entMan.DeleteEntity(other);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>An item on a saved grid comes back with what it held, made or not, whether the switch is still on or not.</summary>
    [Test]
    public async Task ASavedGridKeepsWhatWasLeft([Values] bool stillOn)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var loader = server.System<MapLoaderSystem>();
        var solutions = server.System<SharedSolutionContainerSystem>();
        var pricing = server.System<PricingSystem>();
        var map = await pair.CreateTestMap();
        var yaml = string.Empty;
        var whole = FixedPoint2.Zero;
        var left = FixedPoint2.New(1);
        var price = 0.0;

        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(WGLazySolutionsCVars.Enabled, true);
            var untouched = entMan.SpawnAttachedTo("FoodApple", map.GridCoords);
            whole = entMan.GetComponent<SolutionContainerManagerComponent>(untouched).Solutions!["food"].Volume;
            var bitten = entMan.SpawnAttachedTo("FoodApple", map.GridCoords);
            Assert.That(solutions.TryGetSolution(bitten, "food", out var food, out _), Is.True);
            solutions.SplitSolution(food!.Value, whole - left);
            price = pricing.GetPrice(untouched) + pricing.GetPrice(bitten);

            using var writer = new StringWriter();
            Assert.That(loader.TrySaveGrid(map.Grid.Owner, writer), Is.True);
            yaml = writer.ToString();
        });

        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(WGLazySolutionsCVars.Enabled, stillOn);
            server.System<SharedMapSystem>().CreateMap(out var loadedMap);
            using var reader = new StringReader(yaml);
            Assert.That(loader.TryLoadGrid(loadedMap, reader, "lazy-solutions-test", out var loaded), Is.True);

            var apples = new System.Collections.Generic.List<EntityUid>();
            var children = entMan.GetComponent<TransformComponent>(loaded!.Value.Owner).ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                if (entMan.GetComponent<MetaDataComponent>(child).EntityPrototype?.ID == "FoodApple")
                    apples.Add(child);
            }

            Assert.That(apples, Has.Count.EqualTo(2));
            Assert.That(apples.Sum(apple => pricing.GetPrice(apple)), Is.EqualTo(price).Within(0.001), "loading changed what the apples are worth");
            var volumes = apples.Select(apple =>
            {
                solutions.EnsureSolution(apple, "food", out bool _, out var found);
                return found!.Volume;
            }).OrderBy(volume => volume).ToArray();
            Assert.That(volumes, Is.EqualTo(new[] { left, whole }), "an apple came back with more or less than it was saved with");
            server.System<SharedMapSystem>().DeleteMap(loadedMap);
            server.CfgMan.SetCVar(WGLazySolutionsCVars.Enabled, true);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>What a solution holds, without the data reagents carry, which is never the same object twice.</summary>
    private static string[] Reagents(Solution solution)
    {
        return solution.Contents.Select(quantity => $"{quantity.Reagent.Prototype} {quantity.Quantity}").ToArray();
    }

    /// <summary>The solution entities an entity holds.</summary>
    private static int Made(IEntityManager entMan, EntityUid uid)
    {
        var count = 0;
        var children = entMan.GetComponent<TransformComponent>(uid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (entMan.HasComponent<ContainedSolutionComponent>(child))
                count++;
        }

        return count;
    }
}
