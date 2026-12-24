#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.Server._WG.RaceArachnid;
using Content.Server._WG.RaceArachnid.SignalThreads;
using Content.Shared.Spider;
using Content.Shared.Stealth.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.RaceArachnid;

/// <summary>An Arachnid lays up to five webs with its silk, and standing still it feels something touch one.</summary>
[TestFixture]
[TestOf(typeof(WGSignalWebSystem))]
public sealed class SignalThreadsTest
{
    private const string Web = "WGSignalWeb";

    [Test]
    public async Task LaysOneWithSilk()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await ArachnidTestKit.Deck(pair);
        var system = server.System<WGSignalWebSystem>();
        var webs = server.System<WGSilkWebSystem>();

        Entity<WGSignalThreadsComponent> spider = default;
        EntityUid silk = default;
        await server.WaitAssertion(() =>
        {
            var uid = ArachnidTestKit.PlaceBody(entMan, map, ArachnidTestKit.Arachnid, 1, 1);
            spider = (uid, entMan.GetComponent<WGSignalThreadsComponent>(uid));
            Assert.That(system.TryLay(spider), Is.False, "laid without silk");
            silk = ArachnidTestKit.GiveSilk(entMan, uid, 7);
            Assert.That(system.TryLay(spider), Is.True);
        });
        await pair.RunSeconds(2);

        await server.WaitAssertion(() => Assert.That(webs.HasWeb(map.Grid, new Vector2i(1, 1)), Is.False, "laid too early"));
        await pair.RunSeconds(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(webs.HasWeb(map.Grid, new Vector2i(1, 1)), Is.True);
            Assert.That(ArachnidTestKit.Left(entMan, silk), Is.EqualTo(4));
            Assert.That(system.TryLay(spider), Is.False, "two webs on one tile");

            Move(entMan, map, spider, 4, 1);
            ArachnidTestKit.PlaceBody(entMan, map, "MobHuman", 4, 1);
            Assert.That(system.TryLay(spider), Is.False, "laid at someone's feet");

            Move(entMan, map, spider, 6, 1);
            ArachnidTestKit.Place(entMan, map, "Airlock", 6, 1);
            Assert.That(system.TryLay(spider), Is.False, "laid in a doorway with a door");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FiveAtMost()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await ArachnidTestKit.Deck(pair);
        var webs = server.System<WGSilkWebSystem>();

        var laid = new List<EntityUid>();
        EntityUid others = default;
        await server.WaitAssertion(() =>
        {
            var spider = ArachnidTestKit.PlaceBody(entMan, map, ArachnidTestKit.Arachnid, 0, 4);
            others = NewWeb(entMan, map, 7, 4);
            webs.Claim((others, entMan.GetComponent<WGSilkWebComponent>(others)), ArachnidTestKit.PlaceBody(entMan, map, ArachnidTestKit.Arachnid, 6, 4));
            for (var i = 0; i < 6; i++)
            {
                var web = NewWeb(entMan, map, i, 0);
                laid.Add(web);
                Assert.That(webs.Claim((web, entMan.GetComponent<WGSilkWebComponent>(web)), spider), Is.EqualTo(i == 5), $"web {i}");
            }
        });
        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(laid[0]), Is.True, "six webs at once");
            Assert.That(entMan.Deleted(laid[1]), Is.False);
            Assert.That(entMan.Deleted(laid[5]), Is.False);
            Assert.That(entMan.Deleted(others), Is.False, "someone else's web fell apart");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FeelsItWhileStandingStill()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await ArachnidTestKit.Deck(pair);
        var system = server.System<WGSignalWebSystem>();
        var webs = server.System<WGSilkWebSystem>();

        Entity<WGSignalThreadsComponent> spider = default;
        Entity<WGSignalWebComponent> web = default, second = default;
        EntityUid human = default, cloaked = default;
        await server.WaitAssertion(() =>
        {
            var uid = ArachnidTestKit.PlaceBody(entMan, map, ArachnidTestKit.Arachnid, 1, 1);
            spider = (uid, entMan.GetComponent<WGSignalThreadsComponent>(uid));
            human = ArachnidTestKit.PlaceBody(entMan, map, "MobHuman", 7, 4);
            cloaked = ArachnidTestKit.PlaceBody(entMan, map, "MobHuman", 7, 0);
            entMan.EnsureComponent<StealthComponent>(cloaked);
            web = Claimed(5, 1);
            second = Claimed(5, 3);
            Assert.That(system.TrySignal(web, human), Is.False, "felt without standing still first");
        });
        await pair.RunSeconds(6);

        await server.WaitAssertion(() =>
        {
            Assert.That(system.TrySignal(web, spider), Is.False, "felt its own step");
            Assert.That(system.TrySignal(web, cloaked), Is.False, "felt a cloaked body");
            // A real step onto the web, to see that a body touches it at all.
            Move(entMan, map, human, 5, 1);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(web.Comp!.NextSignal, Is.GreaterThan(TimeSpan.Zero), "walking onto the web wasn't felt");
            Assert.That(system.TrySignal(web, human), Is.False, "the same web twice in ten seconds");
            Assert.That(system.TrySignal(second, human), Is.True, "another web has to wait for the first");

            Move(entMan, map, spider, 1, 2);
            Assert.That(system.CanFeel(spider, web, out _), Is.False, "felt on the move");
        });
        await pair.RunSeconds(6);

        await server.WaitAssertion(() =>
        {
            Assert.That(system.CanFeel(spider, web, out var way), Is.True);
            Assert.That(way, Is.EqualTo(new Vector2(4f, -1f)));
            entMan.System<SharedTransformSystem>().SetCoordinates(spider, new EntityCoordinates(map.MapUid, 60f, 60f));
        });
        await pair.RunSeconds(6);

        await server.WaitAssertion(() => Assert.That(system.CanFeel(spider, web, out _), Is.False, "felt from off the ship"));

        await pair.CleanReturnAsync();

        Entity<WGSignalWebComponent> Claimed(int x, int y)
        {
            var uid = NewWeb(entMan, map, x, y);
            webs.Claim((uid, entMan.GetComponent<WGSilkWebComponent>(uid)), spider);
            return (uid, entMan.GetComponent<WGSignalWebComponent>(uid));
        }
    }

    [Test]
    public async Task OnlyArachnids()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var prototypes = server.ResolveDependency<IPrototypeManager>();
            var arachnid = prototypes.Index<EntityPrototype>(ArachnidTestKit.Arachnid);
            Assert.That(arachnid.HasComp<WGSignalThreadsComponent>(entMan.ComponentFactory), Is.True);
            Assert.That(arachnid.HasComp<IgnoreSpiderWebComponent>(entMan.ComponentFactory), Is.True, "webs slow an Arachnid");
            Assert.That(prototypes.Index<EntityPrototype>("MobHuman").HasComp<WGSignalThreadsComponent>(entMan.ComponentFactory), Is.False);
            Assert.That(prototypes.Index<EntityPrototype>(Web).MapSavable, Is.False, "webs pile up on a saved ship");
        });

        await pair.CleanReturnAsync();
    }

    private static EntityUid NewWeb(IEntityManager entMan, TestMapData map, int x, int y)
    {
        return ArachnidTestKit.Place(entMan, map, Web, x, y);
    }

    private static void Move(IEntityManager entMan, TestMapData map, EntityUid uid, int x, int y)
    {
        entMan.System<SharedTransformSystem>().SetCoordinates(uid, new EntityCoordinates(map.Grid.Owner, x + 0.5f, y + 0.5f));
        entMan.System<SharedPhysicsSystem>().WakeBody(uid);
    }
}
