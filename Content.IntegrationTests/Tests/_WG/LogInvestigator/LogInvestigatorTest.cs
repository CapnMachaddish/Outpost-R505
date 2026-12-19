#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.LogInvestigator;
using Content.Server.Administration.Logs;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Shared._WG.LogInvestigator;
using Content.Shared.Database;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.LogInvestigator;

/// <summary>The investigator's query, the positions written into logs, and its scripted reports.</summary>
[TestFixture]
public sealed class LogInvestigatorTest
{
    private const int MaxWaitTicks = 400;

    [Test]
    public async Task EveryLogTypeHasOneCategory()
    {
        await using var pair = await PoolManager.GetServerClient();
        var proto = pair.Server.ResolveDependency<IPrototypeManager>();

        var categorized = proto.EnumeratePrototypes<WGLogCategoryPrototype>().SelectMany(c => c.Types).ToList();
        Assert.Multiple(() =>
        {
            Assert.That(Enum.GetValues<LogType>().Except(categorized), Is.Empty, "Every log type needs a category in log_categories.yml.");
            Assert.That(categorized.GroupBy(t => t).Where(g => g.Count() > 1).Select(g => g.Key), Is.Empty, "A log type is in two categories.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task QueryFindsIdsTextAndPositions()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            AdminLogsEnabled = true,
            DummyTicker = false,
            Connected = true,
            Dirty = true,
        });
        var server = pair.Server;
        var logs = server.ResolveDependency<IAdminLogManager>();
        var db = server.ResolveDependency<IServerDbManager>();
        var ticker = server.System<GameTicker>();
        var map = await pair.CreateTestMap();

        EntityUid attacker = default, victim = default;
        await server.WaitPost(() =>
        {
            // On the test map's one tile, so both are on its grid.
            attacker = server.EntMan.SpawnAttachedTo(null, map.GridCoords);
            victim = server.EntMan.SpawnAttachedTo(null, map.GridCoords.Offset(new System.Numerics.Vector2(0.25f, 0f)));
            for (var i = 0; i < 3; i++)
            {
                logs.Add(LogType.MeleeHit, LogImpact.Medium,
                    $"{server.EntMan.ToPrettyString(attacker):actor} wgtest STRUCK {server.EntMan.ToPrettyString(victim):subject} number {i}");
            }
        });

        var query = new LogQuery { RoundId = ticker.RoundId, Entities = new[] { (int) attacker }, Text = "wgtest struck", Ascending = true };
        List<LogRow> rows = new();
        for (var i = 0; i < MaxWaitTicks && rows.Count < 3; i++)
        {
            await pair.RunTicksSync(5);
            (rows, _, _) = await db.GetInvestigatorLogsAsync(query, null, null, 10, false);
        }

        Assert.That(rows, Has.Count.EqualTo(3), "The three logs should be found by entity id and text, ignoring case.");
        var actor = rows[0].Refs.Single(r => r.Key == "actor");
        Assert.Multiple(() =>
        {
            Assert.That(actor.Id, Is.EqualTo((int) attacker));
            Assert.That(actor.Map, Is.Not.Null, "MeleeHit records positions.");
            Assert.That(actor.Grid, Is.EqualTo((int) map.Grid.Owner));
            Assert.That(rows[0].Refs.Any(r => r.Key == "subject" && r.Id == (int) victim));
        });

        // Paging by the last id never repeats a log.
        var seen = new List<int>();
        int? after = null;
        for (var page = 0; page < 4; page++)
        {
            var (pageRows, hasMore, _) = await db.GetInvestigatorLogsAsync(query, null, after, 1, false);
            seen.AddRange(pageRows.Select(r => r.Id));
            if (!hasMore)
                break;
            after = pageRows[^1].Id;
        }

        Assert.That(seen, Is.EqualTo(rows.Select(r => r.Id)));

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RetriedPositionBatchIsStoredOnce()
    {
        // Dirty: it writes rows the next borrower of this pair shouldn't see.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var db = pair.Server.ResolveDependency<IServerDbManager>();
        var at = new DateTime(2026, 11, 26, 12, 0, 0, 123, DateTimeKind.Utc);
        var round = 987_654;
        var players = new[] { Guid.NewGuid(), Guid.NewGuid() };

        List<WolfgatePlayerPosition> Batch()
        {
            return players.Select(p => new WolfgatePlayerPosition
            {
                RoundId = round, SampledAt = at, PlayerUserId = p, MapId = 1, X = 1, Y = 2, Alive = true, EntityName = "x",
            }).ToList();
        }

        // The second write stands in for a retry after a commit whose acknowledgement was lost.
        await db.AddPlayerPositionsAsync(Batch());
        await db.AddPlayerPositionsAsync(Batch());

        var stored = await db.GetPlayerPositionsAsync(round, at.AddSeconds(-1), at.AddSeconds(1));
        Assert.That(stored.Select(p => p.PlayerUserId), Is.EquivalentTo(players), "Each sample should be stored once.");

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ReportsLineUpWhatTheLogsSay()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var start = new DateTime(2026, 11, 26, 12, 0, 0, DateTimeKind.Utc);
        var alice = Guid.NewGuid();
        var bob = Guid.NewGuid();
        var carol = Guid.NewGuid();
        var dave = Guid.NewGuid();

        LogRef Ref(string key, int id, string name, Guid? player = null, int? grid = null)
        {
            return new LogRef(key, id, name, player, 1, grid, 10, 10);
        }

        await server.WaitAssertion(() =>
        {
            var combat = new List<LogRow>
            {
                // Bob's turret hits Alice; Bob fired the ship's guns a second earlier.
                new(1, LogType.BulletHit, LogImpact.High, start.AddSeconds(100), "turret hit Alice",
                    new[] { Ref("source", 50, "Hydra battery", grid: 900), Ref("target", 10, "Alice", alice) }, 40),
                new(2, LogType.MeleeHit, LogImpact.High, start.AddSeconds(110), "Alice hit Bob",
                    new[] { Ref("actor", 10, "Alice", alice), Ref("subject", 20, "Bob", bob), Ref("tool", 60, "knife") }, 15),
            };
            var guns = new List<LogRow>
            {
                new(3, LogType.ShipgunFired, LogImpact.High, start.AddSeconds(99), "Bob fired",
                    new[] { Ref("user", 20, "Bob", bob), Ref("entity", 900, "Femur") }, null),
            };

            var hits = LogReports.Hits(combat, guns);
            Assert.That(hits, Has.Count.EqualTo(2));
            Assert.Multiple(() =>
            {
                Assert.That(hits[0].AttackerPlayer, Is.EqualTo(bob), "The turret hit should be credited to its gunner.");
                Assert.That(hits[1].Weapon, Is.EqualTo("knife"));
            });

            // Alice dies 10 s after Bob's last hit; a fight 5 minutes later is a second fight.
            var states = new List<LogRow>
            {
                new(4, LogType.Damaged, LogImpact.Medium, start.AddSeconds(105), "Alice state changed from Alive to Critical",
                    new[] { Ref("user", 10, "Alice", alice) }, null),
                new(5, LogType.Damaged, LogImpact.Medium, start.AddSeconds(120), "Alice state changed from Critical to Dead",
                    new[] { Ref("user", 10, "Alice", alice) }, null),
            };
            var later = new LogRow(6, LogType.MeleeHit, LogImpact.High, start.AddSeconds(420), "Carol hit Bob",
                new[] { Ref("actor", 30, "Carol", carol), Ref("subject", 20, "Bob", bob) }, 5);
            // Bob hits Alice while she is down.
            var whileDown = new LogRow(7, LogType.MeleeHit, LogImpact.High, start.AddSeconds(112), "Bob hit Alice",
                new[] { Ref("actor", 20, "Bob", bob), Ref("subject", 10, "Alice", alice) }, 30);
            var allHits = LogReports.Hits(combat.Append(whileDown).Append(later), guns);

            var fights = LogReports.Fights(allHits);
            Assert.That(fights, Has.Count.EqualTo(2), "A 5 minute pause starts a new fight.");

            var report = LogReports.Encounter(new LogReports.EncounterData { Hits = allHits, States = states }, start);
            var fight = report.Sections.First(s => s.Title.StartsWith("Fight 1"));
            Assert.Multiple(() =>
            {
                Assert.That(fight.Lines[0], Does.Contain("Bob"), "Bob struck first, through his turret.");
                Assert.That(fight.Lines[0], Does.Contain("0:01:40"));
                Assert.That(fight.Lines[0], Does.Contain("uncertain"), "A turret credited by timing isn't sure.");
                Assert.That(fight.Lines.Any(l => l.Contains("died") && l.Contains("Bob")), "Alice's death names Bob as a likely cause.");
                Assert.That(fight.LineQueries, Is.Not.Null.And.All.Not.Null, "Every fight line shows the logs behind it.");
                Assert.That(report.Sections.Any(s => s.Lines.Any(l => l.Contains("while they were Critical"))), "Hitting Alice while down is flagged.");
                Assert.That(report.Sections.Any(s => s.Title.StartsWith("Fight 2")));
            });

            // The second phase starts after a quiet minute, whatever the kind of log.
            var timelineRows = new List<LogRow>(combat)
            {
                new(8, LogType.Chat, LogImpact.Low, start.AddSeconds(200), "Alice said hi", Array.Empty<LogRef>(), null),
            };
            var categories = new Dictionary<LogType, string> { [LogType.BulletHit] = "Combat", [LogType.MeleeHit] = "Combat", [LogType.Chat] = "Chat" };
            var timeline = LogReports.Timeline("Alice", timelineRows, categories, start);
            Assert.Multiple(() =>
            {
                Assert.That(timeline.Sections, Has.Count.EqualTo(2));
                Assert.That(timeline.Sections[0].Rows, Has.Count.EqualTo(2));
                Assert.That(timeline.Sections[0].Title, Does.StartWith("0:01:40"));
                Assert.That(timeline.Sections[0].Title, Does.Contain("Combat 2"));
                Assert.That(timeline.Sections[1].Rows!.Single().Id, Is.EqualTo(8));
            });

            // Positions are taken between the samples either side of the moment: Alice passes 5 m away at 100 s.
            var point = new LogPoint(1, 900, 0, 0, start.AddSeconds(100));
            var positions = new List<WolfgatePlayerPosition>
            {
                new() { PlayerUserId = alice, MapId = 1, GridId = 900, X = 0, Y = 0, SampledAt = start.AddSeconds(95), Alive = true, EntityName = "Alice" },
                new() { PlayerUserId = alice, MapId = 1, GridId = 900, X = 6, Y = 8, SampledAt = start.AddSeconds(105), Alive = true, EntityName = "Alice" },
                new() { PlayerUserId = bob, MapId = 1, GridId = 901, X = 100, Y = 0, SampledAt = start.AddSeconds(100), Alive = true, EntityName = "Bob" },
                new() { PlayerUserId = carol, MapId = 2, GridId = null, X = 0, Y = 0, SampledAt = start.AddSeconds(100), Alive = true, EntityName = "Carol" },
                new() { PlayerUserId = dave, MapId = 1, GridId = 900, X = 50, Y = 0, SampledAt = start.AddSeconds(100), Alive = true, EntityName = "Dave" },
                // Sampled close by, but 50 s later: that isn't where they were at the moment.
                new() { PlayerUserId = Guid.NewGuid(), MapId = 1, GridId = 900, X = 1, Y = 1, SampledAt = start.AddSeconds(150), Alive = true, EntityName = "Late" },
            };
            var nearby = LogReports.Nearby(point, 15, positions, new Dictionary<Guid, string> { [alice] = "alice" }, new HashSet<Guid> { alice });
            Assert.That(nearby, Has.Count.EqualTo(1), "Bob was too far; Carol was on another map; Dave shared the grid but was past the radius; Late came by after.");
            Assert.Multiple(() =>
            {
                Assert.That(nearby[0].Player, Is.EqualTo(alice));
                Assert.That(nearby[0].Distance, Is.EqualTo(5f).Within(0.01f));
                Assert.That(nearby[0].SameGrid);
                Assert.That(nearby[0].Spoke);
            });

            // Filters applied after reading: the role, an admin, damage and the prototype.
            var row = new LogRow(9, LogType.MeleeHit, LogImpact.High, start, "x",
                new[] { new LogRef("actor", 10, "Alice", alice, null, null, null, null, "MobHuman", true), Ref("subject", 20, "Bob", bob) }, 12);
            Assert.Multiple(() =>
            {
                Assert.That(LogInvestigatorEui.Passes(new LogQuery { Players = new[] { alice }, Role = LogRole.Attacker }, row));
                Assert.That(LogInvestigatorEui.Passes(new LogQuery { Players = new[] { alice }, Role = LogRole.Victim }, row), Is.False);
                Assert.That(LogInvestigatorEui.Passes(new LogQuery { AdminInvolved = true }, row));
                Assert.That(LogInvestigatorEui.Passes(new LogQuery { MinDamage = 20 }, row), Is.False);
                Assert.That(LogInvestigatorEui.Passes(new LogQuery { Prototype = "mobhuman" }, row));
            });
        });
        await pair.CleanReturnAsync();
    }
}
