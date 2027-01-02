#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Shards;
using Content.Server._WG.Shards.Gates;
using Content.Server._WG.Shards.Load;
using Content.Shared._WG.Shards;
using Content.Shared._WG.Wolfden;
using Content.Shared.Construction.Prototypes;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Interaction.Events;
using Content.Shared.Mind;
using Content.Shared.Whitelist;
using Robust.Server.Player;
using Robust.Shared;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Shards;

/// <summary>Gates stand where the numbers say, open for whoever comes near, and lead to the same place the next time.</summary>
[TestFixture]
public sealed class ShardGateTest
{
    private const string Wild = "WGShardWild";

    private static async Task<TestPair> Pair()
    {
        var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true, Connected = true, DummyTicker = true });
        await pair.Server.WaitPost(() =>
        {
            var cfg = pair.Server.CfgMan;
            cfg.SetCVar(CVars.GameAutoPauseEmpty, false);
            cfg.SetCVar(WGShardCVars.PracticeTrips, 0);
            cfg.SetCVar(WGShardCVars.HalfSize, 32);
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

    private static List<Entity<WGGateComponent>> Gates(TestPair pair, WGShard shard)
    {
        var gates = new List<Entity<WGGateComponent>>();
        var query = pair.Server.EntMan.AllEntityQueryEnumerator<WGGateComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var gate, out var xform))
        {
            if (xform.MapUid == shard.Map)
                gates.Add((uid, gate));
        }

        return gates.OrderBy(gate => gate.Comp.Index).ToList();
    }

    [Test]
    public void GatesStandApart()
    {
        for (var seed = 0; seed < 2000; seed++)
        {
            var places = WGGatePlanner.Places(seed, seed % 7, 4);
            Assert.That(places, Has.Count.EqualTo(4));
            Assert.That(places, Is.EqualTo(WGGatePlanner.Places(seed, seed % 7, 4)), "the same numbers give the same places");
            Assert.That(places.Select(place => place.Inward).Distinct().Count(), Is.EqualTo(4), "every edge gets one before any gets a second");
            foreach (var place in places)
            {
                var tile = place.Tile(72);
                Assert.That(Math.Max(Math.Abs(tile.X), Math.Abs(tile.Y)), Is.EqualTo(68), "it is on the edge");
                Assert.That(place.Tile(72, 2), Is.EqualTo(tile + place.Inward.ToIntVec() * 2));
                Assert.That(place.Opposite().Tile(72), Is.EqualTo(place.Inward.ToIntVec().X != 0 ? new Vector2i(-tile.X, tile.Y) : new Vector2i(tile.X, -tile.Y)));
            }
        }

        var many = WGGatePlanner.Places(5, 0, 8);
        foreach (var edge in many.GroupBy(place => place.Inward))
        {
            var shares = edge.Select(place => place.Share).Order().ToList();
            Assert.That(shares.Zip(shares.Skip(1), (one, other) => other - one), Is.All.GreaterThanOrEqualTo(WGGatePlanner.Gap));
        }
    }

    /// <summary>Whoever comes out of a gate doesn't stand in front of another.</summary>
    [Test]
    public void TheWayOutIsApartFromGates()
    {
        for (var seed = 0; seed < 500; seed++)
        {
            var taken = WGGatePlanner.Places(seed, 0, 4).Select(place => place.Tile(72)).ToList();
            foreach (var from in WGGatePlanner.Places(seed + 1, 0, 4))
            {
                var spot = WGGatePlanner.Beside(from.Opposite(), taken, 72);
                Assert.That(spot, Is.Not.Null, $"seed {seed}");
                Assert.That(spot!.Value.Inward, Is.EqualTo(from.Opposite().Inward));
                Assert.That(taken.Min(tile => (tile - spot.Value.Tile(72)).Length), Is.GreaterThanOrEqualTo(WGGatePlanner.Apart), $"seed {seed}");
            }
        }

        // An edge this short has no room beside a gate in its middle.
        var middle = new WGGateSpot(Direction.North, 0.5f);
        Assert.That(WGGatePlanner.Beside(middle, new[] { middle.Tile(8) }, 8), Is.Null);
        Assert.That(WGGatePlanner.Beside(middle, Array.Empty<Vector2i>(), 8), Is.EqualTo(middle));
    }

    /// <summary>A twin charm comes apart, and whoever has one half comes out where somebody has the other.</summary>
    [Test]
    public async Task ATwinLeadsToTheOther()
    {
        await using var pair = await Pair();
        var server = pair.Server;
        var ents = server.EntMan;
        var shards = server.System<WGShardSystem>();
        var hands = server.System<SharedHandsSystem>();
        var minds = server.System<SharedMindSystem>();
        var user = server.ResolveDependency<IPlayerManager>().Sessions.Single().UserId;
        var friend = await server.AddDummySession();
        WGShard home = default!, away = default!;
        await server.WaitPost(() =>
        {
            home = shards.Create(Wild, 61);
            away = shards.Create(Wild, 62);
        });
        await Until(pair, () => home is { State: WGShardState.Awake, Busy: false } && away is { State: WGShardState.Awake, Busy: false }, "both zones are there");

        EntityUid body = default, other = default;
        await server.WaitAssertion(() =>
        {
            body = ents.SpawnAttachedTo("MobHuman", new EntityCoordinates(home.Map!.Value, default(Vector2)));
            minds.TransferTo(minds.GetOrCreateMind(user), body, ghostCheckOverride: true, createGhost: false);
            other = ents.SpawnAttachedTo("MobHuman", new EntityCoordinates(away.Map!.Value, default(Vector2)));
            minds.TransferTo(minds.GetOrCreateMind(friend.UserId), other, ghostCheckOverride: true, createGhost: false);
            Assert.That(shards.IsInhabited(away.Map!.Value), Is.True);

            var twin = ents.SpawnAtPosition("WGDenTwin", new EntityCoordinates(home.Map!.Value, default(Vector2)));
            Assert.That(hands.TryPickupAnyHand(body, twin), Is.True);
            ents.EventBus.RaiseLocalEvent(twin, new UseInHandEvent(body));
            var halves = hands.EnumerateHeld(body).ToList();
            Assert.That(halves, Has.Count.EqualTo(2), "it has come apart");
            ents.EventBus.RaiseLocalEvent(twin, new UseInHandEvent(body));
            var given = halves.Single(half => half != twin);
            Assert.That(hands.EnumerateHeld(body).ToList(), Is.EqualTo(new[] { given }), "a half is put on");

            Assert.That(hands.TryDrop(body, given, checkActionBlocker: false), Is.True);
            server.System<SharedTransformSystem>().SetCoordinates(given, new EntityCoordinates(away.Map!.Value, default(Vector2)));
            WGShard? Leads()
            {
                var ev = new WGGateLeadsEvent(body, home, false);
                ents.EventBus.RaiseEvent(EventSource.Local, ref ev);
                return ev.To;
            }

            Assert.That(Leads(), Is.Null, "it lies on the ground, and nobody has it");
            Assert.That(hands.TryPickupAnyHand(other, given), Is.True);
            Assert.That(Leads(), Is.EqualTo(away));

            // They wear it, and hold a half of another pair.
            ents.EventBus.RaiseLocalEvent(given, new UseInHandEvent(other));
            Assert.That(hands.EnumerateHeld(other), Is.Empty);
            var second = ents.SpawnAtPosition("WGDenTwin", new EntityCoordinates(away.Map!.Value, default(Vector2)));
            Assert.That(hands.TryPickupAnyHand(other, second), Is.True);
            ents.EventBus.RaiseLocalEvent(second, new UseInHandEvent(other));
            Assert.That(hands.EnumerateHeld(other).Count(), Is.EqualTo(2));
            Assert.That(Leads(), Is.EqualTo(away), "it counts on them whatever else they have");

            var recipe = server.ProtoMan.Index<ConstructionPrototype>("WGDenTwinRecipe");
            Assert.That(recipe.Name, Does.Contain("twin"));
            Assert.That(server.System<EntityWhitelistSystem>().IsWhitelistFail(recipe.EntityWhitelist, body), Is.True, "only in Wolfden");
            ents.EnsureComponent<WGDenVisitorComponent>(body);
            Assert.That(server.System<EntityWhitelistSystem>().IsWhitelistFail(recipe.EntityWhitelist, body), Is.False);
        });

        var gate = Gates(pair, home).First(gate => !gate.Comp.Marked);
        var spot = gate.Comp.Spot;
        void StandBy(int steps) => server.System<SharedTransformSystem>().SetCoordinates(body, new EntityCoordinates(home.Map!.Value, spot.Tile(32, steps) + new Vector2(0.5f, 0.5f)));
        await server.WaitPost(() => StandBy(5));
        await Until(pair, () => gate.Comp.State == WGGateState.Open, "the gate is open");
        Assert.That(shards.Shards, Has.Count.EqualTo(2), "no new zone is made for it");
        await server.WaitPost(() => StandBy(0));
        await Until(pair, () => ents.GetComponent<TransformComponent>(body).MapUid == away.Map, "they are where the other one is");
        await server.RemoveAllDummySessions();
        await Return(pair);
    }

    /// <summary>Whoever holds a flower is led to where somebody is, but not out of the deep wilderness.</summary>
    [TestCase(Wild, true)]
    [TestCase("WGShardDeep", false)]
    public async Task AFlowerLeadsToPeople(string kind, bool leads)
    {
        await using var pair = await Pair();
        var server = pair.Server;
        var ents = server.EntMan;
        var shards = server.System<WGShardSystem>();
        var minds = server.System<SharedMindSystem>();
        var somebody = await server.AddDummySession();
        WGShard from = default!;
        WGShard there = default!;
        await server.WaitPost(() =>
        {
            from = shards.Create(kind, 61);
            there = shards.Create(Wild, 62);
        });
        await Until(pair, () => shards.IsOpen(from) && shards.IsOpen(there), "both zones are there");
        var index = -1;
        await server.WaitAssertion(() =>
        {
            var other = ents.SpawnAttachedTo("MobHuman", new EntityCoordinates(there.Map!.Value, default(Vector2)));
            minds.TransferTo(minds.GetOrCreateMind(somebody.UserId), other, ghostCheckOverride: true, createGhost: false);

            var gate = Gates(pair, from).First(one => !one.Comp.Marked);
            index = gate.Comp.Index;
            var spot = gate.Comp.Spot;
            var at = new EntityCoordinates(from.Map!.Value, spot.Tile(32, 5) + new Vector2(0.5f, 0.5f));
            var body = ents.SpawnAttachedTo("MobHuman", at);
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(body, ents.SpawnAtPosition("FoodPoppy", at)), Is.True);
            Assert.That(server.System<WGGateSystem>().ThoughtOf(body)?.OfPeople, Is.True);
            minds.TransferTo(minds.GetOrCreateMind(server.ResolveDependency<IPlayerManager>().Sessions.First(one => one != somebody).UserId), body, ghostCheckOverride: true, createGhost: false);
        });
        var behind = ents.GetComponent<WGGatesComponent>(from.Map!.Value).Behind;
        await Until(pair, () => behind.ContainsKey(index), "it is settled where the gate leads");
        Assert.That(behind[index] == there.Id, Is.EqualTo(leads));
        await server.RemoveAllDummySessions();
        await Return(pair);
    }

    /// <summary>On a busy server a gate nobody has been through stays dark, and what somebody waits for isn't sent away.</summary>
    [Test]
    public async Task ABusyServerLeavesNewGatesDark()
    {
        await using var pair = await Pair();
        var server = pair.Server;
        var ents = server.EntMan;
        var shards = server.System<WGShardSystem>();
        var load = server.System<WGShardLoadSystem>();
        WGShard home = default!;
        await server.WaitPost(() => home = shards.Create(Wild, 61));
        await Until(pair, () => home is { State: WGShardState.Awake, Busy: false }, "the first zone is there");
        var gate = Gates(pair, home).First(one => !one.Comp.Marked);
        var spot = gate.Comp.Spot;
        await server.WaitPost(() =>
        {
            load.Ask(WGShardLoadStep.NoWild);
            var body = ents.SpawnAttachedTo("MobHuman", new EntityCoordinates(home.Map!.Value, spot.Tile(32, 5) + new Vector2(0.5f, 0.5f)));
            var minds = server.System<SharedMindSystem>();
            minds.TransferTo(minds.GetOrCreateMind(server.ResolveDependency<IPlayerManager>().Sessions.Single().UserId), body, ghostCheckOverride: true, createGhost: false);
        });
        await pair.RunTicksSync(90);
        Assert.That((gate.Comp.State, shards.Shards.Count), Is.EqualTo((WGGateState.Dark, 1)));

        await server.WaitPost(() => load.Ask(WGShardLoadStep.None));
        await Until(pair, () => gate.Comp.State == WGGateState.Open, "the same gate opens");
        var wild = shards.Shards.Single(shard => shard != home);

        await server.WaitPost(() => server.CfgMan.SetCVar(WGShardCVars.EmptySeconds, 1f));
        await pair.RunTicksSync(150);
        Assert.That((wild.State, wild.Files.Count, gate.Comp.State), Is.EqualTo((WGShardState.Awake, 0, WGGateState.Open)), "it waits for them");

        // They still stand there when all of it is deleted, and nothing new is made for them.
        await Return(pair);
    }

    [Test]
    public async Task AGateLeadsToTheSamePlaceAgain()
    {
        await using var pair = await Pair();
        var server = pair.Server;
        var ents = server.EntMan;
        var shards = server.System<WGShardSystem>();
        WGShard home = default!;
        await server.WaitPost(() => home = shards.Create(Wild, 61));
        await Until(pair, () => home is { State: WGShardState.Awake, Busy: false }, "the first zone is there");

        EntityUid body = default;
        List<Entity<WGGateComponent>> gates = default!;
        await server.WaitAssertion(() =>
        {
            gates = Gates(pair, home);
            Assert.That(gates, Has.Count.EqualTo(4));
            Assert.That(gates.Count(gate => gate.Comp.Marked), Is.EqualTo(1));
            Assert.That(gates.Select(gate => gate.Comp.State), Is.All.EqualTo(WGGateState.Dark));

            body = ents.SpawnAttachedTo("MobHuman", new EntityCoordinates(home.Map!.Value, default(Vector2)));
            var minds = server.System<SharedMindSystem>();
            minds.TransferTo(minds.GetOrCreateMind(server.ResolveDependency<IPlayerManager>().Sessions.Single().UserId), body, ghostCheckOverride: true, createGhost: false);

            var log = ents.SpawnAtPosition("Log", new EntityCoordinates(home.Map!.Value, default(Vector2)));
            Assert.That(server.System<WGGateSystem>().ThoughtOf(body), Is.Null);
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(body, log), Is.True);
            Assert.That(server.System<WGGateSystem>().ThoughtOf(body)?.ID, Is.EqualTo("WGThoughtWood"));
        });
        await pair.RunTicksSync(30);
        Assert.That(shards.Shards, Has.Count.EqualTo(1), "nothing is built before somebody comes near");

        var first = gates.First(gate => !gate.Comp.Marked);
        void StandBy(WGShard shard, WGGateSpot spot, int steps)
        {
            server.System<SharedTransformSystem>().SetCoordinates(body, new EntityCoordinates(shard.Map!.Value, spot.Tile(32, steps) + new Vector2(0.5f, 0.5f)));
        }

        await server.WaitPost(() => StandBy(home, first.Comp.Spot, 5));
        await Until(pair, () => first.Comp.State == WGGateState.Open, "the gate is open");
        var wild = shards.Shards.Single(shard => shard.Id == ents.GetComponent<WGGatesComponent>(home.Map!.Value).Behind[first.Comp.Index]);
        Assert.That(ents.GetComponent<TransformComponent>(body).MapUid, Is.EqualTo(home.Map), "nobody is taken from five steps away");

        await server.WaitPost(() => StandBy(home, first.Comp.Spot, 0));
        await Until(pair, () => ents.GetComponent<TransformComponent>(body).MapUid == wild.Map, "they have gone through");
        await server.WaitAssertion(() =>
        {
            var working = Gates(pair, wild).Select(gate => ents.GetComponent<TransformComponent>(gate).LocalPosition.Floored()).ToList();
            var spot = first.Comp.Spot;
            var far = WGGatePlanner.Beside(spot.Opposite(), working, 32)!.Value.Tile(32);
            var at = ents.GetComponent<TransformComponent>(body).LocalPosition;
            Assert.That((at - far).Length(), Is.LessThan(12), "they come out on the far side");
            Assert.That(working.Min(gate => (gate - at.Floored()).Length), Is.GreaterThan(2), "and not right by a gate that leads on");
            var arches = ents.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            var standing = new List<Vector2i>();
            while (arches.MoveNext(out var meta, out var arch))
            {
                if (meta.EntityPrototype?.ID == "WGGateArrival" && arch.MapUid == wild.Map)
                    standing.Add(arch.LocalPosition.Floored());
            }

            Assert.That(standing, Is.EqualTo(new[] { far }), "a dark arch stands there");
            Assert.That(working.Min(gate => (gate - far).Length), Is.GreaterThanOrEqualTo(WGGatePlanner.Apart), "away from those that lead on");
        });

        // The marked one leads nowhere without a game mode that says where.
        var marked = Gates(pair, wild).Single(gate => gate.Comp.Marked);
        await server.WaitPost(() => StandBy(wild, marked.Comp.Spot, 0));
        await pair.RunTicksSync(30);
        Assert.That(ents.GetComponent<TransformComponent>(body).MapUid, Is.EqualTo(wild.Map));
        Assert.That(marked.Comp.State, Is.EqualTo(WGGateState.Dark));

        // To disk and back: new arches in the same places, and the same zone behind them.
        await server.WaitAssertion(() => Assert.That(shards.Store(home), Is.True));
        await Until(pair, () => home is { State: WGShardState.Stored, Busy: false }, "the first zone is on disk");
        await server.WaitPost(() => shards.Wake(home));
        await Until(pair, () => home is { State: WGShardState.Awake, Busy: false }, "the first zone is back");
        await server.WaitAssertion(() =>
        {
            var again = Gates(pair, home);
            Assert.That(again.Select(gate => gate.Comp.Spot), Is.EqualTo(gates.Select(gate => gate.Comp.Spot)));
            Assert.That(ents.GetComponent<WGGatesComponent>(home.Map!.Value).Behind[first.Comp.Index], Is.EqualTo(wild.Id));
        });
        await Return(pair);
    }
}