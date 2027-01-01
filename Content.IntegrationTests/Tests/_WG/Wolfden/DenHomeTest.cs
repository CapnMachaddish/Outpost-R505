#nullable enable
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Shards;
using Content.Server._WG.PlanetCities;
using Content.Server._WG.Shards;
using Content.Server._WG.Shards.Load;
using Content.Server._WG.Wolfden;
using Content.Server._WG.Wolfden.Homes;
using Content.Server.Database;
using Content.Shared._WG.Shards;
using Content.Shared._WG.Wolfden;
using Content.Shared.Humanoid;
using Content.Shared.Mind;
using Robust.Shared;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._WG.Wolfden;

/// <summary>Homes: everybody has one behind the edge of the hub, and finds it again.</summary>
[TestFixture]
public sealed class DenHomeTest
{
    private static async Task<TestPair> Pair()
    {
        var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true, Connected = true, DummyTicker = true });
        await pair.Server.WaitPost(() =>
        {
            var cfg = pair.Server.CfgMan;
            cfg.SetCVar(CVars.GameAutoPauseEmpty, false);
            ShardLoadTest.NoLimits(cfg);
            cfg.SetCVar(WGShardCVars.PracticeTrips, 0);
            cfg.SetCVar(WGShardCVars.SliceMs, 50f);
            cfg.SetCVar(WGShardCVars.HalfSize, 48);
            cfg.SetCVar(WGShardCVars.EmptySeconds, 100000f);
            cfg.SetCVar(WGShardCVars.BlinkMinutes, 0f);
            cfg.SetCVar(WGShardCVars.Enabled, true);
            cfg.SetCVar(WGDenCVars.Season, 7);
            cfg.SetCVar(WGDenCVars.HubNumber, 4711);
            cfg.SetCVar(WGDenCVars.HubForm, "WGHubTentCamp");
            cfg.SetCVar(WGDenCVars.HubFolk, nameof(WGHubFolk.PlayersOnly));
            cfg.SetCVar(WGDenCVars.Enabled, true);
        });
        return pair;
    }

    private static async Task Return(TestPair pair)
    {
        var shards = pair.Server.System<WGShardSystem>();
        await pair.Server.WaitPost(() =>
        {
            pair.Server.CfgMan.SetCVar(WGDenCVars.Enabled, false);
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

    [Test]
    public async Task HomeIsBehindTheEdgeOfTheHub()
    {
        var pair = await Pair();
        var server = pair.Server;
        var ents = server.EntMan;
        var den = server.System<WGDenSystem>();
        var homes = server.System<WGDenHomeSystem>();
        var shards = server.System<WGShardSystem>();
        var transform = server.System<SharedTransformSystem>();
        var minds = server.System<SharedMindSystem>();
        var player = server.PlayerMan.Sessions.Single();
        await Until(pair, () => den.HubMap != null, "the hub stands");
        EntityUid body = default;
        void Walk(float x) => transform.SetCoordinates(body, new EntityCoordinates(den.HubMap!.Value, new Vector2(x, 0.5f)));
        EntityUid? MapOf() => ents.GetComponent<TransformComponent>(body).MapUid;

        await server.WaitPost(() =>
        {
            body = ents.SpawnAtPosition("MobHuman", new EntityCoordinates(den.HubMap!.Value, new Vector2(20.5f, 0.5f)));
            minds.TransferTo(minds.GetOrCreateMind(player.UserId), body, ghostCheckOverride: true, createGhost: false);
        });
        await pair.RunTicksSync(60);
        Assert.That(homes.HomeOf(player.UserId), Is.Null, "nobody has a home before they look for one");

        // It is made while they walk up to the edge, and they are in it once they are over.
        await server.WaitPost(() => Walk(92.5f));
        await Until(pair, () => homes.HomeOf(player.UserId) is { State: WGShardState.Awake, Busy: false }, "their home is ready");
        Assert.That(MapOf(), Is.EqualTo(den.HubMap), "they haven't left yet");
        await server.WaitPost(() => Walk(102.5f));
        var home = homes.HomeOf(player.UserId)!;
        await Until(pair, () => MapOf() == home.Map, "they are at home");
        var shape = "";
        await server.WaitAssertion(() =>
        {
            Assert.That(homes.TryGetHome(home, out var known), Is.True);
            Assert.That(known!.Owner, Is.EqualTo(player.UserId.UserId));
            shape = known.Shape;
            Assert.That(homes.Shapes().Select(one => one.ID), Does.Contain(shape));

            var maps = server.System<SharedMapSystem>();
            var grid = ents.GetComponent<MapGridComponent>(home.Map!.Value);
            var defs = server.ResolveDependency<ITileDefinitionManager>();
            string TileAt(int x, int y) => defs[maps.GetTileRef(home.Map!.Value, grid, new Vector2i(x, y)).Tile.TypeId].ID;
            for (var x = -18; x < 18; x++)
            for (var y = -18; y < 18; y++)
            {
                Assert.That(TileAt(x, y), Is.Not.EqualTo("WGLake").And.Not.EqualTo("Space"), $"the core is land at {x},{y}");
            }

            ents.SpawnAtPosition("CrateWood", new EntityCoordinates(home.Map.Value, new Vector2(5.5f, 5.5f)));
            Assert.That(shards.Cross(body, shards.Shards.Single(shard => shard.Map == den.HubMap), new EntityCoordinates(den.HubMap!.Value, new Vector2(20.5f, 0.5f))), Is.True);
        });

        // To disk, and back when they come again.
        await server.WaitAssertion(() => Assert.That(shards.Store(home), Is.True));
        await Until(pair, () => home is { State: WGShardState.Stored, Busy: false }, "their home is on disk");
        await server.WaitPost(() => Walk(-102.5f));
        await Until(pair, () => home.Map != null && MapOf() == home.Map, "they are at home again, over another edge");
        Assert.That(shards.Shards.Count(shard => shard.Kind == WGDenHomeSystem.HomeKind), Is.EqualTo(1));
        await server.WaitAssertion(() => Assert.That(Crates(ents, home.Map!.Value), Is.EqualTo(1)));

        // The next server knows whose it is before it loads it.
        await server.WaitPost(() =>
        {
            shards.SaveAllNow();
            minds.WipeMind(minds.GetMind(player.UserId));
            shards.Killed();
        });
        await Until(pair, () => shards.Listed, "the list is read");
        var again = homes.HomeOf(player.UserId);
        Assert.That(again?.Id, Is.EqualTo(home.Id));
        Assert.That(homes.TryGetHome(again!, out var still) ? still.Shape : null, Is.EqualTo(shape));
        await Return(pair);
    }

    /// <summary>Somebody carries somebody else over the edge. They come to one home, and not by way of it to the other's.</summary>
    [Test]
    public async Task TwoWhoWalkAsOneComeToOneHome()
    {
        var pair = await Pair();
        var server = pair.Server;
        var ents = server.EntMan;
        var den = server.System<WGDenSystem>();
        var homes = server.System<WGDenHomeSystem>();
        var shards = server.System<WGShardSystem>();
        var transform = server.System<SharedTransformSystem>();
        var minds = server.System<SharedMindSystem>();
        var player = server.PlayerMan.Sessions.Single();
        var friend = await server.AddDummySession();
        await Until(pair, () => den.HubMap != null, "the hub stands");
        WGShard one = default!, other = default!;
        await server.WaitPost(() => (one, other) = (homes.Settle(player.UserId)!, homes.Settle(friend.UserId)!));
        await Until(pair, () => shards.IsOpen(one) && shards.IsOpen(other) && !one.Busy && !other.Busy, "both homes are there");
        EntityUid carrier = default, carried = default;
        await server.WaitPost(() =>
        {
            var at = new EntityCoordinates(den.HubMap!.Value, new Vector2(20.5f, 0.5f));
            carrier = ents.SpawnAtPosition("MobHuman", at);
            carried = ents.SpawnAtPosition("MobHuman", at);
            minds.TransferTo(minds.GetOrCreateMind(player.UserId), carrier, ghostCheckOverride: true, createGhost: false);
            minds.TransferTo(minds.GetOrCreateMind(friend.UserId), carried, ghostCheckOverride: true, createGhost: false);
            transform.SetCoordinates(carried, new EntityCoordinates(carrier, Vector2.Zero));
            transform.SetCoordinates(carrier, new EntityCoordinates(den.HubMap!.Value, new Vector2(102.5f, 0.5f)));
        });
        EntityUid? MapOf(EntityUid who) => ents.GetComponent<TransformComponent>(who).MapUid;
        await Until(pair, () => MapOf(carrier) != den.HubMap, "they have gone over the edge");
        Assert.That(MapOf(carried), Is.EqualTo(MapOf(carrier)));
        Assert.That(MapOf(carrier), Is.EqualTo(one.Map).Or.EqualTo(other.Map));
        Assert.That(one.Tied, Does.Not.Contain(other), "they were in one of them only");
        await Return(pair);
    }

    private static int Crates(IEntityManager ents, EntityUid map)
    {
        var crates = 0;
        var query = ents.AllEntityQueryEnumerator<TransformComponent, MetaDataComponent>();
        while (query.MoveNext(out _, out var xform, out var meta))
        {
            if (xform.MapUid == map && meta.EntityPrototype?.ID == "CrateWood")
                crates++;
        }

        return crates;
    }

    [Test]
    public async Task ABusyServerMakesNoNewHomes()
    {
        var pair = await Pair();
        var server = pair.Server;
        var homes = server.System<WGDenHomeSystem>();
        var load = server.System<WGShardLoadSystem>();
        var (first, second) = (new NetUserId(Guid.NewGuid()), new NetUserId(Guid.NewGuid()));
        await Until(pair, () => server.System<WGShardSystem>() is { Listed: true, Ready: true }, "zones can be made");
        WGShard? home = null;
        await server.WaitAssertion(() =>
        {
            home = homes.Settle(first, "WGLandIsland");
            Assert.That(home, Is.Not.Null);
            load.Ask(WGShardLoadStep.NoHomes);
        });
        await pair.RunTicksSync(60);
        await server.WaitAssertion(() =>
        {
            load.Ask(WGShardLoadStep.NoHomes);
            Assert.That(homes.Settle(second), Is.Null, "nobody gets a new one");
            Assert.That(homes.HomeOf(first), Is.EqualTo(home), "and nobody loses theirs");
            Assert.That(homes.TryGetHome(home!, out var known) ? known.Shape : null, Is.EqualTo("WGLandIsland"));
        });
        await Until(pair, () => home is { State: WGShardState.Awake, Busy: false }, "it is made all the same");
        await server.WaitPost(() => load.Ask(WGShardLoadStep.None));
        await Return(pair);
    }

    /// <summary>A zone that is put back to an older file has what was noted at that time.</summary>
    [Test]
    public async Task ANoteGoesBackWithItsFile()
    {
        var pair = await Pair();
        var server = pair.Server;
        var shards = server.System<WGShardSystem>();
        await Until(pair, () => shards is { Listed: true, Ready: true }, "zones can be made");
        WGShard zone = default!;
        await server.WaitPost(() => zone = shards.Create("WGShardWild", 5, "first"));
        await Until(pair, () => zone is { State: WGShardState.Awake, Busy: false }, "the zone is there");
        var write = shards.WriteRows;
        var rows = new ConcurrentQueue<WolfgateShard>();
        shards.WriteRows = async changed =>
        {
            foreach (var row in changed.Where(row => row.Id == zone.Id))
            {
                rows.Enqueue(row);
            }

            await write(changed);
        };

        await server.WaitAssertion(() => Assert.That(shards.Blink(zone), Is.True));
        await Until(pair, () => zone is { File: not null, Busy: false, Joint: null }, "it is saved");
        var older = zone.File!;
        await server.WaitAssertion(() =>
        {
            Assert.That(shards.Blink(zone), Is.True);
            shards.SetNote(zone, "second");
        });
        await Until(pair, () => zone.File != older && zone is { Busy: false, Joint: null }, "it is saved again");
        await pair.RunTicksSync(60);
        var last = rows.Last();
        Assert.That(last.Notes, Does.Contain("first").And.Contain("second"));
        Assert.That(last.File, Is.EqualTo(zone.File), "a note never puts an older file back");

        // What the panel does for a rollback.
        last.File = older;
        await write(new[] { last });
        await server.WaitPost(shards.Killed);
        await Until(pair, () => shards.Listed && shards.Shards.Any(shard => shard.Id == zone.Id), "the list is read");
        shards.WriteRows = write;
        zone = shards.Shards.Single(shard => shard.Id == zone.Id);
        Assert.That(zone.Note, Is.EqualTo("first"));

        // The same by hand, there and back.
        var newer = shards.FilesOf(zone).Last();
        foreach (var (file, note) in new[] { (newer, "second"), (older, "first") })
        {
            await server.WaitAssertion(() => Assert.That(shards.Rewind(zone, file), Is.True));
            await Until(pair, () => !zone.Busy, "the other file counts");
            await pair.RunTicksSync(60);
            Assert.That((zone.File, zone.Note), Is.EqualTo((file, note)));
        }

        // What the database doesn't take is written once it does.
        var failure = pair.ServerLogHandler.FailureLevel;
        await server.WaitPost(() =>
        {
            pair.ServerLogHandler.FailureLevel = LogLevel.Fatal;
            shards.WriteRows = _ => Task.FromException(new InvalidOperationException("For testing"));
            shards.SetNote(zone, "third");
        });
        await pair.RunTicksSync(60);
        await server.WaitPost(() =>
        {
            shards.WriteRows = write;
            pair.ServerLogHandler.FailureLevel = failure;
        });
        await Until(pair, () => zone.Listing.IsCompletedSuccessfully, "it is written after all");
        await server.WaitPost(shards.Killed);
        await Until(pair, () => shards.Listed && shards.Shards.Any(shard => shard.Id == zone.Id), "the list is read");
        Assert.That(shards.Shards.Single(shard => shard.Id == zone.Id).Note, Is.EqualTo("third"));
        await Return(pair);
    }
}
