#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Shards;
using Content.Server.Database;
using Content.Shared._WG.Shards;
using Robust.Shared;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Shards;

/// <summary>
/// The list of zones outlives the server. Whenever the server dies, a zone comes back whole, as it was at its last save or
/// the one before.
/// </summary>
[TestFixture]
public sealed class ShardRegisterTest
{
    private const string Kind = "WGShardAsclepiu";

    private static async Task<TestPair> Pair()
    {
        var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true, DummyTicker = true });
        await pair.Server.WaitPost(() =>
        {
            var cfg = pair.Server.CfgMan;
            cfg.SetCVar(CVars.GameAutoPauseEmpty, false);
            cfg.SetCVar(WGShardCVars.PracticeTrips, 0);
            cfg.SetCVar(WGShardCVars.HalfSize, 24);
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

    private static async Task<(WGShard Shard, ShardColony Colony)> Colony(TestPair pair, int seed)
    {
        var colony = new ShardColony(pair.Server);
        WGShard shard = default!;
        await pair.Server.WaitPost(() => shard = pair.Server.System<WGShardSystem>().Create(Kind, seed));
        await Until(pair, shard, WGShardState.Awake);
        await pair.Server.WaitPost(() => colony.Build(shard.Map!.Value));
        await pair.RunTicksSync(300);
        return (shard, colony);
    }

    private static async Task Wake(TestPair pair, WGShard shard)
    {
        await pair.Server.WaitPost(() => pair.Server.System<WGShardSystem>().Wake(shard));
        await Until(pair, shard, WGShardState.Awake);
        await pair.RunTicksSync(2);
    }

    private static async Task Blink(TestPair pair, WGShard shard)
    {
        await pair.Server.WaitAssertion(() => Assert.That(pair.Server.System<WGShardSystem>().Blink(shard), Is.True));
        await Until(pair, shard, WGShardState.Awake);
    }

    private static async Task Store(TestPair pair, WGShard shard)
    {
        await pair.Server.WaitAssertion(() => Assert.That(pair.Server.System<WGShardSystem>().Store(shard), Is.True));
        await Until(pair, shard, WGShardState.Stored);
    }

    /// <summary>The server dies and starts again. Null if the list no longer has the zone.</summary>
    private static async Task<WGShard?> Kill(TestPair pair, Guid id)
    {
        var shards = pair.Server.System<WGShardSystem>();
        await pair.Server.WaitPost(shards.Killed);
        await Until(pair, () => shards.Listed, "the list is read");
        return shards.TryGetShard(id, out var shard) ? shard : null;
    }

    private static HashSet<string> OnDisk(TestPair pair, Guid id)
    {
        var disk = pair.Server.ResolveDependency<IResourceManager>().UserData;
        var folder = new ResPath("/shards") / id.ToString("N");
        return disk.IsDir(folder) ? disk.DirectoryEntries(folder).ToHashSet() : new HashSet<string>();
    }

    /// <summary>
    /// Killed at any moment of a save, whether the zone was to stay or to go, it is either as it was before that save or as
    /// it was in it. Nothing in between, and never gone.
    /// </summary>
    [Test]
    public async Task KilledAtAnyMoment()
    {
        await using var pair = await Pair();
        var server = pair.Server;
        var shards = server.System<WGShardSystem>();
        var (shard, colony) = await Colony(pair, 41);
        var (id, seed) = (shard.Id, shard.Seed);
        await Blink(pair, shard);
        var old = colony.Things(shard.Map!.Value);
        var (kept, lost) = (0, 0);
        var moments = new[] { 0, 1, 2, 3, 4, 5, 6, 8, 10, 13, 17, 22, 30, 45, 80 };
        for (var i = 0; i < moments.Length; i++)
        {
            var added = i;
            await server.WaitPost(() => colony.Put(shard.Map!.Value, "Wrench", 1 + added % 5, 1 + added / 5));
            await pair.RunTicksSync(10);
            Dictionary<string, int> changed = default!;
            await server.WaitPost(() =>
            {
                changed = colony.Things(shard.Map!.Value);
                if (added % 2 == 0)
                    shards.Blink(shard);
                else
                    shards.Store(shard);
            });
            await pair.RunTicksSync(moments[i]);

            var found = await Kill(pair, id);
            Assert.That(found, Is.Not.Null, $"Killed after {moments[i]} ticks, the zone is gone.");
            Assert.That((found!.Kind.Id, found.Seed), Is.EqualTo((Kind, seed)));
            shard = found;
            await Wake(pair, shard);

            var now = colony.Things(shard.Map!.Value);
            var saved = ShardColony.Difference(changed, now) == "";
            Assert.That(saved || ShardColony.Difference(old, now) == "", Is.True,
                $"Killed after {moments[i]} ticks, the zone is neither. Beside its new state: {ShardColony.Difference(changed, now)}");
            if (saved)
                kept++;
            else
                lost++;
            old = now;
        }

        // Both have to have happened, or the kills missed the save.
        Assert.That(kept, Is.GreaterThan(0));
        Assert.That(lost, Is.GreaterThan(0));
        await Return(pair);
    }

    /// <summary>A server that is stopped saves what is awake first.</summary>
    [Test]
    public async Task StoppingSavesEverything()
    {
        await using var pair = await Pair();
        var server = pair.Server;
        var shards = server.System<WGShardSystem>();
        var (first, colony) = await Colony(pair, 51);
        var all = new List<WGShard> { first };
        for (var i = 0; i < 5; i++)
        {
            all.Add((await Colony(pair, 52 + i)).Shard);
        }

        // One of them is being saved when the server stops.
        await server.WaitPost(() => shards.Blink(all[1]));
        await pair.RunTicksSync(2);
        var things = new Dictionary<Guid, Dictionary<string, int>>();
        await server.WaitPost(() =>
        {
            foreach (var shard in all)
            {
                things[shard.Id] = colony.Things(shard.Map!.Value);
            }

            shards.SaveAllNow();
        });
        Assert.That(all.Select(shard => shard.Fault), Is.All.Null);
        foreach (var (id, before) in things)
        {
            var shard = await Kill(pair, id);
            await Wake(pair, shard!);
            Assert.That(ShardColony.Difference(before, colony.Things(shard!.Map!.Value)), Is.Empty);
        }

        await Return(pair);
    }

    /// <summary>While the database is away a zone goes on, its last file counts, and the next save is as good as any.</summary>
    [Test]
    public async Task GoesOnWithoutTheDatabase()
    {
        await using var pair = await Pair();
        var server = pair.Server;
        var shards = server.System<WGShardSystem>();
        var (shard, colony) = await Colony(pair, 61);
        await Blink(pair, shard);
        var (id, map, file) = (shard.Id, shard.Map, shard.File);
        var before = colony.Things(map!.Value);
        var write = shards.WriteRows;
        var failure = pair.ServerLogHandler.FailureLevel;
        pair.ServerLogHandler.FailureLevel = LogLevel.Fatal;
        shards.WriteRows = _ => Task.FromException(new TimeoutException("No database."));
        await server.WaitPost(() =>
        {
            colony.Put(map.Value, "Wrench", 1, 1);
            shards.Store(shard);
        });
        await Until(pair, () => !shard.Busy, "the save is over");
        Assert.Multiple(() =>
        {
            Assert.That(shard.Fault, Is.Not.Null);
            Assert.That(shard.State, Is.EqualTo(WGShardState.Awake));
            Assert.That(shard.Map, Is.EqualTo(map));
            Assert.That(shard.File, Is.EqualTo(file));
        });

        // Dying now leaves the zone as it was before.
        shards.WriteRows = write;
        pair.ServerLogHandler.FailureLevel = failure;
        shard = (await Kill(pair, id))!;
        await Wake(pair, shard);
        Assert.That(ShardColony.Difference(before, colony.Things(shard.Map!.Value)), Is.Empty);
        await Store(pair, shard);
        await Return(pair);
    }

    /// <summary>A zone that could not be saved is saved the next time, with what has changed since.</summary>
    [Test]
    public async Task SavesOnceTheDatabaseIsBack()
    {
        await using var pair = await Pair();
        var server = pair.Server;
        var shards = server.System<WGShardSystem>();
        var (shard, colony) = await Colony(pair, 62);
        await Blink(pair, shard);
        var write = shards.WriteRows;
        var failure = pair.ServerLogHandler.FailureLevel;
        pair.ServerLogHandler.FailureLevel = LogLevel.Fatal;
        shards.WriteRows = _ => Task.FromException(new TimeoutException("No database."));
        await server.WaitPost(() =>
        {
            colony.Put(shard.Map!.Value, "Wrench", 1, 1);
            shards.Blink(shard);
        });
        await Until(pair, () => !shard.Busy, "the save is over");
        Assert.That(shard.Fault, Is.Not.Null);

        shards.WriteRows = write;
        pair.ServerLogHandler.FailureLevel = failure;
        await Blink(pair, shard);
        var things = colony.Things(shard.Map!.Value);
        shard = (await Kill(pair, shard.Id))!;
        await Wake(pair, shard);
        Assert.That(ShardColony.Difference(things, colony.Things(shard.Map!.Value)), Is.Empty);
        await Return(pair);
    }

    /// <summary>A deleted zone stays deleted, though the database was away then or the server stopped halfway.</summary>
    [Test]
    public async Task DeletedIsDeleted([Values] bool stopped)
    {
        await using var pair = await Pair();
        var server = pair.Server;
        var shards = server.System<WGShardSystem>();
        var (shard, _) = await Colony(pair, stopped ? 63 : 64);
        await Blink(pair, shard);
        if (stopped)
        {
            await server.WaitPost(() => shards.Delete(shard));
            await pair.RunTicksSync(3);
            Assert.That(shard.State, Is.EqualTo(WGShardState.Leaving));
            await server.WaitPost(shards.SaveAllNow);
        }
        else
        {
            var write = shards.WriteRows;
            var failure = pair.ServerLogHandler.FailureLevel;
            pair.ServerLogHandler.FailureLevel = LogLevel.Fatal;
            shards.WriteRows = _ => Task.FromException(new TimeoutException("No database."));
            await server.WaitPost(() => shards.Delete(shard));
            await Until(pair, () => shards.Shards.Count == 0, "the zone is deleted");
            await pair.RunTicksSync(30);
            shards.WriteRows = write;
            await Until(pair, () => shard.Listing.IsCompletedSuccessfully, "its row says so");
            pair.ServerLogHandler.FailureLevel = failure;
        }

        Assert.That(await Kill(pair, shard.Id), Is.Null);
        await Return(pair);
    }

    /// <summary>Switched on in a server that runs already, zones stay off rather than wait for hours behind the clock.</summary>
    [Test]
    public async Task SwitchedOnTooLate()
    {
        await using var pair = await Pair();
        var server = pair.Server;
        var shards = server.System<WGShardSystem>();
        await Until(pair, () => shards.Listed, "the list is read");
        await server.WaitPost(() =>
        {
            var store = new WGShardStore(server.ResolveDependency<IResourceManager>().UserData);
            var ahead = server.Timing.CurTime + TimeSpan.FromHours(3);
            server.CfgMan.SetCVar(WGShardCVars.Enabled, false);
            store.WriteClock(ahead);
            var failure = pair.ServerLogHandler.FailureLevel;
            pair.ServerLogHandler.FailureLevel = LogLevel.Fatal;
            server.CfgMan.SetCVar(WGShardCVars.Enabled, true);
            shards.Update(0);
            pair.ServerLogHandler.FailureLevel = failure;
            Assert.That(shards.Ready, Is.False);
            Assert.That(store.ReadClock(), Is.EqualTo(ahead), "The clock is written over.");

            store.WriteClock(TimeSpan.Zero);
            server.CfgMan.SetCVar(WGShardCVars.Enabled, false);
            server.CfgMan.SetCVar(WGShardCVars.Enabled, true);
        });
        await Until(pair, () => shards.Ready, "zones are on");
        await Return(pair);
    }

    /// <summary>
    /// The file a round began with stays however often the zone is saved after, a zone can go back to it, and a zone whose
    /// file is missing says so and can go back too.
    /// </summary>
    [Test]
    public async Task OlderFiles()
    {
        await using var pair = await Pair();
        var server = pair.Server;
        var shards = server.System<WGShardSystem>();
        await server.WaitPost(() => server.CfgMan.SetCVar(WGShardCVars.KeepFiles, 2));
        var (shard, colony) = await Colony(pair, 71);
        await Blink(pair, shard);
        var began = shard.File!;
        var things = colony.Things(shard.Map!.Value);

        // The round begins when the server has read its list.
        shard = (await Kill(pair, shard.Id))!;
        await Wake(pair, shard);
        for (var i = 0; i < 4; i++)
        {
            var added = i;
            await server.WaitPost(() => colony.Put(shard.Map!.Value, "Wrench", 1 + added, 1));
            await Blink(pair, shard);
        }

        Assert.That(OnDisk(pair, shard.Id), Is.EquivalentTo(shard.Files));
        Assert.That(shard.Files, Has.Count.EqualTo(3).And.Contains(began));
        await server.WaitAssertion(() => Assert.That(shards.Rewind(shard, began), Is.False, "A zone that is awake can't go back."));
        await Store(pair, shard);
        await server.WaitAssertion(() => Assert.That(shards.Rewind(shard, "nothing"), Is.False));
        await server.WaitAssertion(() => Assert.That(shards.Rewind(shard, began), Is.True));
        await Until(pair, shard, WGShardState.Stored);
        shard = (await Kill(pair, shard.Id))!;
        Assert.That(shard.File, Is.EqualTo(began));
        await Wake(pair, shard);
        Assert.That(ShardColony.Difference(things, colony.Things(shard.Map!.Value)), Is.Empty);

        await Store(pair, shard);
        var older = shard.Files[^2];
        var disk = server.ResolveDependency<IResourceManager>().UserData;
        disk.Delete(new ResPath("/shards") / shard.Id.ToString("N") / shard.File!);
        var failure = pair.ServerLogHandler.FailureLevel;
        pair.ServerLogHandler.FailureLevel = LogLevel.Fatal;
        shard = (await Kill(pair, shard.Id))!;
        pair.ServerLogHandler.FailureLevel = failure;
        Assert.That(shard.Fault, Is.Not.Null);
        await server.WaitAssertion(() => Assert.That(shards.Rewind(shard, older), Is.True));
        await Until(pair, shard, WGShardState.Stored);
        await Wake(pair, shard);
        await Return(pair);
    }

    /// <summary>A deleted zone is no longer there, but its files are for a week.</summary>
    [Test]
    public async Task DeletedZonesGoAWeekLater()
    {
        await using var pair = await Pair();
        var server = pair.Server;
        var shards = server.System<WGShardSystem>();
        var db = server.ResolveDependency<IServerDbManager>();
        var (shard, _) = await Colony(pair, 81);
        var id = shard.Id;
        await Store(pair, shard);
        await server.WaitPost(() => shards.Delete(shard));
        Assert.That(shard.State, Is.EqualTo(WGShardState.Gone));
        Assert.That(await Kill(pair, id), Is.Null);
        Assert.That(OnDisk(pair, id), Is.Not.Empty);

        var row = (await db.GetShardsAsync(await Server(pair))).Single(known => known.Id == id);
        Assert.That(row.DeletedAt, Is.Not.Null);
        row.DeletedAt = DateTime.UtcNow - TimeSpan.FromDays(8);
        await db.SetShardsAsync(new[] { row });
        Assert.That(await Kill(pair, id), Is.Null);
        Assert.That(OnDisk(pair, id), Is.Empty);
        Assert.That((await db.GetShardsAsync(await Server(pair))).Select(known => known.Id), Has.None.EqualTo(id));

        // One that was never saved leaves nothing at all.
        WGShard unsaved = default!;
        await server.WaitPost(() => unsaved = shards.Create(Kind, 82));
        await Until(pair, unsaved, WGShardState.Awake);
        await server.WaitPost(() => shards.Delete(unsaved));
        await Until(pair, () => unsaved.State == WGShardState.Gone, "the other is deleted");
        Assert.That((await db.GetShardsAsync(await Server(pair))).Select(known => known.Id), Has.None.EqualTo(unsaved.Id));
        await Return(pair);
    }

    private static async Task<int> Server(TestPair pair)
    {
        return (await pair.Server.ResolveDependency<ServerDbEntryManager>().ServerEntity).Id;
    }

    /// <summary>The next server's clock starts after the last one's, so what was due then is due now.</summary>
    [Test]
    public async Task TheClockCarriesOn()
    {
        await using var pair = await Pair();
        var server = pair.Server;
        var timing = server.ResolveDependency<IGameTiming>();
        var store = new WGShardStore(server.ResolveDependency<IResourceManager>().UserData);
        await pair.RunTicksSync(5);
        Assert.That(store.ReadClock(), Is.Not.Null, "A server with zones writes its clock down.");

        var last = TimeSpan.FromDays(3) + TimeSpan.FromMilliseconds(1234);
        store.WriteClock(last);
        Assert.That(store.ReadClock(), Is.EqualTo(last));
        await server.WaitAssertion(() =>
        {
            var old = timing.TimeBase;
            server.System<WGShardSystem>().ReadClock();

            // Another test may get the same server, and that would be days behind.
            store.WriteClock(TimeSpan.Zero);
            var now = timing.CurTime;
            timing.TimeBase = old;
            var offset = server.CfgMan.GetCVar(CVars.NetTimeStartOffset);
            server.CfgMan.SetCVar(CVars.NetTimeStartOffset, 0);
            Assert.That(now, Is.GreaterThan(last));
            Assert.That(offset, Is.GreaterThan(last.TotalSeconds).And.LessThan(last.TotalSeconds + 120));
        });
        await Return(pair);
    }
}
