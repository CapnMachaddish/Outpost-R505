#nullable enable
using Content.Server._WG.Cooking;
using Content.Server._WG.PlayerAsk;
using Content.Server._WG.RaceFelinid;
using Content.Server._WG.RaceFelinid.Nap;
using Content.Server.Nyanotrasen.Item.PseudoItem;
using Content.Shared._WG.Perch;
using Content.Shared.Bed.Sleep;
using Content.Shared.Buckle;
using Content.Shared.Interaction;
using Content.Shared.Nyanotrasen.Item.PseudoItem;
using Content.Shared.Stunnable;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.RaceFelinid;

/// <summary>A lap has to be offered, a nap comforts both after a minute and never past a hearth's cap, and either can end it.</summary>
[TestFixture]
[TestOf(typeof(WGCatnapSystem))]
public sealed class CatnapTest
{
    [Test]
    public async Task InALap()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        var naps = entMan.System<WGCatnapSystem>();
        var ask = entMan.System<WGPlayerAskSystem>();
        var buckle = entMan.System<SharedBuckleSystem>();

        EntityUid cat = default, human = default, chair = default;
        Entity<WGCatnapComponent> napper = default;
        await server.WaitAssertion(() =>
        {
            FelinidTestKit.LayFloor(entMan, server.ResolveDependency<ITileDefinitionManager>(), map.Grid);
            chair = FelinidTestKit.Place(entMan, grid, "Chair", 2, 2);
            human = FelinidTestKit.PlaceBody(entMan, grid, "MobHuman", 2, 2);
            cat = FelinidTestKit.PlaceBody(entMan, grid, "MobFelinid", 1, 2);
            napper = (cat, entMan.GetComponent<WGCatnapComponent>(cat));

            Assert.That(naps.TryNap(napper), Is.False, "napped on the bare floor");
            var floored = FelinidTestKit.PlaceBody(entMan, grid, "MobFelinid", 0, 0);
            Assert.That(entMan.System<WGFelinidBodySystem>().CanAct(floored, lying: true), Is.True);
            entMan.EnsureComponent<KnockedDownComponent>(floored);
            Assert.That(entMan.System<WGFelinidBodySystem>().CanAct(floored, lying: true), Is.False, "slept a knockdown off");
            Assert.That(naps.TryAskLap(napper, human), Is.False, "asked someone who stands");
            Assert.That(buckle.TryBuckle(human, human, chair), Is.True);
            Assert.That(naps.TryAskLap(napper, human), Is.True);
            Assert.That(entMan.HasComponent<WGPerchedComponent>(cat), Is.False, "sat down without a yes");
            Assert.That(ask.TryAccept(human, "WGLapAsk"), Is.True);
            AssertNapping(true);
            Assert.That(entMan.GetComponent<WGPerchedComponent>(cat).Spot, Is.EqualTo(human));
        });
        await pair.RunSeconds(50);

        await server.WaitAssertion(() =>
        {
            AssertNapping(true);
            Assert.That(entMan.HasComponent<WGComfortComponent>(cat), Is.False, "comfortable in under a minute");
        });
        await pair.RunSeconds(17);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<WGComfortComponent>(cat).Comfort, Is.GreaterThan(0f));
            Assert.That(entMan.GetComponent<WGComfortComponent>(human).Comfort, Is.GreaterThan(0f));

            entMan.System<SharedInteractionSystem>().InteractHand(human, cat);
            AssertNapping(false);

            // Standing up ends it as well.
            Assert.That(naps.TryAskLap(napper, human), Is.True);
            Assert.That(ask.TryAccept(human, "WGLapAsk"), Is.True);
            AssertNapping(true);
            buckle.Unbuckle(human, human);
            AssertNapping(false);

            var meals = entMan.System<WGMealSystem>();
            for (var i = 0; i < 100; i++)
            {
                meals.AddNapComfort(cat);
            }

            Assert.That(entMan.GetComponent<WGComfortComponent>(cat).Comfort, Is.EqualTo(60f));
        });

        await pair.CleanReturnAsync();

        void AssertNapping(bool napping)
        {
            Assert.That(entMan.HasComponent<SleepingComponent>(cat), Is.EqualTo(napping));
            Assert.That(entMan.HasComponent<WGPerchedComponent>(cat), Is.EqualTo(napping));
            Assert.That(entMan.HasComponent<WGNappingComponent>(cat), Is.EqualTo(napping));
            Assert.That(entMan.HasComponent<WGLapComponent>(human), Is.EqualTo(napping));
            Assert.That(entMan.HasComponent<WGPerchTakenComponent>(human), Is.EqualTo(napping));
        }
    }

    [Test]
    public async Task InABag()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            FelinidTestKit.LayFloor(entMan, server.ResolveDependency<ITileDefinitionManager>(), map.Grid);
            var cat = FelinidTestKit.PlaceBody(entMan, map.Grid.Owner, "MobFelinid", 1, 2);
            var bag = FelinidTestKit.Place(entMan, map.Grid.Owner, "ClothingBackpackDuffel", 1, 2);
            Assert.That(entMan.System<PseudoItemSystem>().TryInsert(bag, cat, entMan.GetComponent<PseudoItemComponent>(cat)), Is.True);
            Assert.That(entMan.System<WGCatnapSystem>().TryNap((cat, entMan.GetComponent<WGCatnapComponent>(cat))), Is.True);
            Assert.That(entMan.HasComponent<SleepingComponent>(cat), Is.True);
        });

        await pair.CleanReturnAsync();
    }
}
