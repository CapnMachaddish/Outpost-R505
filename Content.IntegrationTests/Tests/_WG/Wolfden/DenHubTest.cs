#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Shards;
using Content.Server._WG.PlanetCities;
using Content.Server._WG.Shards;
using Content.Server._WG.Traders;
using Content.Server._WG.Wolfden;
using Content.Shared._WG.Shards;
using Content.Shared._WG.Traders;
using Content.Shared._WG.Wolfden;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Humanoid;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Mind;
using Content.Shared.RCD.Components;
using Content.Shared.RCD.Systems;
using Robust.Shared;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Wolfden;

/// <summary>The hub: a new place every time around a middle that stays for the season.</summary>
[TestFixture]
public sealed class DenHubTest
{
    private const string Camp = "WGHubTentCamp";

    private static async Task<TestPair> Pair(string form = Camp, WGHubFolk folk = WGHubFolk.PlayersOnly, bool enabled = true)
    {
        var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true, Connected = true, DummyTicker = true });
        await pair.Server.WaitPost(() =>
        {
            var cfg = pair.Server.CfgMan;
            cfg.SetCVar(CVars.GameAutoPauseEmpty, false);
            cfg.SetCVar(WGShardCVars.PracticeTrips, 0);
            cfg.SetCVar(WGShardCVars.SliceMs, 50f);
            ShardLoadTest.NoLimits(cfg);
            cfg.SetCVar(WGShardCVars.Enabled, true);
            cfg.SetCVar(WGDenCVars.Season, 7);
            cfg.SetCVar(WGDenCVars.HubNumber, 4711);
            cfg.SetCVar(WGDenCVars.HubForm, form);
            cfg.SetCVar(WGDenCVars.HubFolk, $"{folk}");
            cfg.SetCVar(WGDenCVars.Enabled, enabled);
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

    private static async Task Until(TestPair pair, Func<bool> done, string what, int ticks = 3)
    {
        for (var i = 0; i < 18000 / ticks; i++)
        {
            if (done())
                return;

            await pair.RunTicksSync(ticks);
        }

        Assert.Fail($"Waited too long until {what}.");
    }

    /// <summary>Everything with a place on the map, by prototype and tile, within so many tiles of the middle.</summary>
    private static HashSet<(string, Vector2i)> Around(IEntityManager entMan, EntityUid map, float least, float most)
    {
        var found = new HashSet<(string, Vector2i)>();
        var query = entMan.AllEntityQueryEnumerator<TransformComponent, MetaDataComponent>();
        while (query.MoveNext(out _, out var xform, out var meta))
        {
            var reach = xform.LocalPosition.Length();
            if (xform.ParentUid == map && reach >= least && reach < most && meta.EntityPrototype is { } proto)
                found.Add((proto.ID, xform.LocalPosition.Floored()));
        }

        return found;
    }

    [Test]
    public async Task AHubStandsAndTheNextKeepsItsMiddle()
    {
        var pair = await Pair();
        var server = pair.Server;
        var entMan = server.EntMan;
        var den = server.System<WGDenSystem>();
        var shards = server.System<WGShardSystem>();
        var damage = server.System<DamageableSystem>();

        await Until(pair, () => den.HubMap != null, "the hub stands");
        var first = den.HubMap!.Value;
        var shard = shards.Shards.Single();
        await TestContext.Out.WriteLineAsync($"Hub: {den.Hub}. {shard.Things} things. {string.Join("; ", shard.Work.Select(work => $"{work.Key}: {work.Value}"))}");

        HashSet<(string, Vector2i)> middle = new(), camp = new();
        EntityUid visitor = default, seat = default, crate = default, left = default;
        var minds = server.System<SharedMindSystem>();
        var blow = new DamageSpecifier(server.ProtoMan.Index<DamageTypePrototype>("Blunt"), 100);
        await server.WaitAssertion(() =>
        {
            var stones = Stones(entMan, first);
            Assert.That(stones, Has.Count.EqualTo(1), "one stone stands in the hub");
            Assert.That(entMan.GetComponent<TransformComponent>(stones[0]).LocalPosition.Floored(), Is.EqualTo(Vector2i.Zero), "it stands in the exact middle");
            Assert.That(entMan.GetComponent<MapComponent>(first).MapPaused, Is.False);
            Assert.That(entMan.GetComponent<LightCycleComponent>(first).MinLightLevel, Is.GreaterThan(0), "its nights aren't pitch black");

            middle = Around(entMan, first, 0, 7.5f);
            camp = Around(entMan, first, 12, 200);
            Assert.That(camp.Count(thing => thing.Item1.StartsWith("AU14PropTent")), Is.GreaterThan(10), "a camp has tents");
            Assert.That(entMan.GetComponent<WGDenHubComponent>(first).Arrivals, Is.Not.Empty, "there is a road around the clearing to arrive on");

            var near = new WGBuildHereAttemptEvent(first, new EntityCoordinates(first, new Vector2(4.5f, 0.5f)));
            entMan.EventBus.RaiseEvent(EventSource.Local, ref near);
            Assert.That(near.Refused, Is.Not.Null, "nobody builds right by the stone");
            var far = new WGBuildHereAttemptEvent(first, new EntityCoordinates(first, new Vector2(30.5f, 0.5f)));
            entMan.EventBus.RaiseEvent(EventSource.Local, ref far);
            Assert.That(far.Refused, Is.Null, "farther off anybody may");

            Assert.That(shards.Store(shard), Is.False, "a hub never goes to disk");

            damage.TryChangeDamage(stones[0], blow, ignoreResistances: true);
        });

        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            // Somebody in a chair, which has to come along, and somebody whose player has left.
            visitor = entMan.SpawnAtPosition("MobHuman", new EntityCoordinates(first, new Vector2(20.5f, 20.5f)));
            server.PlayerMan.SetAttachedEntity(server.PlayerMan.Sessions.Single(), visitor);
            seat = entMan.SpawnAtPosition("ChairWood", new EntityCoordinates(first, new Vector2(20.5f, 20.5f)));
            Assert.That(server.System<SharedBuckleSystem>().TryBuckle(visitor, visitor, seat), Is.True);
            left = entMan.SpawnAtPosition("MobHuman", new EntityCoordinates(first, new Vector2(23.5f, 20.5f)));
            minds.TransferTo(minds.CreateMind(null, "Somebody"), left);
            crate = entMan.SpawnAtPosition("CrateWood", new EntityCoordinates(first, new Vector2(21.5f, 20.5f)));
            Assert.That(den.Renew(number: 1234), Is.True);
            Assert.That(den.Renew(number: 1235), Is.False, "one at a time");
            Assert.That(den.HubMap, Is.EqualTo(first), "the old one stays until the new one is done");
        });

        // It is struck once more when the next one stands already, but isn't the hub yet. That is a tick at least.
        await Until(pair, () => entMan.Count<WGDenStoneComponent>() == 2, "the next stone stands", ticks: 1);
        await server.WaitAssertion(() =>
        {
            Assert.That(den.HubMap, Is.EqualTo(first));
            damage.TryChangeDamage(Stones(entMan, first).Single(), blow, ignoreResistances: true);
        });

        await Until(pair, () => den.Hub?.Number == 1234 && shards.Shards.Count == 1, "the second hub stands and the first is gone");
        await Until(pair, () => entMan.HasComponent<WGDenVisitorComponent>(visitor), "they know what one makes here");
        await server.WaitAssertion(() =>
        {
            var second = den.HubMap!.Value;
            Assert.That(entMan.EntityExists(first), Is.False);
            Assert.That(entMan.EntityExists(crate), Is.False, "things stay behind");
            Assert.That(entMan.GetComponent<TransformComponent>(visitor).MapUid, Is.EqualTo(second), "people come over");
            Assert.That(entMan.GetComponent<TransformComponent>(seat).MapUid, Is.EqualTo(second), "and what they sit in");
            Assert.That(entMan.GetComponent<BuckleComponent>(visitor).BuckledTo, Is.EqualTo(seat), "still sitting in it");
            Assert.That(entMan.GetComponent<TransformComponent>(left).MapUid, Is.EqualTo(second), "also those whose players have left");

            var stone = Stones(entMan, second).Single();
            Assert.That(entMan.GetComponent<DamageableComponent>(stone).TotalDamage.Float(), Is.EqualTo(200).Within(5), "the stone is still hurt, by the last blow as well");
            Assert.That(Around(entMan, second, 0, 7.5f), Is.SupersetOf(middle.Where(thing => thing.Item1.StartsWith("Coyote") || thing.Item1.StartsWith("CitadelRP"))),
                "the same things grow in the middle");
            Assert.That(Around(entMan, second, 12, 200).Intersect(camp).Count(), Is.LessThan(camp.Count / 2), "the rest is another place");
        });

        await Return(pair);
    }

    /// <summary>
    /// The file of the last hub can't be read. Whoever sleeps in it is told after another try instead of waiting for ever, and
    /// gets their body once the file is whole again.
    /// </summary>
    [Test]
    public async Task AnOldHubThatCantBeReadHoldsNobodyUp()
    {
        var pair = await Pair(enabled: false);
        var server = pair.Server;
        var entMan = server.EntMan;
        var shards = server.System<WGShardSystem>();
        var den = server.System<WGDenSystem>();
        var minds = server.System<SharedMindSystem>();
        var player = server.PlayerMan.Sessions.Single();
        WGShard old = default!;
        await server.WaitPost(() => old = shards.Create("WGShardDenHub", 99));
        await Until(pair, () => old is { State: WGShardState.Awake, Busy: false }, "the last hub stands");
        await server.WaitPost(() =>
        {
            var body = entMan.SpawnAtPosition("MobHuman", new EntityCoordinates(old.Map!.Value, new Vector2(20.5f, 20.5f)));
            minds.TransferTo(minds.GetOrCreateMind(player.UserId), body, ghostCheckOverride: true, createGhost: false);
        });
        await pair.RunTicksSync(5);
        await server.WaitPost(() =>
        {
            shards.SaveAllNow();
            if (minds.TryGetMind(player.UserId, out var mind))
                minds.WipeMind(mind.Value);
            shards.Killed();

            // From here on the last hub is only woken once there is another.
            server.CfgMan.SetCVar(WGDenCVars.Enabled, true);
        });
        await Until(pair, () => shards.Listed, "the list is read");
        Assert.That(shards.TryGetSleeper(player.UserId, out var last), Is.True);
        old = last!;

        var disk = server.ResolveDependency<IResourceManager>().UserData;
        var path = new ResPath("/shards") / old.Id.ToString("N") / old.File!;
        byte[] whole;
        await using (var file = disk.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            using var copy = new MemoryStream();
            await file.CopyToAsync(copy);
            whole = copy.ToArray();
        }

        async Task Write(ReadOnlyMemory<byte> bytes)
        {
            await using var file = disk.Open(path, FileMode.Create, FileAccess.Write, FileShare.None);
            await file.WriteAsync(bytes);
        }

        var failure = pair.ServerLogHandler.FailureLevel;
        pair.ServerLogHandler.FailureLevel = LogLevel.Fatal;
        await Write(whole.AsMemory(0, whole.Length / 2));
        Assert.That(old.State, Is.EqualTo(WGShardState.Stored), "it waits for the next hub");
        await Until(pair, () => den.HubMap != null && old is { Busy: false, Fault: not null }, "the next hub stands and the last can't be read");
        await server.WaitAssertion(() => Assert.That(shards.Return(player), Is.True));
        await Until(pair, () => !shards.IsReturning(player.UserId), "they no longer wait");
        Assert.That(old is { State: WGShardState.Stored, Fault: not null }, Is.True);

        await Write(whole);
        pair.ServerLogHandler.FailureLevel = failure;
        await server.WaitAssertion(() => Assert.That(shards.Return(player), Is.True, "their body isn't given up"));
        await Until(pair, () => player.AttachedEntity is { } at && entMan.GetComponent<TransformComponent>(at).MapUid == den.HubMap, "they are in the next hub");
        await Until(pair, () => !shards.Shards.Contains(old), "the last one is gone");
        await Return(pair);
    }

    /// <summary>Shops in the open have a counter with nothing else on it, and room for who stands before it.</summary>
    [Test]
    public async Task ShopsInTheOpenHaveRoom()
    {
        var pair = await Pair(Camp, WGHubFolk.Residents);
        var server = pair.Server;
        var entMan = server.EntMan;
        var den = server.System<WGDenSystem>();
        await Until(pair, () => den.HubMap != null, "the camp stands");
        await server.WaitAssertion(() =>
        {
            var map = den.HubMap!.Value;
            var grid = entMan.GetComponent<MapGridComponent>(map);
            var maps = server.System<SharedMapSystem>();
            List<string?> On(Vector2i tile) => maps.GetAnchoredEntities(map, grid, tile).Select(uid => entMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID).ToList();
            var keepers = Around(entMan, map, 0, 200).Where(thing => thing.Item1.StartsWith("WGDenKeeper")).ToList();
            Assert.That(keepers, Has.Count.GreaterThan(3));
            foreach (var (_, at) in keepers)
            {
                Assert.That(On(at - new Vector2i(0, 1)), Is.EqualTo(new[] { "TableWood" }), $"the counter south of {at}");
                Assert.That(On(at - new Vector2i(0, 2)), Is.Empty, $"before the counter south of {at}");
            }
        });
        await Return(pair);
    }

    /// <summary>A city stands with its houses, lamps and people, or without the people.</summary>
    [TestCase("WGHubDenseCity", WGHubFolk.Residents)]
    [TestCase("WGHubEmptyCity", WGHubFolk.PlayersOnly)]
    public async Task ACityCanBeTheHub(string form, WGHubFolk folk)
    {
        var pair = await Pair(form, folk);
        var server = pair.Server;
        var entMan = server.EntMan;
        var den = server.System<WGDenSystem>();
        Assert.That(den.Buildable().Select(one => one.ID), Does.Contain(form));
        await server.WaitAssertion(() =>
        {
            // Whatever the number would give: nobody lives where it is deserted, and elsewhere those who are wanted.
            Assert.That(den.Describe(99, "WGHubEmptyCity", WGHubFolk.Residents).Folk, Is.EqualTo(WGHubFolk.PlayersOnly));
            Assert.That(den.Describe(99, "WGHubDenseCity"), Is.EqualTo(den.Describe(99, "WGHubDenseCity", folk)));
            Assert.That(den.Describe(99, "WGHubDenseCity", WGHubFolk.Few).Folk, Is.EqualTo(WGHubFolk.Few), "and not those of the settings");
        });
        await Until(pair, () => den.HubMap != null, "the city stands");
        var shard = server.System<WGShardSystem>().Shards.Single();
        await TestContext.Out.WriteLineAsync($"Hub: {den.Hub}. {shard.Things} things. {string.Join("; ", shard.Work.Select(work => $"{work.Key}: {work.Value}"))}");

        await server.WaitAssertion(() =>
        {
            var map = den.HubMap!.Value;
            Assert.That(den.Hub!.Value.Form.Id, Is.EqualTo(form));
            Assert.That(Stones(entMan, map), Has.Count.EqualTo(1));
            var things = Around(entMan, map, 12, 200);
            Assert.That(things.Count(thing => thing.Item1.Contains("Wall")), Is.GreaterThan(500), "it has houses");
            Assert.That(things.Count(thing => thing.Item1.Contains("Door")), Is.GreaterThan(30), "with doors");
            Assert.That(things.Any(thing => thing.Item1 is "WGCityFrontDoor" or "WGCityBackDoor"), Is.False, "no marks are left");
            var lamps = things.Count(thing => thing.Item1 == "WGDenStreetLamp");
            var dead = things.Count(thing => thing.Item1 == "WGDenStreetLampOut");
            Assert.That(folk == WGHubFolk.Residents ? lamps > dead : dead > lamps, Is.True, $"{lamps} lamps burn and {dead} don't");

            var people = 0;
            var roof = entMan.GetComponent<RoofComponent>(map);
            var grid = entMan.GetComponent<MapGridComponent>(map);
            var query = entMan.AllEntityQueryEnumerator<HumanoidAppearanceComponent, TransformComponent>();
            while (query.MoveNext(out _, out _, out var xform))
            {
                if (xform.MapUid != map)
                    continue;

                people++;
                Assert.That(server.System<SharedRoofSystem>().IsRooved((map, grid, roof), xform.LocalPosition.Floored()), Is.True, "they are at home");
            }

            Assert.That(people, folk == WGHubFolk.Residents ? Is.GreaterThan(15) : Is.Zero);

            // The first six shops are six different ones.
            var keepers = things.Select(thing => thing.Item1).Where(id => id.StartsWith("WGDenKeeper")).ToList();
            Assert.That(keepers.Distinct().Count(), folk == WGHubFolk.Residents ? Is.EqualTo(Math.Min(6, keepers.Count)).And.GreaterThan(3) : Is.Zero);
            var traders = entMan.AllEntityQueryEnumerator<TraderComponent, TransformComponent>();
            while (traders.MoveNext(out var trader, out var comp, out var place))
            {
                if (place.MapUid != map)
                    continue;

                server.System<TraderSystem>().RefreshTable((trader, comp));
                Assert.That(comp.Table, Is.Not.Null, "a keeper stands at a counter");
            }
        });
        await Return(pair);
    }

    [Test]
    public async Task TheStoneStirsWhileItHasAReason()
    {
        var pair = await Pair();
        var server = pair.Server;
        var entMan = server.EntMan;
        var den = server.System<WGDenSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var stone = entMan.GetComponent<WGDenStoneComponent>(entMan.SpawnAtPosition("WGDenScion", map.GridCoords));
            Assert.That(stone.Mood, Is.EqualTo(WGDenStoneMood.Asleep));
            den.Stir("a test", 1);
            Assert.That(stone.Mood, Is.EqualTo(WGDenStoneMood.Restless));
            den.Stir("another", 1);
            Assert.That(stone.Mood, Is.EqualTo(WGDenStoneMood.Awake), "reasons add up");
            den.Stir("a test", 0.1f);
            Assert.That(stone.Mood, Is.EqualTo(WGDenStoneMood.Restless), "the same reason again takes the place of the last");
            Assert.That(den.Calm("another"), Is.True);
            Assert.That(den.Calm("another"), Is.False);
            den.Calm("a test");
            Assert.That(stone.Mood, Is.EqualTo(WGDenStoneMood.Asleep));
        });

        await Return(pair);
    }

    /// <summary>Nobody builds by the stone with an RCD either.</summary>
    [Test]
    public async Task AnRcdRespectsTheStone()
    {
        var pair = await Pair();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var maps = server.System<SharedMapSystem>();
            for (var x = 0; x < 4; x++)
            {
                maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, 0), map.Tile.Tile);
            }

            // An arm's length from where the wall would be.
            var stand = new EntityCoordinates(map.Grid.Owner, new Vector2(0.5f, 0.5f));
            var builder = entMan.SpawnAtPosition("MobHuman", stand);
            var rcd = entMan.SpawnAtPosition("RCD", stand);
            var system = server.System<RCDSystem>();
            Assert.That(system.TryGetMapGridData(new EntityCoordinates(map.Grid.Owner, new Vector2(1.5f, 0.5f)), out var place), Is.True);
            bool May() => system.IsRCDOperationStillValid(rcd, entMan.GetComponent<RCDComponent>(rcd), place!.Value, null, builder);
            Assert.That(May(), Is.True);
            var stone = entMan.SpawnAtPosition("WGDenScion", new EntityCoordinates(map.Grid.Owner, new Vector2(3.5f, 0.5f)));
            Assert.That(May(), Is.False);
            entMan.DeleteEntity(stone);
            Assert.That(May(), Is.True);
        });
        await Return(pair);
    }

    private static List<EntityUid> Stones(IEntityManager entMan, EntityUid map)
    {
        var found = new List<EntityUid>();
        var query = entMan.AllEntityQueryEnumerator<WGDenStoneComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapUid == map)
                found.Add(uid);
        }

        return found;
    }
}