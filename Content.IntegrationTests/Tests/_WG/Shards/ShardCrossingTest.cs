#nullable enable
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Shards;
using Content.Server._WG.Shards.Load;
using Content.Shared._WG.Shards;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Mind;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Stacks;
using Robust.Server.Player;
using Robust.Shared;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Shards;

/// <summary>People go from one zone to another with what they carry. Whenever the server dies, all of it is there once.</summary>
[TestFixture]
public sealed class ShardCrossingTest
{
    private const string Kind = "WGShardAsclepiu";
    private const string Stop = "WGShardTestStop";
    private const string Carried = "Wrench";
    private const string Left = "Crowbar";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: wgShardKind
  id: {Stop}
  keeps: People
  source: !type:WGShardPlanetSource
    planet: WGAsclepiuSurface
";

    private static async Task<TestPair> Pair()
    {
        var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true, Connected = true, DummyTicker = true });
        await pair.Server.WaitPost(() =>
        {
            var cfg = pair.Server.CfgMan;
            cfg.SetCVar(CVars.GameAutoPauseEmpty, false);
            cfg.SetCVar(WGShardCVars.PracticeTrips, 0);
            cfg.SetCVar(WGShardCVars.HalfSize, 16);
            cfg.SetCVar(WGShardCVars.EmptySeconds, 100000f);
            cfg.SetCVar(WGShardCVars.BlinkMinutes, 0f);
            ShardLoadTest.NoLimits(cfg);
            cfg.SetCVar(WGShardCVars.Enabled, true);
        });
        return pair;
    }

    private static async Task Return(TestPair pair)
    {
        var shards = pair.Server.System<WGShardSystem>();
        await pair.Server.WaitPost(() =>
        {
            foreach (var shard in shards.Shards.ToList())
            {
                shards.Delete(shard);
            }
        });
        await Until(pair, () => shards.Shards.Count == 0, "the zones are deleted");

        // The next test clears the server thing by thing, and a body doesn't take that well.
        await pair.Server.WaitPost(() =>
        {
            var bodies = new List<EntityUid>();
            var query = pair.Server.EntMan.AllEntityQueryEnumerator<HumanoidAppearanceComponent>();
            while (query.MoveNext(out var body, out _))
            {
                bodies.Add(body);
            }

            bodies.ForEach(body => pair.Server.EntMan.DeleteEntity(body));
        });
        await pair.CleanReturnAsync();
    }

    private static async Task Until(TestPair pair, Func<bool> done, string what)
    {
        for (var i = 0; i < 6000; i++)
        {
            if (done())
                return;

            await pair.RunTicksSync(3);
        }

        Assert.Fail($"Waited too long until {what}.");
    }

    private static async Task Until(TestPair pair, WGShard shard, WGShardState state)
    {
        await Until(pair, () => shard.State == state && !shard.Busy || shard.Fault != null, $"the zone is {state}");
        Assert.That(shard.Fault, Is.Null);
    }

    private static async Task<WGShard> Zone(TestPair pair, int seed, string kind = Kind)
    {
        WGShard shard = default!;
        await pair.Server.WaitPost(() => shard = pair.Server.System<WGShardSystem>().Create(kind, seed));
        await Until(pair, shard, WGShardState.Awake);
        return shard;
    }

    private static async Task Blink(TestPair pair, WGShard shard)
    {
        await pair.Server.WaitAssertion(() => Assert.That(pair.Server.System<WGShardSystem>().Blink(shard), Is.True));
        await Until(pair, shard, WGShardState.Awake);
    }

    private static EntityCoordinates At(WGShard shard, float x, float y) => new(shard.Map!.Value, new Vector2(x + 0.5f, y + 0.5f));

    /// <summary>The player of this pair, in a body with something in hand.</summary>
    private static EntityUid Person(TestPair pair, WGShard shard)
    {
        var server = pair.Server;
        var body = server.EntMan.SpawnAttachedTo("MobHuman", At(shard, 2, 2));
        server.System<SharedHandsSystem>().TryPickupAnyHand(body, server.EntMan.SpawnAttachedTo(Carried, At(shard, 2, 2)));
        server.System<SharedHandsSystem>().TryPickupAnyHand(body, server.EntMan.SpawnAttachedTo("SheetSteel10", At(shard, 2, 2)));
        var minds = server.System<SharedMindSystem>();
        var user = server.ResolveDependency<IPlayerManager>().Sessions.Single().UserId;
        minds.TransferTo(minds.GetOrCreateMind(user), body, ghostCheckOverride: true, createGhost: false);
        return body;
    }

    /// <summary>How much there is in some zones of what this test spawns: bodies, wrenches, crowbars and steel.</summary>
    private static (int People, int Carried, int Left, int Steel) Count(TestPair pair, params WGShard[] zones)
    {
        var ents = pair.Server.EntMan;
        var maps = zones.Select(zone => zone.Map).ToHashSet();
        var (people, carried, left, steel) = (0, 0, 0, 0);
        var query = ents.AllEntityQueryEnumerator<TransformComponent, MetaDataComponent>();
        while (query.MoveNext(out var uid, out var xform, out var meta))
        {
            if (!maps.Contains(xform.MapUid))
                continue;

            people += ents.HasComponent<HumanoidAppearanceComponent>(uid) ? 1 : 0;
            carried += meta.EntityPrototype?.ID == Carried ? 1 : 0;
            left += meta.EntityPrototype?.ID == Left ? 1 : 0;
            steel += ents.TryGetComponent(uid, out StackComponent? stack) && stack.StackTypeId == "Steel" ? stack.Count : 0;
        }

        return (people, carried, left, steel);
    }

    /// <summary>The server dies, starts again, and everything on disk is loaded.</summary>
    private static async Task<WGShard[]> KillAndWake(TestPair pair)
    {
        var shards = pair.Server.System<WGShardSystem>();
        await pair.Server.WaitPost(() =>
        {
            var minds = pair.Server.System<SharedMindSystem>();
            foreach (var session in pair.Server.ResolveDependency<IPlayerManager>().Sessions)
            {
                if (minds.TryGetMind(session.UserId, out var mind))
                    minds.WipeMind(mind.Value);
            }

            shards.Killed();
        });
        await Until(pair, () => shards.Listed, "the list is read");
        var zones = shards.Shards.ToArray();
        foreach (var zone in zones)
        {
            await pair.Server.WaitPost(() => shards.Wake(zone));
            await Until(pair, zone, WGShardState.Awake);
        }

        return zones;
    }

    /// <summary>
    /// Somebody takes things along and leaves some of them, and then both zones are saved. The server dies after so many
    /// ticks of that.
    /// </summary>
    [Test]
    public async Task EverythingIsThereOnce([Values(0, 1, 4, 8, 14, 22, 35, 400)] int ticks)
    {
        await using var pair = await Pair();
        var server = pair.Server;
        var shards = server.System<WGShardSystem>();
        var home = await Zone(pair, 41);
        var wild = await Zone(pair, 42);
        EntityUid body = default;
        await server.WaitPost(() =>
        {
            server.EntMan.SpawnAttachedTo(Left, At(home, -3, -3));
            body = Person(pair, home);
        });
        await Blink(pair, home);
        await Blink(pair, wild);
        Assert.That(Count(pair, home, wild), Is.EqualTo((1, 1, 1, 10)));

        await server.WaitAssertion(() =>
        {
            Assert.That(shards.Cross(body, wild, At(wild, 0, 0)), Is.True);
            Assert.That(server.EntMan.GetComponent<TransformComponent>(body).MapUid, Is.EqualTo(wild.Map));

            // Three of ten stay on the ground there, which makes a new thing that no file has seen.
            var steel = server.System<SharedHandsSystem>().EnumerateHeld(body).Single(held => server.EntMan.HasComponent<StackComponent>(held));
            Assert.That(server.System<SharedStackSystem>().Split(steel, 3, At(wild, 5, 5)), Is.Not.Null);
            Assert.That(shards.Blink(wild), Is.True);
        });
        await pair.RunTicksSync(ticks);
        if (ticks == 400)
            Assert.That(home.Tied, Is.Empty, "they are saved and loose again");

        var zones = await KillAndWake(pair);
        Assert.That(zones, Has.Length.EqualTo(2));
        Assert.That(Count(pair, zones), Is.EqualTo((1, 1, 1, 10)));
        await Return(pair);
    }

    /// <summary>By way of a place of which only the people are saved.</summary>
    [Test]
    public async Task PeopleAreSavedWhereTheGroundIsNot()
    {
        await using var pair = await Pair();
        var server = pair.Server;
        var shards = server.System<WGShardSystem>();
        var home = await Zone(pair, 43);
        var stop = await Zone(pair, 44, Stop);
        EntityUid body = default;
        await server.WaitPost(() => body = Person(pair, home));
        await Blink(pair, home);
        await server.WaitAssertion(() =>
        {
            Assert.That(shards.Cross(body, stop, At(stop, 0, 0)), Is.True);
            server.EntMan.SpawnAttachedTo(Left, At(stop, 1, 1));
            Assert.That(shards.Store(stop), Is.False, "it stays up");
        });
        await Blink(pair, home);
        Assert.That(home.Tied, Is.Empty);

        var zones = await KillAndWake(pair);
        Assert.That(zones, Has.Length.EqualTo(2));
        Assert.That(Count(pair, zones), Is.EqualTo((1, 1, 0, 10)), "what lay on its ground is gone");
        Assert.That(Count(pair, zones.Single(zone => zone.Id == stop.Id)), Is.EqualTo((1, 1, 0, 10)));
        await Return(pair);
    }

    /// <summary>A zone somebody left for a place like that waits for its next save, but not for long where memory is short.</summary>
    [Test]
    public async Task AnEmptyZoneWaitsLessOnABusyServer()
    {
        await using var pair = await Pair();
        var server = pair.Server;
        var shards = server.System<WGShardSystem>();
        var home = await Zone(pair, 45);
        var stop = await Zone(pair, 46, Stop);
        EntityUid body = default;
        await server.WaitPost(() =>
        {
            body = Person(pair, home);
            var rider = server.EntMan.SpawnAttachedTo("MobHuman", At(home, 2, 2));
            var minds = server.System<SharedMindSystem>();
            minds.TransferTo(minds.CreateMind(null), rider, createGhost: false);
            server.System<SharedTransformSystem>().SetCoordinates(rider, new EntityCoordinates(body, Vector2.Zero));
            Assert.That((shards.CountPeople(home), shards.PeopleIn(home.Map!.Value).Count), Is.EqualTo((2, 1)), "two people, of whom one carries the other");
            Assert.That(shards.BodiesIn(home.Map!.Value), Is.EquivalentTo(new[] { body, rider }));

            server.CfgMan.SetCVar(WGShardCVars.BlinkMinutes, 600f);
            shards.SoonestSave = TimeSpan.FromSeconds(2);
        });
        await pair.RunTicksSync(30);
        await server.WaitAssertion(() =>
        {
            Assert.That(shards.Cross(body, stop, At(stop, 0, 0)), Is.True);
            server.CfgMan.SetCVar(WGShardCVars.EmptySeconds, 1f);
        });
        await pair.RunTicksSync(240);
        Assert.That(home.State, Is.EqualTo(WGShardState.Awake), "it waits");
        await server.WaitPost(() =>
        {
            // A setting that is changed meanwhile counts from now on.
            server.CfgMan.SetCVar(WGShardCVars.BlinkMinutes, 10f);
            server.System<WGShardLoadSystem>().Ask(WGShardLoadStep.StoreSoon);
        });
        await Until(pair, home, WGShardState.Stored);
        Assert.That(stop.File, Is.Not.Null, "who left it is saved with it");
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(WGShardCVars.BlinkMinutes, 0f);
            shards.SoonestSave = TimeSpan.FromMinutes(1);
        });
        await Return(pair);
    }

    /// <summary>Somebody left by way of a place that is no zone, and where they came from went to disk before they arrived.</summary>
    [Test]
    public async Task AZoneOnDiskHoldsNobodyUp()
    {
        await using var pair = await Pair();
        var server = pair.Server;
        var shards = server.System<WGShardSystem>();
        var home = await Zone(pair, 47);
        var wild = await Zone(pair, 48);
        var map = await pair.CreateTestMap();
        EntityUid body = default;
        await server.WaitPost(() => body = Person(pair, home));
        await Blink(pair, home);
        await server.WaitPost(() => server.System<SharedTransformSystem>().SetCoordinates(body, map.GridCoords));
        await server.WaitAssertion(() => Assert.That(shards.Store(home), Is.True));
        await Until(pair, home, WGShardState.Stored);
        await server.WaitPost(() => server.System<SharedTransformSystem>().SetCoordinates(body, At(wild, 0, 0)));
        Assert.That(wild.Tied, Is.Empty);
        await Blink(pair, wild);

        var zones = await KillAndWake(pair);
        Assert.That(Count(pair, zones).People, Is.EqualTo(1));
        Assert.That(Count(pair, zones.Single(zone => zone.Id == wild.Id)).People, Is.EqualTo(1));
        await Return(pair);
    }

    /// <summary>Two zones are being saved, each by itself, when somebody gets from one to the other. Neither file may count.</summary>
    [Test]
    public async Task TwoSavesAtOnceBothStartOver()
    {
        await using var pair = await Pair();
        var server = pair.Server;
        var shards = server.System<WGShardSystem>();
        var home = await Zone(pair, 49);
        var wild = await Zone(pair, 50);
        EntityUid body = default;
        await server.WaitPost(() => body = Person(pair, home));
        await Blink(pair, home);
        await Blink(pair, wild);

        // Every change to the list from here on, by the zones it is about.
        var write = shards.WriteRows;
        var written = new ConcurrentQueue<HashSet<Guid>>();
        var (homeFile, wildFile) = (home.File, wild.File);
        await server.WaitAssertion(() =>
        {
            shards.WriteRows = rows =>
            {
                written.Enqueue(rows.Select(row => row.Id).ToHashSet());
                return write(rows);
            };
            Assert.That(shards.Blink(home), Is.True);
            Assert.That(shards.Blink(wild), Is.True);
        });
        await Until(pair, () => home.Joint != null && wild.Joint != null, "both are being saved");
        await server.WaitAssertion(() =>
        {
            Assert.That(home.Joint, Is.Not.SameAs(wild.Joint));
            Assert.That(written, Is.Empty, "neither of the two saves counts yet");
            server.System<SharedTransformSystem>().SetCoordinates(body, At(wild, 0, 0));
            Assert.That(home.Joint!.Late, Has.Count.EqualTo(1));
            Assert.That(wild.Joint!.Late, Has.Count.EqualTo(1));
        });
        await Until(pair, () =>
        {
            Assert.That(home.File == homeFile, Is.EqualTo(wild.File == wildFile), "the new file of one counts without that of the other");
            return home is { State: WGShardState.Awake, Joint: null, Busy: false } && wild is { State: WGShardState.Awake, Joint: null, Busy: false };
        }, "both are saved");
        Assert.That(home.File, Is.Not.EqualTo(homeFile));
        Assert.That(written, Is.Not.Empty.And.All.EquivalentTo(new[] { home.Id, wild.Id }), "the first change to the list is the one they make together");
        shards.WriteRows = write;

        var zones = await KillAndWake(pair);
        Assert.That(Count(pair, zones).People, Is.EqualTo(1));
        Assert.That(Count(pair, zones.Single(zone => zone.Id == wild.Id)).People, Is.EqualTo(1));
        await Return(pair);
    }

    /// <summary>A zone that somebody has just left is to be deleted while the database is away. It waits, or they would be in no file.</summary>
    [Test]
    public async Task AZoneIsNotDeletedBeforeWhoLeftItIsSaved()
    {
        await using var pair = await Pair();
        var server = pair.Server;
        var shards = server.System<WGShardSystem>();
        var home = await Zone(pair, 51);
        var wild = await Zone(pair, 52);
        EntityUid body = default;
        await server.WaitPost(() => body = Person(pair, home));
        await Blink(pair, home);
        await Blink(pair, wild);
        var write = shards.WriteRows;
        var failure = pair.ServerLogHandler.FailureLevel;
        await server.WaitAssertion(() =>
        {
            Assert.That(shards.Cross(body, wild, At(wild, 0, 0)), Is.True);
            pair.ServerLogHandler.FailureLevel = LogLevel.Fatal;
            shards.WriteRows = _ => Task.FromException(new InvalidOperationException("For testing"));
            shards.Delete(home);
        });
        await Until(pair, () => home.Fault != null && !home.Busy, "it could not be saved");
        await pair.RunTicksSync(60);
        Assert.That(shards.Shards, Does.Contain(home));
        Assert.That(home.Map, Is.Not.Null, "it is still there");
        await server.WaitPost(() =>
        {
            shards.WriteRows = write;
            pair.ServerLogHandler.FailureLevel = failure;
        });
        await Until(pair, () => !shards.Shards.Contains(home), "it is deleted after all");

        var zones = await KillAndWake(pair);
        Assert.That(zones, Has.Length.EqualTo(1));
        Assert.That(Count(pair, zones).People, Is.EqualTo(1));
        await Return(pair);
    }

    /// <summary>
    /// The zone is being deleted, and its save with those it is tied to counts already in all but the database's answer. Who
    /// gets out of it then by other means than a gate needs another save.
    /// </summary>
    [Test]
    public async Task WhoLeavesADeletedZoneAtTheLastMomentIsSaved()
    {
        await using var pair = await Pair();
        var server = pair.Server;
        var shards = server.System<WGShardSystem>();
        var transform = server.System<SharedTransformSystem>();
        var home = await Zone(pair, 55);
        var wild = await Zone(pair, 56);
        var third = await Zone(pair, 57);
        EntityUid body = default;
        await server.WaitPost(() => body = Person(pair, home));
        foreach (var zone in new[] { home, wild, third })
        {
            await Blink(pair, zone);
        }

        var write = shards.WriteRows;
        var written = new ConcurrentQueue<HashSet<Guid>>();
        var answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await server.WaitPost(() =>
        {
            transform.SetCoordinates(body, At(wild, 0, 0));
            transform.SetCoordinates(body, At(home, 0, 0));
            shards.WriteRows = async rows =>
            {
                written.Enqueue(rows.Select(row => row.Id).ToHashSet());
                if (written.Count == 1)
                    await answer.Task;
                await write(rows);
            };
            shards.Delete(home);
        });
        await Until(pair, () => written.Count == 1, "the rows are being changed");
        await server.WaitPost(() => transform.SetCoordinates(body, At(third, 0, 0)));
        answer.SetResult();
        await Until(pair, () => !shards.Shards.Contains(home), "it is deleted");
        shards.WriteRows = write;
        Assert.That(written.Skip(1).First(), Is.EquivalentTo(new[] { home.Id, third.Id }), "before it goes it is saved with where they went");

        var zones = await KillAndWake(pair);
        Assert.That(zones, Has.Length.EqualTo(2));
        Assert.That(Count(pair, zones.Single(zone => zone.Id == third.Id)).People, Is.EqualTo(1));
        Assert.That(Count(pair, zones).People, Is.EqualTo(1));
        await Return(pair);
    }

    /// <summary>
    /// The server stops while a zone that somebody has left still waits to be deleted. If they can be saved elsewhere now, it
    /// goes. If not it stays, as its file is the only one they are in.
    /// </summary>
    [Test]
    public async Task StoppingBeforeADeletionCostsNobody([Values] bool works)
    {
        await using var pair = await Pair();
        var server = pair.Server;
        var shards = server.System<WGShardSystem>();
        var home = await Zone(pair, 58);
        var wild = await Zone(pair, 59);
        EntityUid body = default;
        await server.WaitPost(() => body = Person(pair, home));
        await Blink(pair, home);
        await Blink(pair, wild);

        // Zones can be deleted all the while. Only new files can't be made to count.
        var write = shards.WriteRows;
        var failure = pair.ServerLogHandler.FailureLevel;
        pair.ServerLogHandler.FailureLevel = LogLevel.Fatal;
        await server.WaitAssertion(() =>
        {
            Assert.That(shards.Cross(body, wild, At(wild, 0, 0)), Is.True);
            shards.WriteRows = rows => rows.All(row => row.DeletedAt != null) ? write(rows) : Task.FromException(new InvalidOperationException("For testing"));
            shards.Delete(home);
        });
        await Until(pair, () => home.Fault != null && !home.Busy, "it could not be saved");
        await server.WaitPost(() =>
        {
            if (works)
                shards.WriteRows = write;
            shards.SaveAllNow();
            shards.WriteRows = write;
        });
        pair.ServerLogHandler.FailureLevel = failure;

        var zones = await KillAndWake(pair);
        Assert.That(zones.Select(zone => zone.Id), Is.EquivalentTo(works ? new[] { wild.Id } : new[] { home.Id, wild.Id }));
        Assert.That(Count(pair, zones).People, Is.EqualTo(1));
        await Return(pair);
    }

    [Test]
    public async Task SomethingElseInHandIsNotLetGoOf()
    {
        await using var pair = await Pair();
        var server = pair.Server;
        var shards = server.System<WGShardSystem>();
        var pulling = server.System<PullingSystem>();
        var home = await Zone(pair, 53);
        var wild = await Zone(pair, 54);
        EntityUid body = default, other = default;
        await server.WaitAssertion(() =>
        {
            body = Person(pair, home);
            server.System<SharedHandsSystem>().TryDrop(body);
            var crate = server.EntMan.SpawnAttachedTo("CrateGenericSteel", At(home, 3, 2));
            other = server.EntMan.SpawnAttachedTo("CrateGenericSteel", At(wild, 1, 0));
            Assert.That(pulling.TryStartPull(body, crate), Is.True);
            Assert.That(shards.Cross(body, wild, At(wild, 0, 0)), Is.True);
            Assert.That(pulling.TryStartPull(body, other), Is.True);
        });
        await pair.RunTicksSync(30);
        await server.WaitAssertion(() => Assert.That(server.EntMan.GetComponent<PullerComponent>(body).Pulling, Is.EqualTo(other)));
        await Return(pair);
    }

    [Test]
    public async Task NobodyGoesBetweenZonesThatAreBeingSaved()
    {
        await using var pair = await Pair();
        var server = pair.Server;
        var shards = server.System<WGShardSystem>();
        var home = await Zone(pair, 45);
        var wild = await Zone(pair, 46);
        EntityUid body = default, crate = default;
        await server.WaitAssertion(() =>
        {
            body = Person(pair, home);
            server.System<SharedHandsSystem>().TryDrop(body);
            crate = server.EntMan.SpawnAttachedTo("CrateGenericSteel", At(home, 3, 2));
            Assert.That(server.System<PullingSystem>().TryStartPull(body, crate), Is.True);
            Assert.That(shards.Cross(body, wild, At(wild, 0, 0)), Is.True);
            Assert.That(server.EntMan.GetComponent<TransformComponent>(crate).MapUid, Is.EqualTo(wild.Map), "what they pull comes along");
        });
        await pair.RunTicksSync(30);
        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<PullingSystem>().IsPulling(body), Is.True, "and they still have hold of it");
            Assert.That(shards.Blink(home), Is.True);
        });
        await Until(pair, () => wild.Joint != null, "both are being saved");
        await server.WaitAssertion(() => Assert.That(shards.Cross(body, home, At(home, 0, 0)), Is.False));
        await Until(pair, home, WGShardState.Awake);
        await server.WaitAssertion(() => Assert.That(shards.Cross(body, home, At(home, 0, 0)), Is.True));

        // By other means somebody can, and the save starts over.
        await server.WaitAssertion(() => Assert.That(shards.Blink(home), Is.True));
        await Until(pair, () => wild.Joint?.Files.Count > 0, "a file is written");
        await server.WaitPost(() => server.System<SharedTransformSystem>().SetCoordinates(body, At(wild, 0, 0)));
        await Until(pair, home, WGShardState.Awake);
        var zones = await KillAndWake(pair);
        Assert.That(Count(pair, zones).People, Is.EqualTo(1));
        await Return(pair);
    }
}