#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.Cooking;
using Content.Server._WG.RaceFelionoid.Pride;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Kitchen.Components;
using Content.Server.Kitchen.EntitySystems;
using Content.Server.Nutrition.EntitySystems;
using Content.Server.Power.Components;
using Content.Shared._NF.Kitchen.Components;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.ExtraInteractions;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Kitchen.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.RaceFelionoid;

/// <summary>
/// Claws open a fresh animal like a slow knife and a dead person without harm to the body. The cuts comfort whoever eats them in
/// company, once.
/// </summary>
[TestFixture]
[TestOf(typeof(WGPrideClawSystem))]
public sealed class PrideKillTest
{
    private const string Laceration = "WGWolfmedClawLacerationWound";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: MobReindeerDoe
  id: WGFelionoidTestKill
  components:
  - type: HTN
    rootTask:
      task: IdleCompound
  - type: Butcherable
    butcherDelay: 1
    spawned:
    - id: FoodMeat
      amount: 3
";

    /// <summary>An animal comes apart after twice the time of a knife, and two who eat from it are comforted once each.</summary>
    [Test]
    public async Task SharesAnAnimal()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await FelionoidTestKit.Deck(pair);
        var claws = server.System<WGPrideClawSystem>();
        EntityUid cat = default, friend = default, kill = default;

        await server.WaitAssertion(() =>
        {
            cat = FelionoidTestKit.PlaceBody(entMan, map, FelionoidTestKit.Felionoid, 2, 2);
            friend = FelionoidTestKit.PlaceBody(entMan, map, FelionoidTestKit.Human, 4, 2);
            kill = FelionoidTestKit.PlaceBody(entMan, map, "WGFelionoidTestKill", 3, 2);
            Assert.That(claws.TryStart(Host(entMan, cat), kill), Is.False, "clawed something open alive");

            server.System<MobStateSystem>().ChangeMobState(kill, MobState.Dead);
            Assert.That(claws.TryStart(Host(entMan, cat), kill), Is.True);
        });
        await pair.RunSeconds(1.2f);
        await server.WaitAssertion(() => Assert.That(entMan.Deleted(kill), Is.False, "as quick as a knife"));
        await pair.RunSeconds(1.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(kill), Is.True);
            var cuts = Cuts(entMan);
            Assert.That(cuts, Has.Count.EqualTo(3));
            Assert.That(cuts.All(cut => !cut.Comp.Person), Is.True);

            // Alone it is only a snack.
            Eat(entMan, cuts[0], cat);
            Assert.That(Comfort(entMan, cat), Is.Zero);
            Eat(entMan, cuts[1], friend);
            Assert.That(Comfort(entMan, friend), Is.GreaterThan(0f));
            Assert.That(Comfort(entMan, cat), Is.EqualTo(Comfort(entMan, friend)));

            // Another helping adds nothing.
            var before = Comfort(entMan, friend);
            Eat(entMan, cuts[2], friend);
            Assert.That(Comfort(entMan, friend), Is.EqualTo(before));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Eating a cut far from its host, or too late, is a meal like any other.</summary>
    [TestCase(true)]
    [TestCase(false)]
    public async Task OnlyNearTheHostAndInTime(bool late)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await FelionoidTestKit.Deck(pair);

        await server.WaitAssertion(() =>
        {
            var meals = server.System<WGPrideMealSystem>();
            var cat = FelionoidTestKit.PlaceBody(entMan, map, FelionoidTestKit.Felionoid, 1, 2);
            var friend = FelionoidTestKit.PlaceBody(entMan, map, FelionoidTestKit.Human, late ? 2 : 10, 2);
            var feast = meals.StartFeast(Host(entMan, cat), new List<EntityUid>());
            if (late)
                feast.Until = TimeSpan.Zero;

            meals.Eat(feast, cat);
            meals.Eat(feast, friend);
            Assert.That(Comfort(entMan, cat), Is.Zero);
            Assert.That(Comfort(entMan, friend), Is.Zero);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A person gives two strips once, only when dead, and loses nothing else. They can be revived as before.</summary>
    [Test]
    public async Task LeavesAPersonWhole()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await FelionoidTestKit.Deck(pair);
        var claws = server.System<WGPrideClawSystem>();
        var revival = server.System<WolfmedRevivalSystem>();
        EntityUid cat = default, body = default, uniform = default;

        await server.WaitAssertion(() =>
        {
            cat = FelionoidTestKit.PlaceBody(entMan, map, FelionoidTestKit.Felionoid, 2, 2);
            body = FelionoidTestKit.PlaceBody(entMan, map, FelionoidTestKit.Human, 3, 2);
            uniform = FelionoidTestKit.Place(entMan, map, "ClothingUniformJumpsuitColorGrey", 3, 2);
            Assert.That(server.System<InventorySystem>().TryEquip(body, uniform, "jumpsuit", silent: true, force: true), Is.True);

            server.System<MobStateSystem>().ChangeMobState(body, MobState.Critical);
            Assert.That(claws.WhyNot(Host(entMan, cat), body), Is.EqualTo("wg-felionoid-claw-alive"), "someone in critical is no kill");

            Assert.That(server.System<WolfmedLifeSystem>().Kill(body), Is.True);
            Assert.That(claws.WhyNot(Host(entMan, cat), body), Is.Null);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var bodies = server.System<SharedBodySystem>();
            var organs = bodies.GetBodyOrgans(body).Select(organ => organ.Id).ToList();
            var parts = bodies.GetBodyChildren(body).Select(part => part.Id).ToList();
            var refusal = revival.GetRefusal(body);

            Assert.That(claws.TryOpen(Host(entMan, cat), body), Is.Not.Null);

            var cuts = Cuts(entMan);
            Assert.That(cuts, Has.Count.EqualTo(2));
            Assert.That(cuts.All(cut => cut.Comp.Person), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(entMan.Deleted(body), Is.False);
                Assert.That(bodies.GetBodyOrgans(body).Select(organ => organ.Id), Is.EquivalentTo(organs));
                Assert.That(bodies.GetBodyChildren(body).Select(part => part.Id), Is.EquivalentTo(parts));
                Assert.That(server.System<InventorySystem>().TryGetSlotEntity(body, "jumpsuit", out var worn), Is.True);
                Assert.That(worn, Is.EqualTo(uniform));
                Assert.That(revival.GetRefusal(body), Is.EqualTo(refusal), "the wounds made the body harder to revive");
            });

            var torso = bodies.GetBodyChildrenOfType(body, BodyPartType.Torso).First().Id;
            var wounds = server.System<WoundSystem>().GetWounds(torso).Where(wound => wound.Comp.Prototype.Id == Laceration).ToList();
            Assert.That(wounds, Has.Count.EqualTo(1));
            Assert.That(entMan.HasComponent<WoundBleedingComponent>(wounds[0]), Is.False, "the dead bleed dry");

            Assert.That(claws.WhyNot(Host(entMan, cat), body), Is.EqualTo("wg-felionoid-claw-again"));
            Assert.That(claws.TryOpen(Host(entMan, cat), body), Is.Null);
            Assert.That(Cuts(entMan), Has.Count.EqualTo(2));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The flesh of a person says what it is when it is sliced or made into something else.</summary>
    [Test]
    public async Task PersonStaysOnTheLabel()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await FelionoidTestKit.Deck(pair);

        await server.WaitAssertion(() =>
        {
            var meals = server.System<WGPrideMealSystem>();
            var cat = FelionoidTestKit.PlaceBody(entMan, map, FelionoidTestKit.Felionoid, 2, 2);
            var strip = FelionoidTestKit.Place(entMan, map, "WGMeatPerson", 3, 2);
            meals.StartFeast(Host(entMan, cat), new[] { strip });
            Assert.That(Name(entMan, strip), Does.Contain("person"));

            var slice = server.System<SliceableFoodSystem>().Slice(strip, cat);
            var steak = FelionoidTestKit.Place(entMan, map, "FoodMeatCooked", 3, 2);
            var chicken = FelionoidTestKit.Place(entMan, map, "FoodMeatChicken", 3, 2);
            meals.Mark(steak, meals.MarkAmong(new[] { chicken, slice }));
            // A second time changes nothing.
            meals.Carry(slice, steak);

            foreach (var made in new[] { slice, steak })
            {
                var cut = entMan.GetComponent<WGPrideCutComponent>(made);
                Assert.That(cut.Person, Is.True);
                Assert.That(cut.Feast, Is.Not.Null, "forgot the kill it came from");
                Assert.That(Name(entMan, made), Does.EndWith("(person)").And.Not.Contain("(person) (person)"));
            }

            meals.Mark(chicken, meals.MarkAmong(new[] { chicken }));
            Assert.That(entMan.HasComponent<WGPrideCutComponent>(chicken), Is.False);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A kitchen machine marks a dish by what went into it, not by what was left beside it.</summary>
    [Test]
    public async Task MachineIgnoresWhatItLeaves()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await FelionoidTestKit.Deck(pair);
        EntityUid machine = default, strip = default;

        await server.WaitAssertion(() =>
        {
            var cat = FelionoidTestKit.PlaceBody(entMan, map, FelionoidTestKit.Felionoid, 2, 2);
            machine = FelionoidTestKit.Place(entMan, map, "KitchenAssembler", 4, 2);
            server.System<SharedPowerReceiverSystem>().SetNeedsPower(machine, false);

            var fillet = FelionoidTestKit.Place(entMan, map, "WGFoodFishFillet", 4, 2);
            server.System<WGPrideMealSystem>().StartFeast(Host(entMan, cat), new[] { fillet });
            strip = FelionoidTestKit.Place(entMan, map, "WGMeatPerson", 4, 2);
            var salt = FelionoidTestKit.Place(entMan, map, "Beaker", 4, 2);
            var solutions = server.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetRefillableSolution(salt, out var soln, out _), Is.True);
            Assert.That(solutions.TryAddReagent(soln!.Value, "TableSalt", FixedPoint2.New(1)), Is.True);

            var storage = entMan.GetComponent<MicrowaveComponent>(machine).Storage;
            foreach (var item in new[] { strip, fillet, FelionoidTestKit.Place(entMan, map, "WGFoodFishFillet", 4, 2), salt })
            {
                Assert.That(server.System<SharedContainerSystem>().Insert(item, storage), Is.True);
            }
        });

        // A machine that needs no power still only turns on at the next power update.
        await PoolManager.WaitUntil(server, () => entMan.GetComponent<ApcPowerReceiverComponent>(machine).Powered, maxTicks: 300);
        await server.WaitAssertion(() =>
        {
            server.System<MicrowaveSystem>().TryStartAssembly(machine, entMan.GetComponent<MicrowaveComponent>(machine), new AssemblerStartCookMessage());
            Assert.That(entMan.HasComponent<ActiveMicrowaveComponent>(machine), Is.True);
        });
        await pair.RunSeconds(25);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(strip), Is.False);
            var dish = Cuts(entMan).Single(cut => entMan.GetComponent<MetaDataComponent>(cut).EntityPrototype?.ID == "FoodMealSashimi");
            Assert.That(dish.Comp.Feast, Is.Not.Null, "forgot the kill that went into it");
            Assert.That(dish.Comp.Person, Is.False, "named after the flesh that was left in the machine");
            Assert.That(Name(entMan, dish), Does.Not.Contain("person"));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Whoever takes the first cut out of the host's hand is the guest.</summary>
    [Test]
    public async Task FirstToTakeACutIsTheGuest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await FelionoidTestKit.Deck(pair);
        EntityUid cat = default, friend = default, cut = default;

        await server.WaitPost(() =>
        {
            cat = FelionoidTestKit.PlaceBody(entMan, map, FelionoidTestKit.Felionoid, 2, 2);
            friend = FelionoidTestKit.PlaceBody(entMan, map, FelionoidTestKit.Human, 3, 2);
            cut = FelionoidTestKit.Place(entMan, map, "FoodMeat", 2, 2);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var feast = server.System<WGPrideMealSystem>().StartFeast(Host(entMan, cat), new[] { cut });
            Assert.That(server.System<SharedHandsSystem>().TryPickup(cat, cut), Is.True);

            var offers = server.System<WGItemOfferSystem>();
            Assert.That(offers.TryOffer(cat), Is.True);
            Assert.That(offers.TryTake((cat, entMan.GetComponent<WGItemOfferComponent>(cat)), friend), Is.True);
            Assert.That(feast.Guest, Is.EqualTo(friend));
        });

        await pair.CleanReturnAsync();
    }

    private static List<Entity<WGPrideCutComponent>> Cuts(IEntityManager entMan)
    {
        var cuts = new List<Entity<WGPrideCutComponent>>();
        var query = entMan.EntityQueryEnumerator<WGPrideCutComponent>();
        while (query.MoveNext(out var uid, out var cut))
        {
            cuts.Add((uid, cut));
        }

        return cuts;
    }

    private static void Eat(IEntityManager entMan, EntityUid food, EntityUid eater)
    {
        var ev = new AfterFullyEatenEvent(eater);
        entMan.EventBus.RaiseLocalEvent(food, ref ev);
    }

    private static float Comfort(IEntityManager entMan, EntityUid uid)
    {
        return entMan.TryGetComponent<WGComfortComponent>(uid, out var comfort) ? comfort.Comfort : 0f;
    }

    private static string Name(IEntityManager entMan, EntityUid uid)
    {
        return entMan.GetComponent<MetaDataComponent>(uid).EntityName;
    }

    private static Entity<WGPrideHostComponent> Host(IEntityManager entMan, EntityUid uid)
    {
        return (uid, entMan.GetComponent<WGPrideHostComponent>(uid));
    }
}
