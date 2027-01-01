#nullable enable
using System.Linq;
using Content.Server._Mono.Cloning;
using Content.Server._WG.RaceDiona;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Botany;
using Content.Server.Botany.Components;
using Content.Server.Botany.Systems;
using Content.Server.Cargo.Systems;
using Content.Server.Nutrition.EntitySystems;
using Content.Shared._WG.RaceDiona;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceDiona;

/// <summary>Only plain food seeds take, one at a time, and they give two or three worthless fruit for light, food and water.</summary>
[TestFixture]
[TestOf(typeof(WGFruitSystem))]
public sealed class BearFruitTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobDiona
  id: WGTestDionaFruit
  components:
  - type: WGFruitBearer
    growTime: 3
    interval: 1
    pickTime: 0.5

- type: entity
  id: WGTestDionaFruitLamp
  components:
  - type: PointLight
    radius: 8
    energy: 8
";

    [Test]
    public async Task GrowsInTheLightAndIsPickedWithLeave()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        var fruits = entMan.System<WGFruitSystem>();
        var hunger = entMan.System<HungerSystem>();

        Entity<WGFruitBearerComponent> diona = default;
        EntityUid friend = default;
        var ripe = 0;
        await server.WaitAssertion(() =>
        {
            DionaTestKit.LayFloor(entMan, server.ResolveDependency<ITileDefinitionManager>(), map.Grid, "Plating");
            diona = Place(entMan, grid);
            friend = entMan.SpawnAttachedTo("MobHuman", DionaTestKit.At(grid, 1, 2));
            DionaTestKit.Protect(entMan, friend);
            hunger.SetHunger(diona, 150f);
            entMan.System<ThirstSystem>().SetThirst(diona, entMan.GetComponent<ThirstComponent>(diona), 450f);

            Assert.That(Swallow(entMan, diona, "AppleSeeds"), Is.True);
            Assert.That(Swallow(entMan, diona, "AppleSeeds"), Is.False, "took a second graft");
        });
        await pair.RunSeconds(4.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<WGGraftComponent>(diona).Grown, Is.EqualTo(TimeSpan.Zero), "grew in the dark");
            Assert.That(entMan.HasComponent<WGHangingFruitComponent>(diona), Is.False, "green fruit shows");
            entMan.SpawnAttachedTo("WGTestDionaFruitLamp", DionaTestKit.At(grid, 3, 3));
        });
        await pair.RunSeconds(4.5f);

        await server.WaitAssertion(() =>
        {
            ripe = entMan.GetComponent<WGGraftComponent>(diona).Ripe;
            Assert.That(ripe, Is.InRange(2, 3));
            var hanging = entMan.GetComponent<WGHangingFruitComponent>(diona);
            Assert.That(hanging.Fruit.Id, Is.EqualTo("FoodApple"));
            Assert.That(hanging.Count, Is.EqualTo(ripe));

            // A copy of the body bears nothing.
            var cloning = entMan.System<GeneticCloningSystem>();
            var record = cloning.Snapshot(diona, EntityUid.Invalid);
            var clone = cloning.Grow(record, server.ProtoMan.Index(record.Species), map.MapCoords);
            Assert.That(entMan.HasComponent<WGHangingFruitComponent>(clone), Is.False, "a clone was made with the fruit");
            entMan.DeleteEntity(clone);
            Assert.That(hunger.GetHunger(entMan.GetComponent<HungerComponent>(diona)), Is.EqualTo(84f).Within(1f));
            Assert.That(entMan.GetComponent<ThirstComponent>(diona).CurrentThirst, Is.EqualTo(330f).Within(2f));

            Assert.That(fruits.TryPick(diona, friend), Is.False, "picked without leave");
            fruits.SetShared(diona, true);
            Assert.That(fruits.TryPick(diona, friend), Is.True);
        });
        await pair.RunSeconds(1);

        await server.WaitAssertion(() =>
        {
            var held = entMan.System<SharedHandsSystem>().EnumerateHeld(friend).Single();
            Assert.That(entMan.GetComponent<MetaDataComponent>(held).EntityPrototype?.ID, Is.EqualTo("FoodApple"));
            Assert.That(entMan.HasComponent<ProduceComponent>(held), Is.False, "has seeds to extract");
            Assert.That(entMan.System<PricingSystem>().GetPrice(held), Is.EqualTo(0));
            Assert.That(entMan.GetComponent<WGHangingFruitComponent>(diona).Count, Is.EqualTo(ripe - 1), "a picked fruit still hangs there");
        });
        for (var i = 1; i < ripe; i++)
        {
            await server.WaitAssertion(() => Assert.That(fruits.TryPick(diona, diona), Is.True));
            await pair.RunSeconds(1);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGGraftComponent>(diona), Is.False);
            Assert.That(entMan.HasComponent<WGHangingFruitComponent>(diona), Is.False, "fruit hangs on a bare branch");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RefusesOtherSeeds()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var botany = entMan.System<BotanySystem>();

        await server.WaitAssertion(() =>
        {
            DionaTestKit.LayFloor(entMan, server.ResolveDependency<ITileDefinitionManager>(), map.Grid, "Plating");
            var diona = Place(entMan, map.Grid.Owner);
            Assert.That(Swallow(entMan, diona, "PoppySeeds"), Is.False, "took a drug crop");

            var plain = server.ProtoMan.Index<SeedPrototype>("apple");
            var changed = botany.SpawnSeedPacket(entMan.System<MutationSystem>().Cross(plain, plain), DionaTestKit.At(map.Grid, 5, 5), diona);
            Assert.That(entMan.System<WGFruitSystem>().TrySwallow(diona, changed), Is.False, "took a seed with other genes");
            Assert.That(entMan.HasComponent<WGGraftComponent>(diona), Is.False);
            Assert.That(entMan.Deleted(changed) || entMan.IsQueuedForDeletion(changed), Is.False, "ate a seed that didn't take");

            foreach (var crop in diona.Comp!.Crops)
            {
                Assert.That(server.ProtoMan.Index(crop).ProductPrototypes, Is.Not.Empty, crop.Id);
            }
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FireAndDeathTakeIt([Values] bool fire)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid body = default;
        await server.WaitAssertion(() =>
        {
            DionaTestKit.LayFloor(entMan, server.ResolveDependency<ITileDefinitionManager>(), map.Grid, "Plating");
            var diona = Place(entMan, map.Grid.Owner);
            body = diona;
            Assert.That(Swallow(entMan, diona, "AppleSeeds"), Is.True);
            entMan.EnsureComponent<WGHangingFruitComponent>(diona).Count = 3;

            if (fire)
            {
                entMan.System<FlammableSystem>().AdjustFireStacks(diona, 2f, ignite: true);
                Assert.That(Swallow(entMan, diona, "AppleSeeds"), Is.False, "swallowed seeds while on fire");
            }
            else
            {
                entMan.System<MobStateSystem>().ChangeMobState(diona, MobState.Dead);
            }
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGGraftComponent>(body), Is.False);
            Assert.That(entMan.HasComponent<WGHangingFruitComponent>(body), Is.False, "burned or withered fruit still hangs there");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>What is cut from borne fruit is worth no more than the fruit, and has no seeds in it either.</summary>
    [Test]
    public async Task SlicesAreWorthNothing()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var fruits = entMan.System<WGFruitSystem>();
            var pumpkin = entMan.SpawnAttachedTo("FoodPumpkin", map.GridCoords);
            fruits.MarkBorne(pumpkin);
            Assert.That(entMan.HasComponent<ButcherableComponent>(pumpkin), Is.False, "a knife still gets seeds out of it");

            var melon = entMan.SpawnAttachedTo("FoodWatermelon", map.GridCoords);
            fruits.MarkBorne(melon);
            var slice = entMan.System<SliceableFoodSystem>().Slice(melon, melon);
            Assert.That(entMan.HasComponent<WGBorneFruitComponent>(slice), Is.True);
            Assert.That(entMan.System<PricingSystem>().GetPrice(slice), Is.EqualTo(0));
        });
        await pair.CleanReturnAsync();
    }

    private static bool Swallow(IEntityManager entMan, Entity<WGFruitBearerComponent> diona, string packet)
    {
        var seeds = entMan.SpawnAttachedTo(packet, entMan.GetComponent<TransformComponent>(diona).Coordinates);
        return entMan.System<WGFruitSystem>().TrySwallow(diona, seeds);
    }

    private static Entity<WGFruitBearerComponent> Place(IEntityManager entMan, EntityUid grid)
    {
        var diona = entMan.SpawnAttachedTo("WGTestDionaFruit", DionaTestKit.At(grid, 2, 2));
        DionaTestKit.Protect(entMan, diona);
        return (diona, entMan.GetComponent<WGFruitBearerComponent>(diona));
    }
}
