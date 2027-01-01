#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Content.IntegrationTests.Pair;
using Content.Server._WG.LogInvestigator;
using Content.Server.Administration.Logs;
using Content.Server.Database;
using Content.Server.Symphony;
using Content.Shared._WG.LogInvestigator;
using Content.Shared.Database;
using Content.Shared.Symphony;
using Robust.Shared.GameObjects;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.LogInvestigator;

/// <summary>
/// The investigator's reports built with no admin session, as the Symphony endpoint builds them, against a small
/// past round written straight to the database; and what the endpoint answers.
/// </summary>
[TestFixture]
public sealed class LogReportBuilderTest
{
    private const int MaxWaitTicks = 600;
    private const int Ship = 900;

    /// <summary>A seeded round: Bob's ship shoots Alice, they trade blows, Alice dies, speaks and ghosts.</summary>
    private sealed record Seeded(int Round, DateTime Start, Guid Alice, Guid Bob, string AliceName, string BobName);

    [Test]
    public async Task EveryReportBuildsWithoutASession()
    {
        // Dirty: it writes rows the next borrower of this pair shouldn't see.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var seeded = await Seed(pair);
        var db = server.ResolveDependency<IServerDbManager>();
        var logs = server.ResolveDependency<IAdminLogManager>();
        var proto = server.ResolveDependency<IPrototypeManager>();

        var round = await OnServer(pair, () => LogRoundContext.LoadAsync(seeded.Round, logs, db, server.EntMan, default));
        Assert.That(round, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(round!.Start, Is.EqualTo(seeded.Start), "A past round starts at its first round-start spawn.");
            Assert.That(round.Players.Select(p => p.Username), Is.EquivalentTo(new[] { seeded.AliceName, seeded.BobName }));
            Assert.That(round.Players.Single(p => p.Id == seeded.Alice).Character, Is.EqualTo("Alice"), "A past round's character names come from its position samples.");
        });
        Assert.That(await OnServer(pair, () => LogRoundContext.LoadAsync(seeded.Round + 100_000, logs, db, server.EntMan, default)), Is.Null);

        async Task<LogReport> Build(LogReportKind kind, LogQuery query, LogPoint? point = null)
        {
            return await OnServer(pair, () => new LogReportBuilder(db, server.EntMan, proto, round!).Build(kind, query, point, 20, default));
        }

        var both = new[] { seeded.Alice, seeded.Bob };

        var encounter = await Build(LogReportKind.Encounter, new LogQuery { Players = both });
        var fight = encounter.Sections.FirstOrDefault(s => s.Title.StartsWith("Fight 1"));
        Assert.That(fight, Is.Not.Null, "The hits make a fight.");
        Assert.Multiple(() =>
        {
            Assert.That(encounter.Sections[0].Lines[0], Does.Contain($"Alice ({seeded.AliceName})"), "What it covered names the players by character and username.");
            Assert.That(fight!.Lines[0], Does.Contain("Bob").And.Contain("0:01:40"), "Bob struck first, through his ship's turret.");
            Assert.That(fight.LineQueries![0]!.Ids, Is.EqualTo(new[] { 3 }));
            Assert.That(fight.Lines.Any(l => l.Contains("died")), "Alice's death is in the fight.");
            Assert.That(encounter.Sections.Any(s => s.Rows?.Any(r => r.Id == 8) == true), "What was said is shown.");
            Assert.That(encounter.Sections.Any(s => s.Lines.Any(l => l.Contains($"Bob ({seeded.BobName})") && l.Contains(" m at "))), "Who was nearby at the first strike is listed.");
        });

        var timeline = await Build(LogReportKind.Timeline, new LogQuery { Players = new[] { seeded.Alice } });
        Assert.Multiple(() =>
        {
            Assert.That(timeline.Title, Does.Contain("Alice"));
            Assert.That(timeline.Sections.SelectMany(s => s.Rows ?? new List<LogRow>()).Select(r => r.Id), Is.SupersetOf(new[] { 1, 3, 4, 8, 9 }));
        });

        var nearby = await Build(LogReportKind.Nearby, new LogQuery(), new LogPoint(1, Ship, 10, 10, seeded.Start.AddSeconds(100)));
        Assert.Multiple(() =>
        {
            Assert.That(nearby.Sections.Single().Lines, Has.Count.EqualTo(2));
            Assert.That(nearby.Sections.Single().Lines[0], Does.Contain($"Alice ({seeded.AliceName})").And.Contain("same grid"));
        });

        var deaths = await Build(LogReportKind.Deaths, new LogQuery { Players = new[] { seeded.Alice } });
        var death = deaths.Sections.Single();
        Assert.Multiple(() =>
        {
            Assert.That(death.Title, Does.Contain("0:02:00").And.Contain("died"));
            Assert.That(death.LineQueries![0]!.Ids, Does.Contain(7).And.Contain(6), "The death stands on its log and the hits before it.");
            Assert.That(death.Rows!.Select(r => r.Id), Is.EquivalentTo(new[] { 8, 9 }), "What she did after: spoke and ghosted.");
        });

        var ship = await Build(LogReportKind.Ship, new LogQuery { Grid = Ship });
        Assert.Multiple(() =>
        {
            Assert.That(ship.Title, Does.Contain("Femur"), "A past round's ship is named from its gun logs.");
            Assert.That(ship.Sections[0].Rows!.Select(r => r.Id), Is.EqualTo(new[] { 10 }));
            Assert.That(ship.Sections[1].Lines, Has.Count.EqualTo(2), "Both were sampled aboard.");
        });

        // A kind without what it needs says so, as a refusal rather than a failure.
        Assert.ThrowsAsync<LogReportInputException>(() => Build(LogReportKind.Timeline, new LogQuery()));
        Assert.ThrowsAsync<LogReportInputException>(() => Build(LogReportKind.Ship, new LogQuery()));
        Assert.ThrowsAsync<LogReportInputException>(() => Build(LogReportKind.Nearby, new LogQuery()));

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EndpointAnswersTheReportAsJson()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var seeded = await Seed(pair);
        var system = server.System<SymphonyInvestigateSystem>();

        var body = new JsonObject
        {
            ["kind"] = "Encounter",
            ["round"] = seeded.Round,
            ["fromSeconds"] = null,
            ["toSeconds"] = null,
            ["players"] = new JsonArray(seeded.Alice.ToString(), seeded.Bob.ToString()),
            ["allPlayers"] = false,
            ["excludePlayers"] = new JsonArray(),
            ["entities"] = new JsonArray(),
            ["types"] = null,
            ["impacts"] = new JsonArray(1, 2),
            ["text"] = null,
            ["point"] = null,
            ["radius"] = 20,
        };
        var request = Read(body, out var problem);
        Assert.That(request, Is.Not.Null, problem);

        var json = await OnServer(pair, () => system.BuildAsync(request!, default));
        Assert.That(json, Is.Not.Null);
        var sections = json!["sections"]!.AsArray();
        var fight = sections.First(s => s!["title"]!.GetValue<string>().StartsWith("Fight 1"))!;
        Assert.Multiple(() =>
        {
            Assert.That(json["symphony_module"]!.GetValue<int>(), Is.EqualTo(SharedSymphony.ModuleVersion));
            Assert.That(json["kind"]!.GetValue<string>(), Is.EqualTo("Encounter"));
            Assert.That(json["round"]!.GetValue<int>(), Is.EqualTo(seeded.Round));
            Assert.That(json["title"]!.GetValue<string>(), Is.Not.Empty);
            Assert.That(fight["lines"]![0]!["logs"]!.AsArray().Select(n => n!.GetValue<int>()), Is.EqualTo(new[] { 3 }), "A line's logs are the ids behind it.");
            Assert.That(fight["logs"], Is.Null, "A section with no rows has no logs.");
            Assert.That(sections[0]!["lines"]![0]!["logs"], Is.Null, "A line with no logs behind it has none.");
            Assert.That(sections.Any(s => s!["logs"] is JsonArray rows && rows.Any(n => n!.GetValue<int>() == 8)), "A section's logs are its rows.");
            Assert.That(sections.SelectMany(s => s!["lines"]!.AsArray()).Select(l => l!["text"]!.GetValue<string>()), Has.None.Contains("[color"));
        });

        // The point of a Nearby report, and the ship of a Ship report from its entity id.
        body["kind"] = "nearby";
        body["point"] = new JsonObject { ["map"] = 1, ["grid"] = Ship, ["x"] = 10, ["y"] = 10, ["at"] = seeded.Start.AddSeconds(100).ToString("o") };
        var nearby = Read(body, out problem);
        Assert.That(nearby, Is.Not.Null, problem);
        Assert.That(nearby!.Point, Is.EqualTo(new LogPoint(1, Ship, 10, 10, seeded.Start.AddSeconds(100))));
        var nearbyJson = await OnServer(pair, () => system.BuildAsync(nearby, default));
        Assert.That(nearbyJson!["sections"]![0]!["lines"]!.AsArray(), Has.Count.EqualTo(2));

        body["kind"] = "Ship";
        body["entities"] = new JsonArray(Ship);
        Assert.That(Read(body, out _)!.Query.Grid, Is.EqualTo(Ship));

        // No such round.
        body["round"] = seeded.Round + 100_000;
        Assert.That(await OnServer(pair, () => system.BuildAsync(Read(body, out _)!, default)), Is.Null);

        // Each bad field is refused with a sentence.
        body["round"] = seeded.Round;
        foreach (var (field, value) in new (string, JsonNode?)[]
                 {
                     ("kind", "Autopsy"), ("kind", "7"), ("round", 0), ("round", "x"), ("fromSeconds", "soon"), ("players", new JsonArray("alice")),
                     ("types", new JsonArray(-5)), ("impacts", new JsonArray(99)), ("text", 4), ("radius", 1.5), ("allPlayers", "yes"),
                     ("point", new JsonObject { ["map"] = 1 }), ("entities", new JsonArray()),
                 })
        {
            var bad = body.DeepClone().AsObject();
            bad[field] = value;
            Assert.That(Read(bad, out problem), Is.Null, $"{field} = {value?.ToJsonString()} should be refused.");
            Assert.That(problem, Is.Not.Null.And.Not.Empty);
        }

        body["kind"] = "Deaths";
        body["players"] = new JsonArray();
        Assert.That(Read(body, out problem), Is.Null);
        Assert.That(problem, Does.Contain("players"));

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MetaNamesEveryTypeInOneCategory()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var proto = server.ResolveDependency<IPrototypeManager>();

        await server.WaitAssertion(() =>
        {
            var meta = SymphonyInvestigateSystem.Meta(proto);
            var types = meta["types"]!.AsArray().ToDictionary(t => t!["id"]!.GetValue<int>(), t => t!["name"]!.GetValue<string>());
            var impacts = meta["impacts"]!.AsArray().ToDictionary(t => t!["id"]!.GetValue<int>(), t => t!["name"]!.GetValue<string>());
            var categories = meta["categories"]!.AsArray();
            var categorized = categories.SelectMany(c => c!["types"]!.AsArray()).Select(t => t!.GetValue<int>()).ToList();

            Assert.Multiple(() =>
            {
                Assert.That(meta["symphony_module"]!.GetValue<int>(), Is.EqualTo(SharedSymphony.ModuleVersion));
                Assert.That(types.Keys, Is.EquivalentTo(Enum.GetValues<LogType>().Distinct().Select(t => (int) t)), "Every log type is listed.");
                Assert.That(types[(int) LogType.Chat], Is.EqualTo("Chat"));
                Assert.That(impacts.Keys, Is.EquivalentTo(Enum.GetValues<LogImpact>().Distinct().Select(i => (int) i)));
                Assert.That(impacts[(int) LogImpact.Low], Is.EqualTo("Low"));
                Assert.That(categorized, Is.EquivalentTo(types.Keys), "Every log type is in exactly one category.");
                Assert.That(categories.Select(c => c!["order"]!.GetValue<int>()), Is.Ordered);
                Assert.That(categories.Select(c => c!["id"]!.GetValue<string>()), Is.Unique);
                Assert.That(categories.Select(c => c!["name"]!.GetValue<string>()), Has.None.StartsWith("wg-"), "Category names are resolved through Fluent.");
                Assert.That(meta["reports"]!.AsArray().Select(r => r!.GetValue<string>()), Is.EqualTo(Enum.GetNames<LogReportKind>()));
            });
        });

        await pair.CleanReturnAsync();
    }

    private static SymphonyInvestigateSystem.ReportRequest? Read(JsonObject body, out string? problem)
    {
        using var document = JsonDocument.Parse(body.ToJsonString());
        return SymphonyInvestigateSystem.ReadRequest(document.RootElement, out problem);
    }

    /// <summary>Starts async work on the server's main thread, as the status host hands it over, and ticks until it is done.</summary>
    private static async Task<T> OnServer<T>(TestPair pair, Func<Task<T>> work)
    {
        Task<T> task = null!;
        await pair.Server.WaitPost(() => task = work());
        for (var i = 0; i < MaxWaitTicks && !task.IsCompleted; i++)
        {
            await pair.RunTicksSync(1);
        }

        Assert.That(task.IsCompleted, "The work never finished.");
        return await task;
    }

    private static async Task<Seeded> Seed(TestPair pair)
    {
        var db = pair.Server.ResolveDependency<IServerDbManager>();
        var alice = Guid.NewGuid();
        var bob = Guid.NewGuid();
        var aliceName = $"alice{alice.ToString("N")[..8]}";
        var bobName = $"bob{bob.ToString("N")[..8]}";
        await db.UpdatePlayerRecordAsync(new NetUserId(alice), aliceName, System.Net.IPAddress.Loopback, null);
        await db.UpdatePlayerRecordAsync(new NetUserId(bob), bobName, System.Net.IPAddress.Loopback, null);

        var round = await db.AddNewRound(await db.AddOrGetServer("wg-log-report-test"), alice, bob);
        var now = DateTime.UtcNow.AddHours(-2);
        var start = new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, now.Second, DateTimeKind.Utc);

        string Ref(int id, string name, Guid? player = null)
        {
            return player == null ? $"{{\"id\":{id},\"name\":\"{name}\"}}" : $"{{\"id\":{id},\"name\":\"{name}\",\"player\":\"{player}\"}}";
        }

        const string here = "{\"map\":1,\"grid\":900,\"x\":10,\"y\":10}";
        var aliceRef = Ref(10, "Alice", alice);
        var bobRef = Ref(20, "Bob", bob);

        AdminLog Log(int id, LogType type, double at, string message, string json, params Guid[] players)
        {
            return new AdminLog
            {
                RoundId = round,
                Id = id,
                Type = type,
                Impact = LogImpact.Medium,
                Date = start.AddSeconds(at),
                Message = message,
                Json = JsonDocument.Parse(json),
                Players = players.Select(p => new AdminLogPlayer { RoundId = round, LogId = id, PlayerUserId = p }).ToList(),
            };
        }

        await db.AddAdminLogs(new List<AdminLog>
        {
            Log(1, LogType.RoundStartJoin, 0, "Alice (10/n10) joined", $"{{\"entity\":{aliceRef}}}", alice),
            Log(2, LogType.ShipgunFired, 99, "Bob (20/n20) fired the guns of Femur (900/n900)",
                $"{{\"user\":{bobRef},\"entity\":{Ref(Ship, "Femur")}}}", bob),
            Log(3, LogType.BulletHit, 100, "Hydra battery (50/n50) hit Alice (10/n10)",
                $"{{\"source\":{Ref(50, "Hydra battery")},\"target\":{aliceRef},\"damage\":40,\"wgPos\":{{\"source\":{here},\"target\":{here}}}}}", alice),
            Log(4, LogType.MeleeHit, 110, "Alice (10/n10) hit Bob (20/n20)",
                $"{{\"actor\":{aliceRef},\"subject\":{bobRef},\"damage\":15,\"wgPos\":{{\"actor\":{here},\"subject\":{here}}}}}", alice, bob),
            Log(5, LogType.Damaged, 105, "Alice (10/n10) state changed from Alive to Critical", $"{{\"user\":{aliceRef}}}", alice),
            Log(6, LogType.MeleeHit, 112, "Bob (20/n20) hit Alice (10/n10)",
                $"{{\"actor\":{bobRef},\"subject\":{aliceRef},\"damage\":30,\"wgPos\":{{\"actor\":{here},\"subject\":{here}}}}}", alice, bob),
            Log(7, LogType.Damaged, 120, "Alice (10/n10) state changed from Critical to Dead", $"{{\"user\":{aliceRef}}}", alice),
            Log(8, LogType.Chat, 125, "Alice (10/n10) said: ow", $"{{\"user\":{aliceRef}}}", alice),
            Log(9, LogType.Mind, 130, "Alice (10/n10) ghosted", $"{{\"user\":{aliceRef}}}", alice),
            Log(10, LogType.ShipYardUsage, 10, "Bob (20/n20) made a purchase of Femur (900/n900)",
                $"{{\"actor\":{bobRef},\"entity\":{Ref(Ship, "Femur")}}}", bob),
        });

        WolfgatePlayerPosition At(Guid player, int entity, string name, double at, float x)
        {
            return new WolfgatePlayerPosition
            {
                RoundId = round, SampledAt = start.AddSeconds(at), PlayerUserId = player, EntityId = entity, EntityName = name,
                MapId = 1, GridId = Ship, X = x, Y = 10, Alive = true,
            };
        }

        await db.AddPlayerPositionsAsync(new List<WolfgatePlayerPosition>
        {
            At(alice, 10, "Alice", 95, 10),
            At(alice, 10, "Alice", 105, 10),
            At(bob, 20, "Bob", 95, 13),
            At(bob, 20, "Bob", 105, 13),
        });

        return new Seeded(round, start, alice, bob, aliceName, bobName);
    }
}
