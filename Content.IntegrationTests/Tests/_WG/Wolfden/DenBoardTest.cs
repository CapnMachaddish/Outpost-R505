#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Shards;
using Content.Server._WG.Boards;
using Content.Server._WG.PlanetCities;
using Content.Server._WG.Shards;
using Content.Server._WG.Wolfden;
using Content.Server._WG.Wolfden.Events;
using Content.Server._WG.Wolfden.Homes;
using Content.Shared._WG.Shards;
using Content.Shared._WG.Traders;
using Content.Shared._WG.Wolfden;
using Content.Shared.Humanoid;
using Content.Shared.Mind;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._WG.Wolfden;

/// <summary>The staff's pages about Wolfden, as the panel reads them.</summary>
[TestFixture]
public sealed class DenBoardTest
{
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

    /// <summary>Every page can be drawn and has its words, and what staff do with it is done and nothing else is.</summary>
    [Test]
    public async Task StaffSeeAndDoWhatThePagesSay()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true, Connected = true, DummyTicker = true });
        var server = pair.Server;
        var ents = server.EntMan;
        var boards = server.System<WGBoardSystem>();
        var den = server.System<WGDenSystem>();
        var homes = server.System<WGDenHomeSystem>();
        var events = server.System<WGDenEventSystem>();
        var shards = server.System<WGShardSystem>();
        var minds = server.System<SharedMindSystem>();
        await server.WaitAssertion(() => Assert.That(boards.Draw().Where(board => board.Id.StartsWith("den-")), Is.Empty, "a server without Wolfden has no pages about it"));
        await server.WaitPost(() =>
        {
            var cfg = server.CfgMan;
            cfg.SetCVar(CVars.GameAutoPauseEmpty, false);
            ShardLoadTest.NoLimits(cfg);
            cfg.SetCVar(WGShardCVars.PracticeTrips, 0);
            cfg.SetCVar(WGShardCVars.SliceMs, 50f);
            cfg.SetCVar(WGShardCVars.HalfSize, 48);
            cfg.SetCVar(WGShardCVars.EmptySeconds, 100000f);
            cfg.SetCVar(WGShardCVars.Enabled, true);
            cfg.SetCVar(WGDenCVars.HubNumber, 4711);
            cfg.SetCVar(WGDenCVars.HubForm, "WGHubTentCamp");
            cfg.SetCVar(WGDenCVars.HubFolk, nameof(WGHubFolk.Residents));
            cfg.SetCVar(WGDenCVars.Enabled, true);
        });
        await Until(pair, () => den.HubMap != null, "the hub stands");

        var player = server.PlayerMan.Sessions.Single();
        await server.WaitPost(() =>
        {
            var body = ents.SpawnAtPosition("MobHuman", den.ArrivalIn(den.HubMap!.Value)!.Value);
            minds.TransferTo(minds.GetOrCreateMind(player.UserId), body, ghostCheckOverride: true, createGhost: false);
            Assert.That(homes.Settle(player.UserId), Is.Not.Null);
        });
        var home = homes.HomeOf(player.UserId)!;
        await Until(pair, () => home is { State: WGShardState.Awake, Busy: false }, "their home is ready");

        async Task<WGBoardAnswer> Act(string board, string action, string row = "", params (string, string)[] values)
        {
            Task<WGBoardAnswer>? doing = null;
            await server.WaitPost(() => doing = boards.Act("staff", board, action, row, values.ToDictionary(one => one.Item1, one => one.Item2)));
            await Until(pair, () => doing!.IsCompleted, $"{action} is done");
            return await doing!;
        }

        List<WGBoard> drawn = new();
        async Task Draw() => await server.WaitPost(() => drawn = boards.Draw());
        WGBoardTable Table(string id) => drawn.SelectMany(board => board.Tables).Single(table => table.Id == id);

        await Draw();
        Assert.That(drawn.Select(board => board.Id), Is.EqualTo(new[] { "den-1-hub", "den-2-trade", "den-3-people", "den-4-events" }));
        foreach (var board in drawn)
        {
            // A string that is missing is shown by its name.
            var words = new List<string> { board.Name, board.Help };
            words.AddRange(board.Facts.SelectMany(fact => new[] { fact.Name, fact.Value }));
            words.AddRange(board.Tables.SelectMany(table => table.Columns.Append(table.Name).Concat(table.Rows.SelectMany(row => row.Cells))));
            words.AddRange(board.Actions.SelectMany(action => new[] { action.Name, action.Help, action.Warning ?? "" }.Concat(action.Fields.SelectMany(field => field.Choices.Select(one => one.Name).Append(field.Name)))));
            Assert.That(words.Where(word => word.Contains("wg-")), Is.Empty, $"{board.Id} has all its words");
            foreach (var table in board.Tables)
            {
                Assert.That(table.Rows.Select(row => row.Cells.Count), Is.All.EqualTo(table.Columns.Count), $"{table.Id} has a cell for each column");
                Assert.That(table.Rows.SelectMany(row => row.Actions).Except(board.Actions.Where(action => action.OnRow).Select(action => action.Id)), Is.Empty);
            }
        }

        // The hub: a preview changes nothing, and the same number gives the same plan.
        var first = await Act("den-1-hub", "preview", "", ("form", "WGHubDenseCity"), ("number", "99"));
        var again = await Act("den-1-hub", "preview", "", ("form", "WGHubDenseCity"), ("number", "99"));
        Assert.That(first.Ok, Is.True, first.Says);
        Assert.That(first.Map!.Cells, Has.Length.EqualTo(first.Map.Width * first.Map.Width));
        Assert.That(first.Map.Cells, Is.EqualTo(again.Map!.Cells));
        Assert.That(first.Map.Cells.Distinct().Select(letter => $"{letter}"), Is.EquivalentTo(first.Map.Legend.Select(one => one.Letter)), "each colour is named");
        Assert.That(den.Building, Is.Null);
        Assert.That((first.Changed, first.Values!["number"], first.Values["form"]), Is.EqualTo((false, "99", "WGHubDenseCity")));

        Assert.That((await Act("den-1-hub", "stir", "", ("cause", "a test"), ("strength", "2"))).Changed, Is.True);
        Assert.That(den.Mood, Is.EqualTo(WGDenStoneMood.Awake));
        Assert.That((await Act("den-1-hub", "calm", "a test")).Ok, Is.True);
        Assert.That(den.Mood, Is.EqualTo(WGDenStoneMood.Asleep));

        // What doesn't fit isn't done.
        Assert.That((await Act("den-1-hub", "stir", "", ("cause", "a test"), ("strength", "1000"))).Ok, Is.False);
        Assert.That((await Act("den-1-hub", "stir", "", ("strength", "1"))).Ok, Is.False);
        Assert.That((await Act("den-1-hub", "stir", "", ("cause", null!), ("strength", "1"))).Ok, Is.False);
        Assert.That((await Act("den-1-hub", "renew", "", ("form", "NoForm"))).Ok, Is.False);
        Assert.That((await Act("den-1-hub", "calm", "nothing")).Ok, Is.False);
        Assert.That((await Act("den-9", "renew")).Ok, Is.False);
        Assert.That(den.Causes, Is.Empty);

        // Trade: full shelves are full.
        var keeper = Table("keepers").Rows[0];
        var shopkeeper = ents.GetEntity(NetEntity.Parse(keeper.Id));
        async Task<int> Filled()
        {
            Assert.That((await Act("den-2-trade", "fill", keeper.Id)).Ok, Is.True);
            await Draw();
            return int.Parse(Table("keepers").Rows.Single(row => row.Id == keeper.Id).Cells[2]);
        }

        var full = await Filled();
        Assert.That(full, Is.GreaterThanOrEqualTo(int.Parse(keeper.Cells[2])).And.GreaterThan(0));
        await server.WaitPost(() =>
        {
            var left = ents.GetComponent<TraderShopComponent>(shopkeeper).Limited!;
            foreach (var item in left.Keys.ToList())
            {
                left[item] = 0;
            }
        });
        Assert.That(await Filled(), Is.EqualTo(full), "empty shelves are full again");

        // People: staff take somebody home and back.
        var me = $"{player.UserId.UserId}";
        EntityUid? Map() => ents.GetComponent<TransformComponent>(player.AttachedEntity!.Value).MapUid;
        Assert.That((await Act("den-3-people", "to-home", me)).Ok, Is.True);
        await Until(pair, () => Map() == home.Map, "they are at home");
        Assert.That((await Act("den-3-people", "delete", $"{home.Id}")).Ok, Is.False, "nobody's home is deleted with them in it");

        // Events: now, and later.
        Assert.That((await Act("den-4-events", "say", "", ("words", "Hello."), ("zone", $"{home.Id}"))).Ok, Is.True);
        var calm = server.ProtoMan.EnumeratePrototypes<WGDenEventPrototype>().First(one => one.Tone == WGDenTone.Calm && one.Kinds.Count == 0);
        Assert.That((await Act("den-4-events", "begin", "", ("event", calm.ID), ("zone", $"{home.Id}"))).Ok, Is.True);
        Assert.That((await Act("den-4-events", "begin", "", ("event", calm.ID), ("zone", "everywhere"), ("minutes", "60"))).Ok, Is.True);
        Assert.That(events.Planned, Has.Count.EqualTo(1));
        await Draw();
        Assert.That((await Act("den-4-events", "forget", Table("planned").Rows.Single().Id)).Ok, Is.True);
        Assert.That(events.Planned, Is.Empty);

        // Nobody is in the hub, so what is planned there can't begin. That stays to be seen.
        await server.WaitAssertion(() =>
        {
            shards.TryGetShard(den.HubMap!.Value, out var hub);
            var danger = server.ProtoMan.EnumeratePrototypes<WGDenEventPrototype>().FirstOrDefault(one => one.Tone == WGDenTone.Dangerous);
            Assert.That(danger == null || !events.Plan(danger, hub, TimeSpan.Zero), "nothing dangerous is planned for the hub");
            Assert.That(events.Plan(calm, hub, TimeSpan.Zero), Is.True);
        });
        await Until(pair, () => events.Planned.Single().Missed, "its time has come");
        Assert.That(events.Forget(events.Planned.Single().Id), Is.True);

        await Until(pair, () => shards.IsOpen(home), "the home has been saved");
        Assert.That((await Act("den-3-people", "to-hub", me)).Ok, Is.True);
        await Until(pair, () => Map() == den.HubMap, "they are back in the hub");

        // New land is made before anybody is taken home to it, and its owner is asked what it is to be like.
        Assert.That((await Act("den-3-people", "anew", $"{home.Id}")).Ok, Is.True);
        var asked = await Act("den-3-people", "to-home", me);
        Assert.That((asked.Ok, asked.Changed, homes.IsAsking(home)), Is.EqualTo((false, true, true)));
        await server.WaitPost(() => homes.Choose(home, null));
        for (var i = 0; i < 300 && !(await Act("den-3-people", "to-home", me)).Ok; i++)
        {
            await pair.RunTicksSync(10);
        }

        Assert.That(homes.TryGetHome(home, out var renewed) ? renewed.Resets : 0, Is.EqualTo(1));
        await Until(pair, () => Map() == home.Map && shards.IsOpen(home), "they are at home");
        Assert.That((await Act("den-3-people", "to-hub", me)).Ok, Is.True);
        await Until(pair, () => Map() == den.HubMap, "they are back in the hub again");

        // To somebody who sits in a locker is beside the locker. Within a zone it works as well.
        EntityUid guest = default;
        EntityUid locker = default;
        await server.WaitAssertion(() =>
        {
            var at = new EntityCoordinates(den.HubMap!.Value, new Vector2(20.5f, 0.5f));
            locker = ents.SpawnAtPosition("LockerSteel", at);
            guest = ents.SpawnAtPosition("MobHuman", at);
            Assert.That(server.System<SharedEntityStorageSystem>().Insert(guest, locker), Is.True);
            var load = ents.SpawnAtPosition("CrateWood", ents.GetComponent<TransformComponent>(player.AttachedEntity!.Value).Coordinates);
            Assert.That(server.System<PullingSystem>().TryStartPull(player.AttachedEntity!.Value, load), Is.True);
            Assert.That(homes.BringTo(player.AttachedEntity!.Value, guest), Is.True);
            Assert.That((ents.GetComponent<TransformComponent>(load).LocalPosition - at.Position).Length(), Is.LessThan(1), "what they pull comes along");
            var me2 = ents.GetComponent<TransformComponent>(player.AttachedEntity!.Value);
            Assert.That(me2.ParentUid, Is.EqualTo(den.HubMap));
            Assert.That((me2.LocalPosition - at.Position).Length(), Is.LessThan(1));
        });

        // A home changes hands, and can be deleted once it is empty.
        var friend = new NetUserId(Guid.NewGuid());
        await server.WaitPost(() =>
        {
            homes.TryGetHome(home, out var was);
            shards.SetNote(home, (was! with { Members = new Dictionary<Guid, WGDenMember> { [friend.UserId] = new("Friend", default) } }).Write());
        });
        Assert.That((await Act("den-3-people", "give", $"{home.Id}", ("player", "nobody at all"))).Ok, Is.False);
        Assert.That((await Act("den-3-people", "give", $"{home.Id}", ("player", "friend"))).Ok, Is.True);
        Assert.That(homes.HomeOf(friend), Is.EqualTo(home));
        Assert.That(homes.HomeOf(player.UserId), Is.Null);
        await Until(pair, () => shards.CountPeople(home) == 0, "nobody lives in it");
        Assert.That((await Act("den-3-people", "delete", $"{home.Id}")).Ok, Is.True);

        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(WGDenCVars.Enabled, false);
            foreach (var shard in shards.Shards.ToList())
            {
                shards.Delete(shard);
            }
        });
        await Until(pair, () => shards.Shards.Count == 0, "the zones are deleted");
        await server.WaitPost(() =>
        {
            var bodies = new List<EntityUid>();
            var query = ents.AllEntityQueryEnumerator<HumanoidAppearanceComponent>();
            while (query.MoveNext(out var body, out _))
            {
                bodies.Add(body);
            }

            bodies.ForEach(body => ents.DeleteEntity(body));
        });
        await pair.CleanReturnAsync();
    }
}
