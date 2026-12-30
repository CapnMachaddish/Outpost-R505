#nullable enable
using Content.Server._WG.RaceArachnid;
using Content.Server._WG.RaceArachnid.WordWeb;
using Content.Shared.Examine;
using Content.Shared.Paper;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.RaceArachnid;

/// <summary>Words hang across a wall or a doorway, read as they were written, and tear when walked through.</summary>
[TestFixture]
[TestOf(typeof(WGWordWebSystem))]
public sealed class WordWebTest
{
    // Walls at (2, 1) and (4, 1) leave a doorway at (3, 1).
    private static readonly Vector2i Doorway = new(3, 1);
    private static readonly Vector2i Wall = new(2, 1);

    [Test]
    public async Task HangsAndTears()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await ArachnidTestKit.Deck(pair);
        var system = server.System<WGWordWebSystem>();

        Entity<WGWordWeaverComponent> spider = default;
        EntityUid human = default, silk = default;
        await server.WaitAssertion(() =>
        {
            ArachnidTestKit.Place(entMan, map, "WallSolid", 2, 1);
            ArachnidTestKit.Place(entMan, map, "WallSolid", 4, 1);
            var uid = ArachnidTestKit.PlaceBody(entMan, map, ArachnidTestKit.Arachnid, 3, 2);
            spider = (uid, entMan.GetComponent<WGWordWeaverComponent>(uid));
            human = ArachnidTestKit.PlaceBody(entMan, map, "MobHuman", 3, 4);

            Assert.That(system.TryWeave(spider, map.Grid, Doorway, "Welcome"), Is.False, "woven without silk");
            silk = ArachnidTestKit.GiveSilk(entMan, uid, 12);
            Assert.That(system.CanWeave(spider, map.Grid, new Vector2i(3, 3)), Is.False, "hung in the open");
            Assert.That(system.CanWeave(spider, map.Grid, new Vector2i(0, 0)), Is.False, "hung out of reach");
            Assert.That(system.TryWeave(spider, map.Grid, Doorway, "   "), Is.False, "wove nothing");
            Assert.That(system.TryWeave(spider, map.Grid, Doorway, "[color=red]Wel\ncome[/color] " + new string('x', 80)), Is.True);
        });
        await pair.RunSeconds(8);

        await server.WaitAssertion(() => Assert.That(server.System<WGSilkWebSystem>().HasWeb(map.Grid, Doorway), Is.False, "woven too early"));
        await pair.RunSeconds(3);

        EntityUid web = default;
        await server.WaitAssertion(() =>
        {
            web = Find(entMan);
            var text = entMan.GetComponent<WGWordWebComponent>(web).Text;
            Assert.That(text, Has.Length.EqualTo(60));
            Assert.That(text, Does.StartWith("Wel come x"));
            Assert.That(ArachnidTestKit.Left(entMan, silk), Is.EqualTo(7));
            Assert.That(system.CanWeave(spider, map.Grid, Doorway), Is.False, "two webs in one doorway");

            var seen = new ExaminedEvent(new FormattedMessage(), web, human, false, false);
            entMan.EventBus.RaiseLocalEvent(web, seen);
            Assert.That(seen.GetTotalMessage().ToString(), Does.Contain("Wel come x"));

            entMan.System<SharedTransformSystem>().SetCoordinates(human, new EntityCoordinates(map.Grid.Owner, 3.5f, 1.5f));
            entMan.System<SharedPhysicsSystem>().WakeBody(human);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() => Assert.That(entMan.Deleted(web), Is.True, "someone walked through it and it held"));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HangsOnABareWall()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await ArachnidTestKit.Deck(pair);
        var system = server.System<WGWordWebSystem>();

        await server.WaitAssertion(() =>
        {
            ArachnidTestKit.Place(entMan, map, "WallSolid", 2, 1);
            ArachnidTestKit.Place(entMan, map, "Window", 1, 2);
            var uid = ArachnidTestKit.PlaceBody(entMan, map, ArachnidTestKit.Arachnid, 2, 2);
            Entity<WGWordWeaverComponent> spider = (uid, entMan.GetComponent<WGWordWeaverComponent>(uid));
            ArachnidTestKit.GiveSilk(entMan, uid, 5);
            Assert.That(system.CanWeave(spider, map.Grid, Wall), Is.True);
            Assert.That(system.CanWeave(spider, map.Grid, new Vector2i(1, 2)), Is.False, "hung on a window");

            // Whoever can't write on paper can't write in silk.
            entMan.AddComponent<BlockWritingComponent>(uid);
            Assert.That(system.CanWeave(spider, map.Grid, Wall), Is.False);
            entMan.RemoveComponent<BlockWritingComponent>(uid);

            ArachnidTestKit.Place(entMan, map, "PosterLegitWorkForAFuture", 2, 1);
            Assert.That(system.CanWeave(spider, map.Grid, Wall), Is.False, "hung over a poster");
        });

        await pair.CleanReturnAsync();
    }

    private static EntityUid Find(IEntityManager entMan)
    {
        var query = entMan.EntityQueryEnumerator<WGWordWebComponent>();
        Assert.That(query.MoveNext(out var uid, out _), Is.True, "nothing was woven");
        return uid;
    }
}
