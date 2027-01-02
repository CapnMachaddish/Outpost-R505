#nullable enable
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Shards;
using Content.Server._WG.PlanetCities;
using Content.Server._WG.Shards;
using Content.Server._WG.Shards.Gates;
using Content.Server._WG.Shards.Load;
using Content.Server._WG.Wolfden;
using Content.Server._WG.Wolfden.Homes;
using Content.Server.Database;
using Content.Shared._WG.Shards;
using Content.Shared._WG.Wolfden;
using Content.Shared._WG.Wolfden.Homes;
using Content.Shared.Humanoid;
using Content.Shared.Mind;
using Content.Shared.Parallax.Biomes;
using Robust.Shared;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Network;
using Robust.Shared.Player;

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

    /// <summary>The ID of the tile at a place in a zone.</summary>
    private static string TileAt(TestPair pair, WGShard zone, int x, int y)
    {
        var grid = pair.Server.EntMan.GetComponent<MapGridComponent>(zone.Map!.Value);
        var defs = pair.Server.ResolveDependency<ITileDefinitionManager>();
        return defs[pair.Server.System<SharedMapSystem>().GetTileRef(zone.Map!.Value, grid, new Vector2i(x, y)).Tile.TypeId].ID;
    }

    /// <summary>A home on an island, with a hut's corner and a crate in the core, and another crate and a sleeper outside of it.</summary>
    private static async Task<(WGShard Home, EntityUid Sleeper)> Furnished(TestPair pair, NetUserId? who = null)
    {
        var server = pair.Server;
        var ents = server.EntMan;
        var homes = server.System<WGDenHomeSystem>();
        await Until(pair, () => server.System<WGShardSystem>() is { Listed: true, Ready: true }, "zones can be made");
        WGShard home = default!;
        EntityUid sleeper = default;
        await server.WaitPost(() => home = homes.Settle(new NetUserId(Guid.NewGuid()), "WGLandIsland")!);
        await Until(pair, () => home is { State: WGShardState.Awake, Busy: false }, "the home is there");
        await server.WaitPost(() =>
        {
            var map = home.Map!.Value;
            var plating = new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            server.System<SharedMapSystem>().SetTile(map, ents.GetComponent<MapGridComponent>(map), new Vector2i(17, 17), plating);
            ents.SpawnAtPosition("WallSolid", new EntityCoordinates(map, new Vector2(17.5f, 17.5f)));
            ents.SpawnAtPosition("CrateWood", new EntityCoordinates(map, new Vector2(5.5f, 5.5f)));
            ents.SpawnAtPosition("CrateWood", new EntityCoordinates(map, new Vector2(20.5f, 0.5f)));
            sleeper = ents.SpawnAtPosition("MobHuman", new EntityCoordinates(map, new Vector2(20.5f, 2.5f)));
            var minds = server.System<SharedMindSystem>();
            minds.TransferTo(minds.CreateMind(who, "Somebody"), sleeper);
        });
        await pair.RunTicksSync(5);
        return (home, sleeper);
    }

    [Test]
    public async Task AResetLeavesTheCore()
    {
        var pair = await Pair();
        var server = pair.Server;
        var ents = server.EntMan;
        var shards = server.System<WGShardSystem>();
        var homes = server.System<WGDenHomeSystem>();
        var (home, sleeper) = await Furnished(pair);
        var map = home.Map!.Value;
        var core = Enumerable.Range(-18, 36).SelectMany(x => Enumerable.Range(-18, 36).Select(y => (x, y))).ToList();
        List<string> before = default!;
        List<Vector2> gates = default!;
        List<Vector2> Gates()
        {
            var found = new List<Vector2>();
            var query = ents.AllEntityQueryEnumerator<WGGateComponent, TransformComponent>();
            while (query.MoveNext(out _, out var xform))
            {
                if (xform.MapUid == map)
                    found.Add(xform.LocalPosition);
            }

            return found.OrderBy(at => at.X).ThenBy(at => at.Y).ToList();
        }

        // The planet has ponds of its own, so there is always a little.
        int Lake() => Enumerable.Range(-48, 96).Sum(x => Enumerable.Range(-48, 96).Count(y => TileAt(pair, home, x, y) == "WGLake"));
        var water = 0;

        await server.WaitAssertion(() =>
        {
            before = core.ConvertAll(at => TileAt(pair, home, at.x, at.y));
            gates = Gates();
            Assert.That(gates, Has.Count.EqualTo(4));
            water = Lake();
            Assert.That(water, Is.GreaterThan(1500), "an island lies in water");
            Assert.That(homes.TryGetHome(home, out var known), Is.True);
            Assert.That(shards.Renew(home, 1, note => (WGDenHome.Read(note)! with { Shape = "WGLandGlade", Resets = 1 }).Write()), Is.True);
            Assert.That(shards.Renew(home, 2, _ => ""), Is.False, "one at a time");

            // Somebody changes something about the home while that is under way.
            shards.SetNote(home, (known! with { Visited = DateTime.UnixEpoch }).Write());
        });
        await Until(pair, () => home is { State: WGShardState.Awake, Busy: false }, "the land is new");
        await server.WaitAssertion(() =>
        {
            Assert.That(home.Fault, Is.Null);
            Assert.That(home.Map, Is.EqualTo(map));
            Assert.That(core.ConvertAll(at => TileAt(pair, home, at.x, at.y)), Is.EqualTo(before), "the floor of the core is as it was");
            Assert.That(Lake(), Is.LessThan(water / 3), "a glade lies in a wood");
            Assert.That(Crates(ents, map), Is.EqualTo(1), "what stood in the core is there, what stood outside isn't");
            var at = ents.GetComponent<TransformComponent>(sleeper).LocalPosition;
            Assert.That(Math.Max(Math.Abs(at.X), Math.Abs(at.Y)), Is.LessThanOrEqualTo(18), "whoever slept outside lies in the core");
            Assert.That(Gates(), Has.Count.EqualTo(4).And.Not.EqualTo(gates), "the gates are elsewhere");
            Assert.That(homes.TryGetHome(home, out var known) ? (known.Resets, known.Visited) : default, Is.EqualTo((1, DateTime.UnixEpoch)));
        });

        // And it is on disk like that.
        await server.WaitPost(shards.Killed);
        await Until(pair, () => shards.Listed, "the list is read");
        home = shards.Shards.Single(shard => shard.Id == home.Id);
        Assert.That(homes.TryGetHome(home, out var still) ? (still.Shape, still.Visited) : default, Is.EqualTo(("WGLandGlade", DateTime.UnixEpoch)));
        await server.WaitPost(() => shards.Wake(home));
        await Until(pair, () => home is { State: WGShardState.Awake, Busy: false }, "it is back");
        await server.WaitAssertion(() => Assert.That((Lake() < water / 3, Crates(ents, home.Map!.Value)), Is.EqualTo((true, 1))));
        await Return(pair);
    }

    /// <summary>The server dies while the land is in pieces. The home is as it was, and the reset is still to come.</summary>
    [Test]
    public async Task AResetCutShortCostsNothing()
    {
        var pair = await Pair();
        var server = pair.Server;
        var ents = server.EntMan;
        var shards = server.System<WGShardSystem>();
        var homes = server.System<WGDenHomeSystem>();
        var (home, _) = await Furnished(pair);
        await server.WaitPost(() => server.CfgMan.SetCVar(WGShardCVars.SliceMs, 1f));
        await server.WaitAssertion(() =>
        {
            Assert.That(homes.TryGetHome(home, out var known), Is.True);
            Assert.That(shards.Renew(home, 1, note => (WGDenHome.Read(note)! with { Shape = "WGLandGlade", Resets = 1 }).Write()), Is.True);
        });
        await Until(pair, () => home.State == WGShardState.Building, "the land is being taken away");
        await pair.RunTicksSync(30);
        Assert.That(home.State, Is.EqualTo(WGShardState.Building));
        Assert.That(ents.GetComponent<BiomeComponent>(home.Map!.Value).Enabled, Is.False, "nothing grows by itself meanwhile");
        await server.WaitPost(() =>
        {
            shards.Killed();
            server.CfgMan.SetCVar(WGShardCVars.SliceMs, 50f);
        });
        await Until(pair, () => shards.Listed, "the list is read");
        home = shards.Shards.Single(shard => shard.Id == home.Id);
        await server.WaitPost(() => shards.Wake(home));
        await Until(pair, () => home is { State: WGShardState.Awake, Busy: false }, "it is back");
        await server.WaitAssertion(() =>
        {
            Assert.That(homes.TryGetHome(home, out var known) ? (known.Shape, known.Resets) : default, Is.EqualTo(("WGLandIsland", 0)));
            Assert.That(Crates(ents, home.Map!.Value), Is.EqualTo(2));
            var sleepers = 0;
            var query = ents.AllEntityQueryEnumerator<HumanoidAppearanceComponent, TransformComponent>();
            while (query.MoveNext(out _, out _, out var xform))
            {
                sleepers += xform.MapUid == home.Map ? 1 : 0;
            }

            Assert.That(sleepers, Is.EqualTo(1));
        });
        await Return(pair);
    }

    /// <summary>Something goes wrong while the land is in pieces. Whoever sleeps there is in the home that is loaded again.</summary>
    [Test]
    public async Task AResetThatFailsKeepsWhoSleepsThere()
    {
        var pair = await Pair();
        var server = pair.Server;
        var ents = server.EntMan;
        var shards = server.System<WGShardSystem>();
        var left = await server.AddDummySession();
        var who = left.UserId;
        var (home, _) = await Furnished(pair, who);
        await server.RemoveDummySession(left);
        var failure = pair.ServerLogHandler.FailureLevel;
        await server.WaitAssertion(() =>
        {
            pair.ServerLogHandler.FailureLevel = LogLevel.Fatal;
            Assert.That(shards.Renew(home, 1, _ => throw new InvalidOperationException("For testing")), Is.True);
        });
        await Until(pair, () => home is { State: WGShardState.Stored, Busy: false }, "it is given up");
        pair.ServerLogHandler.FailureLevel = failure;
        Assert.That(home.Fault, Is.Not.Null);
        await server.WaitPost(() => shards.Wake(home));
        await Until(pair, () => home is { State: WGShardState.Awake, Busy: false }, "it is back");
        await server.WaitAssertion(() =>
        {
            var bodies = new List<(EntityUid, EntityUid?)>();
            var query = ents.AllEntityQueryEnumerator<HumanoidAppearanceComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out _, out var xform))
            {
                bodies.Add((uid, xform.MapUid));
            }

            Assert.That(bodies, Has.Count.EqualTo(1), "one body");
            Assert.That(bodies[0].Item2, Is.EqualTo(home.Map), "and it is at home");
            Assert.That(server.System<SharedMindSystem>().TryGetMind(who, out _, out var mind) ? mind.OwnedEntity : null, Is.EqualTo(bodies[0].Item1), "its player comes back to it");
            Assert.That(Crates(ents, home.Map!.Value), Is.EqualTo(2));
        });
        await Return(pair);
    }

    /// <summary>Whoever comes home after the land is due is asked first, and gets in once it is as they chose.</summary>
    [Test]
    public async Task WhoeverComesHomeLateChooses()
    {
        var pair = await Pair();
        var server = pair.Server;
        var ents = server.EntMan;
        var den = server.System<WGDenSystem>();
        var homes = server.System<WGDenHomeSystem>();
        var minds = server.System<SharedMindSystem>();
        var player = server.PlayerMan.Sessions.Single();
        await Until(pair, () => den.HubMap != null, "the hub stands");
        WGShard home = default!;
        await server.WaitPost(() =>
        {
            home = homes.Settle(player.UserId, "WGLandIsland")!;
            Assert.That(homes.TryGetHome(home, out var known), Is.True);
            server.System<WGShardSystem>().SetNote(home, (known! with { Due = DateTime.UtcNow.AddMinutes(-1) }).Write());
        });
        await Until(pair, () => home is { State: WGShardState.Awake, Busy: false }, "the home is there");
        EntityUid body = default;
        await server.WaitPost(() =>
        {
            body = ents.SpawnAtPosition("MobHuman", new EntityCoordinates(den.HubMap!.Value, new Vector2(102.5f, 0.5f)));
            minds.TransferTo(minds.GetOrCreateMind(player.UserId), body, ghostCheckOverride: true, createGhost: false);
        });
        await Until(pair, () => homes.IsAsking(home), "they are asked");
        await pair.RunTicksSync(60);
        Assert.That(ents.GetComponent<TransformComponent>(body).MapUid, Is.EqualTo(den.HubMap), "nobody gets in before that");
        await server.WaitPost(() => homes.Choose(home, "WGLandGlade"));
        await Until(pair, () => ents.GetComponent<TransformComponent>(body).MapUid == home.Map, "they are at home");
        Assert.That(homes.TryGetHome(home, out var now) ? (now.Shape, now.Resets) : default, Is.EqualTo(("WGLandGlade", 1)));
        Assert.That(now!.Due, Is.GreaterThan(DateTime.UtcNow.AddHours(11)));

        // A home from a time without resets gets a time of its own once there are some.
        await server.WaitPost(() =>
        {
            server.System<WGShardSystem>().SetNote(home, (now with { Due = DateTime.MaxValue }).Write());
            server.System<SharedTransformSystem>().SetCoordinates(body, new EntityCoordinates(den.HubMap!.Value, new Vector2(102.5f, 0.5f)));
        });
        await Until(pair, () => ents.GetComponent<TransformComponent>(body).MapUid == home.Map, "they are at home again");
        Assert.That(homes.TryGetHome(home, out now), Is.True);
        Assert.That(now!.Due, Is.InRange(DateTime.UtcNow.AddHours(11), DateTime.UtcNow.AddDays(30)));
        await Return(pair);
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

    /// <summary>One founds a home, another joins with its code, and the edge of the hub leads each where they want to go.</summary>
    [Test]
    public async Task AHomeCanBeShared()
    {
        var pair = await Pair();
        var server = pair.Server;
        var homes = server.System<WGDenHomeSystem>();
        var shards = server.System<WGShardSystem>();
        var owner = server.PlayerMan.Sessions.Single();
        var friend = await server.AddDummySession();
        await Until(pair, () => shards is { Listed: true, Ready: true }, "zones can be made");
        bool Act(ICommonSession who, WGDenHomeAction action, Guid home = default, Guid user = default, string text = "", byte number = 0) =>
            homes.Act(who, new WGDenHomesMessage(action, home, user, text, number));

        await server.WaitAssertion(() =>
        {
            Assert.That(Act(owner, WGDenHomeAction.Found, text: " "), Is.False, "it needs a name");
            Assert.That(Act(owner, WGDenHomeAction.Found, text: "The Mill"), Is.True);
            Assert.That(Act(owner, WGDenHomeAction.Found, text: "Another"), Is.False, "one is enough");
            var mill = homes.SharedHomeOf(owner.UserId)!;
            Assert.That(homes.HomeOf(owner.UserId), Is.Null, "it isn't their own");
            Assert.That(homes.Seen(friend.UserId).Homes, Is.Empty, "a closed home is on nobody's list");
            Assert.That(homes.MayEnter(mill, friend.UserId), Is.False);

            Assert.That(Act(friend, WGDenHomeAction.Door, mill.Id, number: (byte) WGDenDoor.Public), Is.False);
            Assert.That(Act(owner, WGDenHomeAction.Door, mill.Id, number: (byte) WGDenDoor.Code), Is.True);
            var code = homes.Seen(owner.UserId).Homes.Single().Code;
            Assert.That(code, Has.Length.EqualTo(6));
            Assert.That(homes.Seen(friend.UserId).Homes, Is.Empty, "nobody is shown where a code would help");
            Assert.That(Act(friend, WGDenHomeAction.JoinByCode, text: "wrong"), Is.False);
            Assert.That(Act(friend, WGDenHomeAction.JoinByCode, text: code.ToLowerInvariant()), Is.True);
            Assert.That(homes.SharedHomeOf(friend.UserId), Is.EqualTo(mill));
            Assert.That(homes.Seen(friend.UserId).Homes.Single().Code, Is.Empty, "a member doesn't see the code");

            // Each is led to their own home until they think of the other.
            Assert.That(homes.HeadOf(friend.UserId), Is.Null);
            Assert.That(Act(friend, WGDenHomeAction.Head, mill.Id), Is.True);
            Assert.That(homes.HeadOf(friend.UserId), Is.EqualTo(mill));
        });

        // The edge of the hub takes them there, and to a home of their own once they may no longer enter.
        var den = server.System<WGDenSystem>();
        var minds = server.System<SharedMindSystem>();
        var place = homes.SharedHomeOf(owner.UserId)!;
        await Until(pair, () => den.HubMap != null && place is { State: WGShardState.Awake, Busy: false }, "the hub and the home are there");
        EntityUid body = default;
        EntityUid? MapOf(EntityUid who) => server.EntMan.GetComponent<TransformComponent>(who).MapUid;
        await server.WaitPost(() =>
        {
            body = server.EntMan.SpawnAtPosition("MobHuman", new EntityCoordinates(den.HubMap!.Value, new Vector2(102.5f, 0.5f)));
            minds.TransferTo(minds.GetOrCreateMind(friend.UserId), body, ghostCheckOverride: true, createGhost: false);
        });
        await Until(pair, () => MapOf(body) == place.Map, "they are in the home they think of");
        await server.WaitAssertion(() =>
        {
            Assert.That(Act(owner, WGDenHomeAction.Remove, place.Id, friend.UserId), Is.True);
            Assert.That(homes.HeadOf(friend.UserId), Is.Null, "nobody is led where they may not go");
            server.System<SharedTransformSystem>().SetCoordinates(body, new EntityCoordinates(den.HubMap!.Value, new Vector2(102.5f, 0.5f)));
        });
        await Until(pair, () => homes.HomeOf(friend.UserId) is { Map: { } own } && MapOf(body) == own, "they are in a home of their own");

        // Somebody who is invited in one place and types the code of another joins the other. A name that is missing comes back.
        await server.WaitAssertion(() =>
        {
            Assert.That(homes.TryGetHome(place, out var known), Is.True);
            shards.SetNote(place, (known! with { OwnerName = "", Invited = new() { [friend.UserId] = friend.Name } }).Write());
            Assert.That(homes.Seen(friend.UserId).Homes.Single(home => home.Id == place.Id).Owner, Is.EqualTo(owner.Name));
            Assert.That(Act(friend, WGDenHomeAction.JoinByCode, text: "wrong"), Is.False, "an invitation isn't a code");
            Assert.That(homes.SharedHomeOf(friend.UserId), Is.Null);
        });
        await server.RemoveAllDummySessions();
        await Until(pair, () => shards.Shards.All(shard => shard is { State: WGShardState.Awake, Busy: false }), "the home is there");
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
