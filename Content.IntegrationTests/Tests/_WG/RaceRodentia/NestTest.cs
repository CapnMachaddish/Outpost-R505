#nullable enable
using Content.Server._WG.Cooking;
using Content.Server._WG.RaceRodentia.Nest;
using Content.Shared.Buckle;
using Content.Shared.Construction.Prototypes;
using Content.Shared.Destructible;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Whitelist;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceRodentia;

/// <summary>A nest hides six small things of its owner's, a search finds them all, and none are lost with it.</summary>
[TestFixture]
[TestOf(typeof(WGNestSystem))]
public sealed class NestTest
{
    private const string Nest = "WGRodentiaNest";

    [Test]
    public async Task OnlyRodentiaBuildOne()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await RodentiaTestKit.Deck(pair);

        await server.WaitAssertion(() =>
        {
            var recipe = server.ResolveDependency<IPrototypeManager>().Index<ConstructionPrototype>(Nest);
            var whitelist = entMan.System<EntityWhitelistSystem>();
            Assert.That(whitelist.IsWhitelistPass(recipe.EntityWhitelist, RodentiaTestKit.Place(entMan, map, RodentiaTestKit.Rodentia, 1, 1)), Is.True);
            foreach (var other in new[] { "MobHuman", "MobResomi", "MobFelinid" })
            {
                Assert.That(whitelist.IsWhitelistPass(recipe.EntityWhitelist, RodentiaTestKit.Place(entMan, map, other, 1, 1)), Is.False, other);
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HidesAndIsFound()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await RodentiaTestKit.Deck(pair);
        var nests = server.System<WGNestSystem>();
        var containers = server.System<SharedContainerSystem>();

        EntityUid rat = default, human = default, paper = default;
        Entity<WGRodentiaNestComponent> nest = default;
        await server.WaitAssertion(() =>
        {
            rat = RodentiaTestKit.PlaceBody(entMan, map, RodentiaTestKit.Rodentia, 1, 1);
            human = RodentiaTestKit.PlaceBody(entMan, map, "MobHuman", 3, 1);
            nest = NewNest(entMan, map, 2, 1);
            nests.Claim(nest, rat);

            Assert.That(Tuck(human, "Paper"), Is.False, "a stranger hid something in it");
            Assert.That(Tuck(rat, "ClothingBackpack"), Is.False, "it hides a backpack");
            for (var i = 0; i < nest.Comp!.Capacity; i++)
            {
                Assert.That(Tuck(rat, "Paper"), Is.True);
            }

            Assert.That(nest.Comp!.Capacity, Is.EqualTo(6));
            Assert.That(Tuck(rat, "Paper"), Is.False, "it hides a seventh");

            paper = nests.Hidden(nest).ContainedEntities[0];
            Assert.That(nests.TryTakeOut(nest, human, paper), Is.False, "a stranger took from it without a search");
            Assert.That(nests.TryTakeOut(nest, rat, paper), Is.True);
            Assert.That(nests.TryTuck(nest, rat, paper), Is.True);
            Assert.That(nests.StartSearch(nest, human), Is.True);
        });
        await pair.RunSeconds(3);

        await server.WaitAssertion(() => Assert.That(nests.Hidden(nest).ContainedEntities, Has.Count.EqualTo(6), "found too early"));
        await pair.RunSeconds(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(nests.Hidden(nest).ContainedEntities, Is.Empty, "a search left something");
            Assert.That(containers.IsEntityInContainer(paper), Is.False);
        });

        await pair.CleanReturnAsync();

        bool Tuck(EntityUid who, string what)
        {
            var hands = server.System<SharedHandsSystem>();
            var item = RodentiaTestKit.Place(entMan, map, what, 2, 2);
            Assert.That(hands.TryPickupAnyHand(who, item, checkActionBlocker: false), Is.True, $"Precondition: {what} is not in hand.");
            var tucked = nests.TryTuck(nest, who, item);
            if (!tucked)
                entMan.DeleteEntity(item);
            return tucked;
        }
    }

    [Test]
    public async Task NothingIsLostWithIt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await RodentiaTestKit.Deck(pair);
        var nests = server.System<WGNestSystem>();
        var containers = server.System<SharedContainerSystem>();

        EntityUid rat = default, first = default, second = default, other = default, inFirst = default, inSecond = default;
        await server.WaitAssertion(() =>
        {
            rat = RodentiaTestKit.PlaceBody(entMan, map, RodentiaTestKit.Rodentia, 1, 1);
            var neighbour = RodentiaTestKit.PlaceBody(entMan, map, RodentiaTestKit.Rodentia, 5, 1);
            inFirst = Hide(first = Owned(2, 1, rat));
            other = Owned(4, 1, neighbour);

            // A second nest empties the first, and only that one.
            inSecond = Hide(second = Owned(1, 2, rat));
            Assert.That(containers.IsEntityInContainer(inFirst), Is.False, "the old nest kept what was in it");
        });
        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.EntityExists(first), Is.False, "two nests at once");
            Assert.That(entMan.EntityExists(other), Is.True, "someone else's nest fell apart");
            Assert.That(entMan.EntityExists(inFirst), Is.True);

            Assert.That(server.System<SharedBuckleSystem>().TryBuckle(rat, rat, second, popup: false), Is.True);
        });
        await pair.RunSeconds(6);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<WGComfortComponent>(rat), Is.True, "lying in it is no comfort");
            var meals = server.System<WGMealSystem>();
            for (var i = 0; i < 100; i++)
            {
                meals.AddNestComfort(rat);
            }

            Assert.That(entMan.GetComponent<WGComfortComponent>(rat).Comfort, Is.EqualTo(60f).Within(0.01f), "more comfort than a hearth");
            server.System<SharedDestructibleSystem>().DestroyEntity(second);
            Assert.That(containers.IsEntityInContainer(inSecond), Is.False);
        });
        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.EntityExists(second), Is.False);
            Assert.That(entMan.EntityExists(inSecond), Is.True, "it burned with the nest");
            Assert.That(server.System<SharedBuckleSystem>().IsBuckled(rat), Is.False);
        });

        await pair.CleanReturnAsync();

        EntityUid Owned(int x, int y, EntityUid owner)
        {
            var nest = NewNest(entMan, map, x, y);
            nests.Claim(nest, owner);
            return nest;
        }

        EntityUid Hide(EntityUid nest)
        {
            var paper = RodentiaTestKit.Place(entMan, map, "Paper", 1, 1);
            Assert.That(containers.Insert(paper, nests.Hidden((nest, entMan.GetComponent<WGRodentiaNestComponent>(nest)))), Is.True);
            return paper;
        }
    }

    private static Entity<WGRodentiaNestComponent> NewNest(IEntityManager entMan, TestMapData map, int x, int y)
    {
        var nest = RodentiaTestKit.Place(entMan, map, Nest, x, y);
        return (nest, entMan.GetComponent<WGRodentiaNestComponent>(nest));
    }
}
