#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Shards;
using Content.Server._WG.Shipyard;
using Content.Server.GameTicking;
using Content.Shared._WG.Shards;
using Content.Shared.Mind;
using Robust.Shared;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Serialization.Markdown.Sequence;
using Robust.Shared.Serialization.Markdown.Value;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Shards;

/// <summary>
/// Zones go to disk and come back whole, stay while somebody is in them, and lose no more than their last minutes when
/// something goes wrong.
/// </summary>
[TestFixture]
public sealed class ShardTest
{
    private const string Kind = "WGShardAsclepiu";

    /// <summary>
    /// Set to a number for a long run of <see cref="ManyTrips"/>. WG_SHARD_HALF then says how big the zone is, and
    /// WG_SHARD_BIG set to 1 gives it a big colony, which takes the full 72.
    /// </summary>
    private const string TripsVariable = "WG_SHARD_TRIPS";

    private static async Task<TestPair> Pair(bool connected = false, int practice = 0, bool rounds = false, int half = 24, bool pausing = false)
    {
        var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true, Connected = connected, DummyTicker = !rounds });
        await pair.Server.WaitPost(() =>
        {
            var cfg = pair.Server.CfgMan;
            cfg.SetCVar(CVars.GameAutoPauseEmpty, pausing);
            cfg.SetCVar(WGShardCVars.PracticeTrips, practice);
            cfg.SetCVar(WGShardCVars.HalfSize, half);
            cfg.SetCVar(WGShardCVars.EmptySeconds, 100000f);
            cfg.SetCVar(WGShardCVars.BlinkMinutes, 0f);
            ShardLoadTest.NoLimits(cfg);
            cfg.SetCVar(WGShardCVars.Enabled, true);
        });
        return pair;
    }

    /// <summary>Deletes the zones a test made, which leaves the server as it was.</summary>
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

    private static async Task<(WGShard Shard, ShardColony Colony)> Colony(TestPair pair, int seed, bool big = false)
    {
        var server = pair.Server;
        var colony = new ShardColony(server);
        WGShard shard = default!;
        await server.WaitPost(() => shard = server.System<WGShardSystem>().Create(Kind, seed));
        await Until(pair, shard, WGShardState.Awake);
        await server.WaitPost(() =>
        {
            colony.Build(shard.Map!.Value);
            if (big)
                colony.BuildMore(shard.Map!.Value);
        });
        await pair.RunTicksSync(300);
        await server.WaitPost(() => colony.Touch(shard.Map!.Value));
        await pair.RunTicksSync(5);
        return (shard, colony);
    }

    private static async Task Store(TestPair pair, WGShard shard)
    {
        await pair.Server.WaitAssertion(() => Assert.That(pair.Server.System<WGShardSystem>().Store(shard), Is.True));
        await Until(pair, shard, WGShardState.Stored);
        Assert.That(shard.Map, Is.Null);
    }

    private static async Task Wake(TestPair pair, WGShard shard)
    {
        await pair.Server.WaitPost(() => pair.Server.System<WGShardSystem>().Wake(shard));
        await Until(pair, shard, WGShardState.Awake);
    }

    [Test]
    public async Task ComesBackAsItWas()
    {
        await using var pair = await Pair(half: 72);
        var (shard, colony) = await Colony(pair, 20261231);
        var things = colony.Things(shard.Map!.Value);
        var state = colony.State(shard.Map.Value);
        Assert.Multiple(() =>
        {
            // If these don't hold, the hut isn't what the test thinks it is.
            Assert.That(state["lit"], Is.EqualTo("1"));
            Assert.That(state["moles in the pipes"], Is.EqualTo("50"));
            Assert.That(state["pipe networks"], Is.Not.Empty.And.Not.Contains(","));
            Assert.That(state["room air"], Does.Contain("warm, its own"));
            Assert.That(state["button opens"], Is.EqualTo("BlastDoor"));
        });

        await Store(pair, shard);
        await Wake(pair, shard);
        await pair.RunTicksSync(2);
        Assert.That(ShardColony.Difference(things, colony.Things(shard.Map!.Value)), Is.Empty);
        await pair.RunTicksSync(60);
        Assert.That(colony.State(shard.Map.Value), Is.EqualTo(state));
        await Return(pair);
    }

    /// <summary>A blink changes nothing in the zone, and only the newest files are kept.</summary>
    [Test]
    public async Task BlinkLeavesTheZoneAsItIs()
    {
        await using var pair = await Pair();
        var server = pair.Server;
        await server.WaitPost(() => server.CfgMan.SetCVar(WGShardCVars.KeepFiles, 2));
        var (shard, colony) = await Colony(pair, 5);
        var map = shard.Map!.Value;
        var state = colony.State(map);
        for (var i = 0; i < 3; i++)
        {
            await server.WaitAssertion(() => Assert.That(server.System<WGShardSystem>().Blink(shard), Is.True));
            await Until(pair, shard, WGShardState.Awake);
        }

        var disk = server.ResolveDependency<IResourceManager>().UserData;
        Assert.Multiple(() =>
        {
            Assert.That(shard.Map, Is.EqualTo(map));
            Assert.That(shard.Files, Has.Count.EqualTo(2));
            Assert.That(disk.DirectoryEntries(new ResPath("/shards") / shard.Id.ToString("N")), Is.EquivalentTo(shard.Files));
            Assert.That(colony.State(map), Is.EqualTo(state));
            Assert.That(colony.On(map).Where(server.EntMan.HasComponent<WGSavedPipeGasComponent>), Is.Empty, "Gas noted for a save would be added twice by the next.");
        });

        await Store(pair, shard);
        await Wake(pair, shard);
        await pair.RunTicksSync(60);
        Assert.That(colony.State(shard.Map!.Value)["moles in the pipes"], Is.EqualTo(state["moles in the pipes"]));
        await Return(pair);
    }

    [Test]
    public async Task StaysWhileSomebodyIsThere()
    {
        await using var pair = await Pair(connected: true);
        var server = pair.Server;
        var shards = server.System<WGShardSystem>();
        var transform = server.System<SharedTransformSystem>();
        var home = await pair.CreateTestMap();
        WGShard shard = default!;
        EntityUid body = default;
        EntityUid ghost = default;
        await server.WaitPost(() => shard = shards.Create(Kind, 3));
        await Until(pair, shard, WGShardState.Awake);
        await server.WaitPost(() =>
        {
            body = server.EntMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(shard.Map!.Value, default));
            server.PlayerMan.SetAttachedEntity(pair.Player!, body);
            server.CfgMan.SetCVar(WGShardCVars.EmptySeconds, 2f);
        });
        await pair.RunTicksSync(300);
        await server.WaitAssertion(() =>
        {
            Assert.That(shard.State, Is.EqualTo(WGShardState.Awake));
            Assert.That(shards.Store(shard), Is.False);
        });

        // A ghost looking on keeps nothing awake, and isn't deleted with the zone.
        await server.WaitPost(() =>
        {
            transform.SetCoordinates(body, home.GridCoords);
            ghost = server.EntMan.SpawnAttachedTo("MobObserver", new EntityCoordinates(shard.Map!.Value, default));
            server.PlayerMan.SetAttachedEntity(pair.Player!, ghost);
        });
        await Until(pair, shard, WGShardState.Stored);
        Assert.Multiple(() =>
        {
            Assert.That(server.EntMan.Deleted(ghost), Is.False);
            Assert.That(server.EntMan.Deleted(body), Is.False);
            Assert.That(pair.Player!.AttachedEntity, Is.EqualTo(ghost));
        });
        await Return(pair);
    }

    /// <summary>A ship that stands in a zone is a grid of its own. Its pipes keep their gas as well.</summary>
    [Test]
    public async Task AShipInAZoneKeepsItsGas()
    {
        await using var pair = await Pair();
        var server = pair.Server;
        var colony = new ShardColony(server);
        WGShard shard = default!;
        await server.WaitPost(() => shard = server.System<WGShardSystem>().Create(Kind, 8));
        await Until(pair, shard, WGShardState.Awake);
        await server.WaitPost(() => colony.Land(shard.Map!.Value));
        await pair.RunTicksSync(60);
        await server.WaitPost(() => colony.Touch(shard.Map!.Value));
        var before = colony.State(shard.Map!.Value);
        Assert.That(before["moles in the pipes"], Is.EqualTo("50"));

        await Store(pair, shard);
        await Wake(pair, shard);
        await pair.RunTicksSync(60);
        var after = colony.State(shard.Map!.Value);
        Assert.That(after["pipe networks"], Is.EqualTo(before["pipe networks"]));
        Assert.That(after["moles in the pipes"], Is.EqualTo("50"));
        await Return(pair);
    }

    /// <summary>The body of somebody who has left has nobody at its keys. It is sent out of a deleted zone all the same.</summary>
    [Test]
    public async Task DeletingSendsBodiesOut()
    {
        await using var pair = await Pair();
        var server = pair.Server;
        var shards = server.System<WGShardSystem>();
        var home = await pair.CreateTestMap();
        WGShard shard = default!;
        EntityUid body = default;
        await server.WaitPost(() => shard = shards.Create(Kind, 6));
        await Until(pair, shard, WGShardState.Awake);
        await server.WaitPost(() =>
        {
            var minds = server.System<SharedMindSystem>();
            body = server.EntMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(shard.Map!.Value, default));
            minds.TransferTo(minds.CreateMind(null, "Somebody"), body);
            shards.Delete(shard);
        });
        await Until(pair, () => shard.State == WGShardState.Gone, "the zone is deleted");
        Assert.That(server.EntMan.Deleted(body), Is.False);
        Assert.That(server.EntMan.GetComponent<TransformComponent>(body).MapUid, Is.EqualTo(home.MapUid));
        await Return(pair);
    }

    /// <summary>A zone somebody wants while it is being saved doesn't go at all.</summary>
    [Test]
    public async Task TurnsRoundWhenWanted()
    {
        await using var pair = await Pair();
        var shards = pair.Server.System<WGShardSystem>();
        WGShard shard = default!;
        await pair.Server.WaitPost(() => shard = shards.Create(Kind, 9));
        await Until(pair, shard, WGShardState.Awake);
        var map = shard.Map;
        await pair.Server.WaitPost(() => shards.Store(shard));
        await pair.RunTicksSync(5);
        Assert.That(shard.State, Is.EqualTo(WGShardState.Leaving));
        await pair.Server.WaitPost(() => shards.Wake(shard));
        await Until(pair, shard, WGShardState.Awake);
        Assert.Multiple(() =>
        {
            Assert.That(shard.Map, Is.EqualTo(map));
            Assert.That(shard.File, Is.Not.Null);
            Assert.That(pair.Server.EntMan.GetComponent<MetaDataComponent>(map!.Value).EntityPaused, Is.False);
        });
        await Return(pair);
    }

    /// <summary>
    /// A new round deletes every map, and what was awake is saved before that. One that somebody deletes by hand is as it
    /// was when it was last saved.
    /// </summary>
    [Test]
    public async Task ARoundRestartKeepsEverything()
    {
        await using var pair = await Pair(connected: true, rounds: true);
        var server = pair.Server;
        var (shard, colony) = await Colony(pair, 77);
        await server.WaitPost(() => server.System<WGShardSystem>().Blink(shard));
        await Until(pair, shard, WGShardState.Awake);
        Dictionary<string, int> things = default!;
        WGShard unsaved = default!;
        await server.WaitPost(() =>
        {
            colony.Put(shard.Map!.Value, "Wrench", 1, 1);
            unsaved = server.System<WGShardSystem>().Create(Kind, 78);
        });
        await pair.RunTicksSync(5);
        await server.WaitPost(() =>
        {
            things = colony.Things(shard.Map!.Value);
            server.System<GameTicker>().RestartRound();
        });
        await pair.RunTicksSync(5);
        Assert.Multiple(() =>
        {
            Assert.That(shard.State, Is.EqualTo(WGShardState.Stored));
            Assert.That(unsaved.State, Is.EqualTo(WGShardState.Gone));
        });

        await Wake(pair, shard);
        await pair.RunTicksSync(2);
        Assert.That(ShardColony.Difference(things, colony.Things(shard.Map!.Value)), Is.Empty);

        await server.WaitPost(() =>
        {
            colony.Put(shard.Map!.Value, "Wrench", 2, 1);
            server.EntMan.DeleteEntity(shard.Map!.Value);
        });
        await Until(pair, shard, WGShardState.Stored);
        Assert.That(shard.Map, Is.Null);
        await Wake(pair, shard);
        await pair.RunTicksSync(2);
        Assert.That(ShardColony.Difference(things, colony.Things(shard.Map!.Value)), Is.Empty);
        await Return(pair);
    }

    /// <summary>A file that was cut short is refused as a whole. The zone stays on disk and nothing of it is left about.</summary>
    [Test]
    public async Task ACutFileIsRefused()
    {
        await using var pair = await Pair();
        var server = pair.Server;
        var (shard, _) = await Colony(pair, 12);
        await Store(pair, shard);
        var disk = server.ResolveDependency<IResourceManager>().UserData;
        var path = new ResPath("/shards") / shard.Id.ToString("N") / shard.File!;
        byte[] whole;
        await using (var file = disk.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            using var copy = new MemoryStream();
            await file.CopyToAsync(copy);
            whole = copy.ToArray();
        }

        var before = server.EntMan.EntityCount;
        var failure = pair.ServerLogHandler.FailureLevel;
        pair.ServerLogHandler.FailureLevel = LogLevel.Fatal;
        // The last few bytes only close the file. Without them everything up to the mark can still be read, and that is whole.
        foreach (var length in new[] { 0, 1000, whole.Length / 2, whole.Length - 200 })
        {
            await using (var file = disk.Open(path, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                await file.WriteAsync(whole.AsMemory(0, length));
            }

            await server.WaitPost(() => server.System<WGShardSystem>().Wake(shard));
            await Until(pair, () => !shard.Busy, "the load is over");
            Assert.Multiple(() =>
            {
                Assert.That(shard.Fault, Is.Not.Null, $"{length} of {whole.Length} bytes were taken for a whole file.");
                Assert.That(shard.State, Is.EqualTo(WGShardState.Stored));
                Assert.That(shard.Map, Is.Null);
                Assert.That(server.EntMan.EntityCount, Is.EqualTo(before));
            });
        }

        pair.ServerLogHandler.FailureLevel = failure;
        await using (var file = disk.Open(path, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            await file.WriteAsync(whole);
        }

        await Wake(pair, shard);
        await Return(pair);
    }

    /// <summary>An update takes away an item, a crate, a floor and a component that the colony had.</summary>
    [Test]
    public async Task LosesOnlyWhatTheGameNoLongerHas()
    {
        await using var pair = await Pair();
        var server = pair.Server;
        var (shard, colony) = await Colony(pair, 99);
        var before = colony.Things(shard.Map!.Value);
        await Store(pair, shard);

        var disk = server.ResolveDependency<IResourceManager>().UserData;
        var path = new ResPath("/shards") / shard.Id.ToString("N") / shard.File!;
        var data = WGShardWriter.Read(disk.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read));
        foreach (var group in data.Get<SequenceDataNode>("entities").Cast<MappingDataNode>())
        {
            var proto = group.Get<ValueDataNode>("proto").Value;
            if (proto is "Wrench" or "CrateGenericSteel")
                group["proto"] = new ValueDataNode("WGGone" + proto);

            if (proto == "Paper")
            {
                foreach (var paper in group.Get<SequenceDataNode>("entities").Cast<MappingDataNode>())
                {
                    paper.Get<SequenceDataNode>("components").Add(new MappingDataNode { { "type", new ValueDataNode("WGGonePart") } });
                }
            }
        }

        var floors = data.Get<MappingDataNode>("tilemap");
        var steel = floors.Single(floor => ((ValueDataNode) floor.Value).Value == "FloorSteel").Key;
        floors[steel] = new ValueDataNode("WGGoneFloor");
        var things = data.Get<SequenceDataNode>("entities");
        data.Remove("entities");

        using (var writer = new WGShardWriter(disk.Open(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None)))
        {
            writer.Add(things);
            writer.Finish(data, new MappingDataNode());
            await writer.Written;
        }

        await Wake(pair, shard);
        await pair.RunTicksSync(2);
        var after = colony.Things(shard.Map!.Value);
        var lost = before.Where(thing => !after.ContainsKey(thing.Key)).Select(thing => thing.Key.Split(' ')[0]).ToList();
        var screwdriver = colony.On(shard.Map.Value).Single(uid => colony.Proto(uid) == "Screwdriver");
        var crate = before.Keys.Single(thing => thing.StartsWith("CrateGenericSteel"));
        Assert.Multiple(() =>
        {
            Assert.That(lost, Is.EquivalentTo(new[] { "Wrench", "CrateGenericSteel", "Screwdriver" }));
            Assert.That(after.Keys.Single(thing => thing.StartsWith("Screwdriver")).Split(' ')[2], Is.EqualTo(crate.Split(' ')[2]),
                "What the crate held lies where the crate stood.");
            Assert.That(server.EntMan.GetComponent<PhysicsComponent>(screwdriver).CanCollide, Is.True);
            Assert.That(after.Keys, Has.Some.Contains("'the stone hums'"));
        });
        await Return(pair);
    }

    /// <summary>
    /// The server practises before it does anything else, and nothing of that is left. It does so with nobody on it, though
    /// an empty server stands still by default.
    /// </summary>
    [Test]
    public async Task PractisesFirst()
    {
        await using var pair = await Pair(practice: 2, pausing: true);
        Assert.That(pair.Server.CfgMan.GetCVar(CVars.GameAutoPauseEmpty), Is.False);
        var server = pair.Server;
        var shards = server.System<WGShardSystem>();
        WGShard shard = default!;
        await server.WaitPost(() => shard = shards.Create(Kind, 4));
        await pair.RunTicksSync(3);
        Assert.That(shards.Ready, Is.False);
        Assert.That(shard.State, Is.EqualTo(WGShardState.Queued));
        await Until(pair, shard, WGShardState.Awake);
        var maps = 0;
        await server.WaitPost(() => maps = server.EntMan.Count<WGShardComponent>());
        Assert.Multiple(() =>
        {
            Assert.That(shards.Ready, Is.True);
            Assert.That(maps, Is.EqualTo(1));
            Assert.That(server.ResolveDependency<IResourceManager>().UserData.DirectoryEntries(new ResPath("/shards")), Has.None.EqualTo(Guid.Empty.ToString("N")));
        });
        await Return(pair);
    }

    /// <summary>
    /// Trip after trip nothing changes and nothing is left behind. What each one cost goes to shard-trips.txt beside the
    /// test binaries.
    /// </summary>
    [Test]
    public async Task ManyTrips()
    {
        var many = int.TryParse(Environment.GetEnvironmentVariable(TripsVariable), out var asked);
        var trips = many ? asked : 4;
        var half = int.TryParse(Environment.GetEnvironmentVariable("WG_SHARD_HALF"), out var wanted) ? wanted : many ? 72 : 24;
        await using var pair = await Pair(practice: many ? 12 : 0, half: half);
        var server = pair.Server;
        var start = server.EntMan.EntityCount;
        var (shard, colony) = await Colony(pair, 7, Environment.GetEnvironmentVariable("WG_SHARD_BIG") == "1");
        var things = colony.Things(shard.Map!.Value);
        var watch = server.System<ShardWatchSystem>();
        var differences = new List<string>();
        watch.Stopped = stopped => things = colony.Things(stopped.Map!.Value);
        watch.Woken = woken => differences.Add(ShardColony.Difference(things, colony.Things(woken.Map!.Value)));
        var said = new List<string> { $"{DateTime.Now:HH:mm} {trips} trips, half {half}, {things.Values.Sum()} things" };
        var done = 0;
        await server.WaitAssertion(() => Assert.That(server.System<WGShardSystem>().Travel(shard, trips, (travelled, trip) =>
        {
            done = trip;
            said.Add($"{trip}: " + string.Join(" | ", travelled.Work.Where(work => work.Key != WGShardPhase.Make).Select(work => $"{work.Key} {work.Value}")) +
                     (trip % 10 == 1 ? $" | {GC.GetTotalMemory(false) / (1024 * 1024)} MB in use" : ""));
        }), Is.True));
        for (var i = 0; i < trips; i++)
        {
            await Until(pair, () => done > i || !shard.Busy, $"trip {i + 1} is over");
        }

        await Until(pair, shard, WGShardState.Awake);
        await File.WriteAllLinesAsync(Path.Combine(TestContext.CurrentContext.TestDirectory, "shard-trips.txt"), said);
        watch.Stopped = null;
        watch.Woken = null;
        Assert.That(done, Is.EqualTo(trips));
        Assert.That(differences, Has.Count.EqualTo(trips));
        Assert.That(differences.Where(difference => difference != ""), Is.Empty);
        await Store(pair, shard);
        Assert.That(server.EntMan.EntityCount, Is.EqualTo(start));
        await Return(pair);
    }

    /// <summary>Hears of a zone in the very moment it stops or wakes, before anything in it can move.</summary>
    public sealed class ShardWatchSystem : EntitySystem
    {
        public Action<WGShard>? Stopped;
        public Action<WGShard>? Woken;

        public override void Initialize()
        {
            SubscribeLocalEvent<WGShardStateChangedEvent>(OnChanged);
        }

        private void OnChanged(ref WGShardStateChangedEvent args)
        {
            if (args.Shard.State == WGShardState.Leaving)
                Stopped?.Invoke(args.Shard);
            else if (args is { Shard.State: WGShardState.Awake, Old: WGShardState.Building })
                Woken?.Invoke(args.Shard);
        }
    }
}
