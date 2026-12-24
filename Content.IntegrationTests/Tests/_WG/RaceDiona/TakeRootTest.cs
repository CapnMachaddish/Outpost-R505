#nullable enable
using Content.Server._WG.Fire;
using Content.Server._WG.RaceDiona;
using Content.Server.Botany;
using Content.Server.Botany.Components;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.RaceDiona;
using Content.Shared.ActionBlocker;
using Content.Shared.Buckle;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.IntegrationTests.Tests._WG.RaceDiona;

/// <summary>Roots need soil and light, feed and mend slowly, and give way to whatever moves the body.</summary>
[TestFixture]
[TestOf(typeof(WGTakeRootSystem))]
public sealed class TakeRootTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobDiona
  id: WGTestDionaRoots
  components:
  - type: WGTakeRoot
    rootTime: 1
    pullTime: 1
    interval: 1

- type: entity
  id: WGTestDionaLamp
  components:
  - type: PointLight
    radius: 8
    energy: 8
";

    [Test]
    public async Task NeedsSoilAndLight()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        var roots = entMan.System<WGTakeRootSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();

        await server.WaitAssertion(() =>
        {
            DionaTestKit.LayFloor(entMan, tiles, map.Grid, "Plating");
            var lamp = entMan.SpawnAttachedTo("WGTestDionaLamp", DionaTestKit.At(grid, 3, 3));
            var diona = Place(entMan, grid);
            Assert.That(roots.TryTakeRoot(diona), Is.False, "rooted in bare deck");

            DionaTestKit.LayFloor(entMan, tiles, map.Grid, "FloorGrass");
            entMan.DeleteEntity(lamp);
            Assert.That(roots.TryTakeRoot(diona), Is.False, "rooted in the dark");

            entMan.SpawnAttachedTo("WGTestDionaLamp", DionaTestKit.At(grid, 3, 3));
            var seat = entMan.SpawnAttachedTo("Chair", DionaTestKit.At(grid, 2, 2));
            var buckle = entMan.System<SharedBuckleSystem>();
            Assert.That(buckle.TryBuckle(diona, diona, seat), Is.True);
            Assert.That(roots.TryTakeRoot(diona), Is.False, "rooted in a chair");
            buckle.Unbuckle(diona.Owner, diona.Owner);
            Assert.That(roots.TryTakeRoot(diona), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FeedsUpToALimitAndPullsFree()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var hunger = entMan.System<HungerSystem>();
        var thirst = entMan.System<ThirstSystem>();
        var roots = entMan.System<WGTakeRootSystem>();

        var diona = await Root(pair, map.Grid);
        var bruise = FixedPoint2.Zero;
        var heat = FixedPoint2.Zero;
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.System<ActionBlockerSystem>().CanMove(diona), Is.False);
            hunger.SetHunger(diona, 100f);
            thirst.SetThirst(diona, entMan.GetComponent<ThirstComponent>(diona), 449f);
            var hurt = new DamageSpecifier();
            hurt.DamageDict["Blunt"] = 8;
            hurt.DamageDict["Heat"] = 4;
            entMan.System<DamageableSystem>().TryChangeDamage(diona, hurt, ignoreResistances: true);
            entMan.System<WoundBleedingSystem>().StopBodyBleeding(diona);
            bruise = Damage(entMan, diona, "Blunt");
            heat = Damage(entMan, diona, "Heat");
            Assert.That(bruise, Is.GreaterThan(FixedPoint2.Zero));
        });
        await pair.RunSeconds(4.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGRootedComponent>(diona), Is.True);
            Assert.That((bruise - Damage(entMan, diona, "Blunt")).Float(), Is.InRange(2.5f, 5.1f), "didn't mend 1 point at a time");
            Assert.That((heat - Damage(entMan, diona, "Heat")).Float(), Is.LessThan(0.5f), "mended a burn");
            Assert.That(hunger.GetHunger(entMan.GetComponent<HungerComponent>(diona)), Is.GreaterThan(101f).And.LessThan(110f));
            Assert.That(entMan.GetComponent<ThirstComponent>(diona).CurrentThirst, Is.LessThanOrEqualTo(450f), "filled past the limit");
            Assert.That(roots.TryPullFree(diona), Is.True);
        });
        await pair.RunSeconds(1.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGRootedComponent>(diona), Is.False);
            Assert.That(entMan.System<ActionBlockerSystem>().CanMove(diona), Is.True);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Being moved, being pulled, the soil going and the planter going each set it loose, free to walk.</summary>
    [Test]
    [TestCase("move")]
    [TestCase("pull")]
    [TestCase("soil")]
    [TestCase("planter")]
    [TestCase("planted")]
    public async Task TearsLoose(string how)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        var tiles = server.ResolveDependency<ITileDefinitionManager>();

        var diona = await Root(pair, map.Grid, planter: how is "planter" or "planted");
        await server.WaitAssertion(() =>
        {
            var planter = entMan.GetComponent<WGRootedComponent>(diona).Planter;
            switch (how)
            {
                case "move":
                    entMan.System<SharedTransformSystem>().SetCoordinates(diona, DionaTestKit.At(grid, 3, 2));
                    break;
                case "pull":
                    var puller = entMan.SpawnAttachedTo("MobHuman", DionaTestKit.At(grid, 1, 2));
                    Assert.That(entMan.System<PullingSystem>().TryStartPull(puller, diona), Is.True);
                    break;
                case "soil":
                    DionaTestKit.LayFloor(entMan, tiles, map.Grid, "Plating");
                    break;
                case "planter":
                    Assert.That(planter, Is.Not.Null);
                    entMan.DeleteEntity(planter!.Value);
                    break;
                case "planted":
                    entMan.GetComponent<PlantHolderComponent>(planter!.Value).Seed = server.ProtoMan.Index<SeedPrototype>("apple");
                    break;
            }
        });
        await pair.RunSeconds(1.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGRootedComponent>(diona), Is.False);
            Assert.That(entMan.System<ActionBlockerSystem>().CanMove(diona), Is.True);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A planter a Diona stands in takes no seeds, and pays for what it gives until it has nothing left.</summary>
    [Test]
    public async Task PlanterIsKeptAndPays()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var hunger = entMan.System<HungerSystem>();

        var diona = await Root(pair, map.Grid, planter: true);
        var water = 0f;
        var before = 0f;
        EntityUid planter = default;
        await server.WaitAssertion(() =>
        {
            planter = entMan.GetComponent<WGRootedComponent>(diona).Planter!.Value;
            var gardener = entMan.SpawnAttachedTo("MobHuman", DionaTestKit.At(map.Grid, 1, 2));
            var seeds = entMan.SpawnAttachedTo("AppleSeeds", DionaTestKit.At(map.Grid, 1, 2));
            entMan.EventBus.RaiseLocalEvent(planter, new InteractUsingEvent(gardener, seeds, planter, DionaTestKit.At(map.Grid, 2, 2)));
            Assert.That(entMan.GetComponent<PlantHolderComponent>(planter).Seed, Is.Null, "planted under a Diona");

            hunger.SetHunger(diona, 100f);
            water = entMan.GetComponent<PlantHolderComponent>(planter).WaterLevel;
        });
        await pair.RunSeconds(2.5f);

        await server.WaitAssertion(() =>
        {
            var holder = entMan.GetComponent<PlantHolderComponent>(planter);
            Assert.That(entMan.HasComponent<WGRootedComponent>(diona), Is.True);
            Assert.That(holder.WaterLevel, Is.LessThan(water), "cost the planter nothing");
            before = hunger.GetHunger(entMan.GetComponent<HungerComponent>(diona));
            Assert.That(before, Is.GreaterThan(100f));
            holder.WaterLevel = 0f;
        });
        await pair.RunSeconds(2.5f);

        await server.WaitAssertion(() =>
            Assert.That(hunger.GetHunger(entMan.GetComponent<HungerComponent>(diona)), Is.LessThanOrEqualTo(before), "fed from a dry planter"));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task WaterFireAndWeedKiller()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        var solutions = entMan.System<SharedSolutionContainerSystem>();
        var reactive = entMan.System<ReactiveSystem>();

        var diona = await Root(pair, map.Grid);
        await server.WaitAssertion(() =>
        {
            var thirst = entMan.GetComponent<ThirstComponent>(diona);
            entMan.System<ThirstSystem>().SetThirst(diona, thirst, 200f);
            var friend = entMan.SpawnAttachedTo("MobHuman", DionaTestKit.At(grid, 1, 2));
            var bucket = entMan.SpawnAttachedTo("Bucket", DionaTestKit.At(grid, 1, 2));
            Assert.That(solutions.TryGetDrainableSolution(bucket, out var soln, out _), Is.True);
            solutions.TryAddReagent(soln!.Value, "Water", 50, out _);

            var pour = new InteractUsingEvent(friend, bucket, diona, DionaTestKit.At(grid, 2, 2));
            entMan.EventBus.RaiseLocalEvent(diona, pour);
            Assert.That(pour.Handled, Is.True);
            Assert.That(thirst.CurrentThirst, Is.EqualTo(240f).Within(1f));

            var fire = new WGFireDamageEvent(3f);
            entMan.EventBus.RaiseLocalEvent(diona, ref fire);
            Assert.That(fire.Weight, Is.EqualTo(6f));

            var other = Place(entMan, grid, 5);
            foreach (var body in new EntityUid[] { diona, other })
            {
                reactive.DoEntityReaction(body, new Solution("WeedKiller", 20), ReactionMethod.Touch);
            }

            var once = Damage(entMan, other, "Poison");
            Assert.That(once, Is.GreaterThan(FixedPoint2.Zero));
            Assert.That(Damage(entMan, diona, "Poison").Float(), Is.EqualTo(once.Float() * 2f).Within(0.1f));
        });

        await pair.CleanReturnAsync();
    }

    private static FixedPoint2 Damage(IEntityManager entMan, EntityUid body, string type)
    {
        return entMan.GetComponent<DamageableComponent>(body).Damage.DamageDict.TryGetValue(type, out var amount)
            ? amount
            : FixedPoint2.Zero;
    }

    private static Entity<WGTakeRootComponent> Place(IEntityManager entMan, EntityUid grid, int x = 2)
    {
        var diona = entMan.SpawnAttachedTo("WGTestDionaRoots", DionaTestKit.At(grid, x, 2));
        DionaTestKit.Protect(entMan, diona);
        return (diona, entMan.GetComponent<WGTakeRootComponent>(diona));
    }

    /// <summary>Lays grass, or deck with a planter on it, lights it and roots a Diona there.</summary>
    private static async Task<Entity<WGTakeRootComponent>> Root(Pair.TestPair pair, Entity<MapGridComponent> grid, bool planter = false)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        Entity<WGTakeRootComponent> diona = default;
        await server.WaitAssertion(() =>
        {
            DionaTestKit.LayFloor(entMan, server.ResolveDependency<ITileDefinitionManager>(), grid, planter ? "Plating" : "FloorGrass");
            entMan.SpawnAttachedTo("WGTestDionaLamp", DionaTestKit.At(grid, 3, 3));
            if (planter)
                Assert.That(entMan.HasComponent<PlantHolderComponent>(entMan.SpawnAttachedTo("hydroponicsSoil", DionaTestKit.At(grid, 2, 2))), Is.True);

            diona = Place(entMan, grid);
            Assert.That(entMan.System<WGTakeRootSystem>().TryTakeRoot(diona), Is.True);
        });
        await pair.RunSeconds(1.3f);
        await server.WaitAssertion(() => Assert.That(entMan.HasComponent<WGRootedComponent>(diona), Is.True, "never took root"));
        return diona;
    }
}
