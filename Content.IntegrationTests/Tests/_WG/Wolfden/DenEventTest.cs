#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Shards;
using Content.Server._WG.PlanetCities;
using Content.Server._WG.Shards;
using Content.Server._WG.Shards.Load;
using Content.Server._WG.Wolfden;
using Content.Server._WG.Wolfden.Events;
using Content.Shared._WG.Shards;
using Content.Shared._WG.Wolfden;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Mind;
using Robust.Shared;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._WG.Wolfden;

/// <summary>Things that happen in zones: each of them works, they come by themselves, and nobody gets hurt without a yes.</summary>
[TestFixture]
public sealed class DenEventTest
{
    private const string Danger = "WGDenEventTestDanger";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: wgDenEvent
  id: {Danger}
  name: wg-den-event-herd
  tone: Dangerous
  weight: 5
  parts:
  - !type:WGDenEventSpawn
    table:
      id: CrateWood
    reach: 3,6
";

    private static async Task<(TestPair Pair, WGShard Zone, EntityUid Body)> Pair()
    {
        var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true, Connected = true, DummyTicker = true });
        var server = pair.Server;
        await server.WaitPost(() =>
        {
            var cfg = server.CfgMan;
            cfg.SetCVar(CVars.GameAutoPauseEmpty, false);
            ShardLoadTest.NoLimits(cfg);
            cfg.SetCVar(WGShardCVars.PracticeTrips, 0);
            cfg.SetCVar(WGShardCVars.SliceMs, 50f);
            cfg.SetCVar(WGShardCVars.HalfSize, 32);
            cfg.SetCVar(WGShardCVars.EmptySeconds, 100000f);
            cfg.SetCVar(WGShardCVars.BlinkMinutes, 0f);
            cfg.SetCVar(WGShardCVars.Enabled, true);
            cfg.SetCVar(WGDenCVars.HubNumber, 4711);
            cfg.SetCVar(WGDenCVars.HubForm, "WGHubTentCamp");
            cfg.SetCVar(WGDenCVars.HubFolk, nameof(WGHubFolk.PlayersOnly));
            cfg.SetCVar(WGDenCVars.EventMinutes, 0f);
            cfg.SetCVar(WGDenCVars.Enabled, true);
        });
        var shards = server.System<WGShardSystem>();
        await Until(pair, () => server.System<WGDenSystem>().HubMap != null, "the hub stands");
        WGShard zone = default!;
        await server.WaitPost(() => zone = shards.Create("WGShardWild", 61));
        await Until(pair, () => zone is { State: WGShardState.Awake, Busy: false }, "the zone is there");
        EntityUid body = default;
        await server.WaitPost(() =>
        {
            body = server.EntMan.SpawnAtPosition("MobHuman", new EntityCoordinates(zone.Map!.Value, new Vector2(0.5f, 0.5f)));
            var minds = server.System<SharedMindSystem>();
            minds.TransferTo(minds.GetOrCreateMind(server.PlayerMan.Sessions.Single().UserId), body, ghostCheckOverride: true, createGhost: false);
        });
        await pair.RunTicksSync(5);
        return (pair, zone, body);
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

    private static int Things(TestPair pair) => pair.Server.EntMan.Count<WGDenEventThingComponent>();

    private static List<EntityUid> All(TestPair pair)
    {
        var all = new List<EntityUid>();
        var query = pair.Server.EntMan.AllEntityQueryEnumerator<WGDenEventThingComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            all.Add(uid);
        }

        return all;
    }

    [Test]
    public async Task EveryEventWorks()
    {
        var (pair, zone, body) = await Pair();
        var server = pair.Server;
        var events = server.System<WGDenEventSystem>();
        var all = server.ProtoMan.EnumeratePrototypes<WGDenEventPrototype>().Where(one => one.ID != Danger).ToList();
        Assert.That(all, Has.Count.GreaterThanOrEqualTo(8));
        Assert.That(all.Select(one => one.Tone), Has.None.EqualTo(WGDenTone.Dangerous));
        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(WGDenCVars.Enabled, false);
            Assert.That(events.Begin(zone, all[0]), Is.False, "nothing begins while Wolfden is off");
            server.CfgMan.SetCVar(WGDenCVars.Enabled, true);
        });
        foreach (var one in all)
        {
            var before = Things(pair);
            await server.WaitAssertion(() => Assert.That(events.Begin(zone, one), Is.True, one.ID));
            if (one.Parts.OfType<WGDenEventSpawn>().Any())
                Assert.That(Things(pair), Is.GreaterThan(before), $"{one.ID} brings something");
            await pair.RunTicksSync(30);
        }

        // What nobody is near goes again once its time is over. What somebody had in hand, if only for a moment, is theirs.
        var came = All(pair);
        EntityUid taken = default;
        await server.WaitAssertion(() =>
        {
            var hands = server.System<SharedHandsSystem>();
            taken = came.First(uid => server.EntMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID == "WGWildMushroom");
            Assert.That(hands.TryPickupAnyHand(body, taken, checkActionBlocker: false), Is.True);
            Assert.That(hands.TryDrop(body, taken, checkActionBlocker: false), Is.True);
            events.EndAll();
            server.System<WGDenSystem>().LeadToHub(body);
        });
        await Until(pair, () => came.All(uid => uid == taken || !server.EntMan.EntityExists(uid)), "it is all gone");
        await pair.RunTicksSync(150);
        Assert.That(server.EntMan.EntityExists(taken), Is.True, "what was picked up is still there");
        await Return(pair);
    }

    /// <summary>What came with an event goes to disk with its zone, and is still taken back after that.</summary>
    [Test]
    public async Task WhatCameIsTakenBackAfterALoad()
    {
        var (pair, zone, body) = await Pair();
        var server = pair.Server;
        var ents = server.EntMan;
        var events = server.System<WGDenEventSystem>();
        var shards = server.System<WGShardSystem>();
        await server.WaitAssertion(() =>
        {
            Assert.That(events.Begin(zone, server.ProtoMan.Index<WGDenEventPrototype>("WGDenEventFlock")), Is.True);
            Assert.That(All(pair), Has.Count.GreaterThan(1), "the whole flock counts");
            Assert.That(server.System<WGDenSystem>().LeadToHub(body), Is.True);
        });
        var before = Things(pair);
        await server.WaitAssertion(() => Assert.That(shards.Store(zone), Is.True));
        await Until(pair, () => zone is { State: WGShardState.Stored, Busy: false }, "it is on disk");
        await server.WaitPost(() => shards.Wake(zone));
        await Until(pair, () => zone is { State: WGShardState.Awake, Busy: false }, "it is back");
        await server.WaitAssertion(() =>
        {
            Assert.That(Things(pair), Is.EqualTo(before));
            var left = All(pair).ConvertAll(uid => (ents.GetComponent<WGDenEventThingComponent>(uid).Until - server.Timing.CurTime).TotalMinutes);
            Assert.That(left, Is.All.InRange(10, 15), "with the time it had left");
            events.EndAll();
        });
        await Until(pair, () => Things(pair) == 0, "it is gone");
        await Return(pair);
    }

    [Test]
    public async Task SomethingHappensByItself()
    {
        var (pair, zone, _) = await Pair();
        var server = pair.Server;
        var load = server.System<WGShardLoadSystem>();
        var events = server.System<WGDenEventSystem>();
        Assert.That(events.Fitting(zone).Select(one => one.ID), Has.None.EqualTo(Danger).And.Contains("WGDenEventFlock"));

        // Only the flock, so that there is something to count.
        await server.WaitPost(() =>
        {
            load.Ask(WGShardLoadStep.Quiet);
            server.CfgMan.SetCVar(WGDenCVars.EventMinutes, 0.02f);
        });
        for (var i = 0; i < 6; i++)
        {
            await pair.RunTicksSync(60);
            await server.WaitPost(() => load.Ask(WGShardLoadStep.Quiet));
        }

        Assert.That(Things(pair), Is.Zero, "a server with too much to do keeps quiet");
        await server.WaitPost(() => load.Ask(WGShardLoadStep.None));
        await Until(pair, () => Things(pair) > 0, "something has come");
        await server.WaitPost(() => server.CfgMan.SetCVar(WGDenCVars.EventMinutes, 0f));
        await Return(pair);
    }

    /// <summary>Everybody is asked before something dangerous, and whoever doesn't want it is led to the hub first.</summary>
    [Test]
    public async Task NobodyIsHurtWithoutAYes([Values] bool stays)
    {
        var (pair, zone, body) = await Pair();
        var server = pair.Server;
        var events = server.System<WGDenEventSystem>();
        var den = server.System<WGDenSystem>();
        var player = server.PlayerMan.Sessions.Single();
        var danger = server.ProtoMan.Index<WGDenEventPrototype>(Danger);
        await server.WaitAssertion(() =>
        {
            Assert.That(events.Begin(zone, danger), Is.True);
            Assert.That(events.Begin(zone, danger), Is.False, "one question at a time");
        });
        await pair.RunTicksSync(150);
        Assert.That(Things(pair), Is.Zero, "nothing begins before the answer");
        await server.WaitAssertion(() => Assert.That(events.Answer(player, stays), Is.True));
        EntityUid? MapOf() => server.EntMan.GetComponent<TransformComponent>(body).MapUid;
        if (stays)
        {
            await Until(pair, () => Things(pair) > 0, "it begins");
            Assert.That(MapOf(), Is.EqualTo(zone.Map));
        }
        else
        {
            await Until(pair, () => MapOf() == den.HubMap, "they are led to the hub");
            await pair.RunTicksSync(150);
            Assert.That(Things(pair), Is.Zero, "and with nobody left it doesn't begin");
        }

        await Return(pair);
    }
}
