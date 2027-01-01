using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Content.Server._WG.Feedback;
using Content.Shared._WG.Feedback;
using Content.Shared.Administration.Logs;
using Content.Shared.Database;
using NUnit.Framework;

namespace Content.Tests._WG.Feedback;

/// <summary>The logs as a report's context holds them, whatever the client sent and however much there is.</summary>
[TestFixture]
[TestOf(typeof(FeedbackLogJson))]
public sealed class FeedbackLogJsonTest
{
    private static readonly DateTime Submitted = new(2026, 12, 30, 20, 0, 30, DateTimeKind.Utc);
    private static readonly DateTime Opened = Submitted - TimeSpan.FromMinutes(2);

    [Test]
    public void TheClientsAgesBecomeTimesOfTheServer()
    {
        var log = new FeedbackClientLogData
        {
            FromAge = TimeSpan.FromMinutes(12),
            CoveredAge = TimeSpan.FromMinutes(7),
            Dropped = 3,
            Lines = new List<FeedbackLogLine>
            {
                new()
                {
                    Level = "error", Sawmill = "ui", Message = "broke", Repeats = 4,
                    FirstAge = TimeSpan.FromMinutes(5), LastAge = TimeSpan.FromMinutes(1),
                },
            },
        };

        var part = FeedbackLogJson.Client(log, Opened, Submitted);
        var line = part.Lines.Single()!;
        Assert.Multiple(() =>
        {
            Assert.That(part.Window["from_utc"]!.GetValue<string>(), Is.EqualTo("2026-12-30T19:48:30.0000000Z"));
            Assert.That(part.Window["to_utc"]!.GetValue<string>(), Is.EqualTo("2026-12-30T20:00:30.0000000Z"));
            Assert.That(part.Window["covered_from_utc"]!.GetValue<string>(), Is.EqualTo("2026-12-30T19:53:30.0000000Z"));
            Assert.That(part.Window["dropped"]!.GetValue<int>(), Is.EqualTo(3));
            Assert.That(line["level"]!.GetValue<string>(), Is.EqualTo("error"));
            Assert.That(line["sawmill"]!.GetValue<string>(), Is.EqualTo("ui"));
            Assert.That(line["message"]!.GetValue<string>(), Is.EqualTo("broke"));
            Assert.That(line["repeats"]!.GetValue<int>(), Is.EqualTo(4));
            Assert.That(line["first_utc"]!.GetValue<string>(), Is.EqualTo("2026-12-30T19:55:30.0000000Z"));
            Assert.That(line["time_utc"]!.GetValue<string>(), Is.EqualTo("2026-12-30T19:59:30.0000000Z"));
        });
    }

    [Test]
    public void NothingTheClientClaimsIsTakenAsItIs()
    {
        var log = new FeedbackClientLogData
        {
            FromAge = TimeSpan.MaxValue,
            CoveredAge = TimeSpan.MinValue,
            Dropped = -5,
            Lines = new List<FeedbackLogLine>
            {
                null!,
                new() { Message = null! },
                // A line as clients sent them before: only text, no level, sawmill or times.
                new() { Level = null!, Sawmill = null!, Message = "18:00:01Z [ERRO] test: \0old \ud800line\u0007" },
                new()
                {
                    Level = "\"},{\"admin", Sawmill = new string('s', 5000), Message = new string('m', 50000), Repeats = int.MaxValue,
                    FirstAge = TimeSpan.MinValue, LastAge = TimeSpan.MaxValue,
                },
                new() { Level = "fatal", Message = "backwards", Repeats = -3, FirstAge = TimeSpan.FromMinutes(1), LastAge = TimeSpan.FromMinutes(9) },
            },
        };

        var part = FeedbackLogJson.Client(log, Opened, Submitted);
        var lines = part.Lines.Select(l => l!.AsObject()).ToList();
        var old = lines.Single(l => l["message"]!.GetValue<string>().Contains("old"));
        var huge = lines.Single(l => l["message"]!.GetValue<string>().StartsWith("mmm"));
        var backwards = lines.Single(l => l["message"]!.GetValue<string>() == "backwards");
        Assert.Multiple(() =>
        {
            Assert.That(lines, Has.Count.EqualTo(3));
            Assert.That(old["message"]!.GetValue<string>(), Is.EqualTo("18:00:01Z [ERRO] test: old line"));
            Assert.That(lines.Select(l => l["level"]!.GetValue<string>()), Is.All.AnyOf("warning", "error", "fatal"));
            Assert.That(old["level"]!.GetValue<string>(), Is.EqualTo("warning"));
            Assert.That(huge["message"]!.GetValue<string>(), Has.Length.EqualTo(FeedbackRules.MaxLogLine));
            Assert.That(huge["sawmill"]!.GetValue<string>(), Has.Length.EqualTo(FeedbackRules.MaxLogSawmill));
            Assert.That(huge["repeats"]!.GetValue<int>(), Is.LessThanOrEqualTo(1_000_000));
            Assert.That(backwards["repeats"]!.GetValue<int>(), Is.EqualTo(1));
            Assert.That(part.Window["dropped"]!.GetValue<int>(), Is.Zero);
            foreach (var line in lines)
            {
                var first = Time(line["first_utc"]);
                var last = Time(line["time_utc"]);
                Assert.That(first, Is.GreaterThanOrEqualTo(Submitted - FeedbackLogStore.Keep).And.LessThanOrEqualTo(last));
                Assert.That(last, Is.LessThanOrEqualTo(Submitted));
            }
        });
    }

    [Test]
    public void TheLogsTogetherStayWithinTheirSize()
    {
        // As costly to write as text gets: each character takes six bytes.
        var text = new string('\u00e9', 3000);
        var entries = Enumerable.Range(0, 2000)
            .Select(i => new FeedbackLogEntry(i % 2 == 0 ? "warning" : "error", "flood", text, 1, Opened - TimeSpan.FromSeconds(i), Opened - TimeSpan.FromSeconds(i)))
            .ToList();
        var client = new FeedbackClientLogData
        {
            FromAge = TimeSpan.FromMinutes(60),
            Lines = Enumerable.Range(0, 3000).Select(_ => new FeedbackLogLine { Level = "error", Message = text }).ToList(),
        };
        var admin = Enumerable.Range(0, 2000)
            .Select(i => new SharedAdminLog(i, LogType.Unknown, LogImpact.Low, Opened - TimeSpan.FromSeconds(i), text, Array.Empty<Guid>()))
            .ToList();

        var from = Submitted - TimeSpan.FromHours(1);
        var parts = new[]
        {
            FeedbackLogJson.Server(new FeedbackLogSlice(from, Submitted, from, entries), Opened),
            FeedbackLogJson.Client(client, Opened, Submitted),
            FeedbackLogJson.Admin(admin, from, from, Opened, Submitted),
        };

        var counts = new[] { 2000, 3000, 2000 };
        Assert.Multiple(() =>
        {
            Assert.That(parts.Sum(p => p.Lines.ToJsonString().Length), Is.LessThanOrEqualTo(256 * 1024));
            for (var i = 0; i < parts.Length; i++)
            {
                Assert.That(parts[i].Lines, Is.Not.Empty);
                Assert.That(parts[i].Lines.Count + parts[i].Window["dropped"]!.GetValue<int>(), Is.EqualTo(counts[i]), "Lines went missing without being counted.");
            }
        });
    }

    [Test]
    public void TheAdminLogKeepsTheLinesNearestTheMoment()
    {
        var logs = Enumerable.Range(0, 400)
            .Select(i => new SharedAdminLog(i, LogType.Unknown, LogImpact.Low, Opened + TimeSpan.FromSeconds(i - 350), $"line {i}", Array.Empty<Guid>()))
            .ToList();

        var part = FeedbackLogJson.Admin(logs, Opened - TimeSpan.FromMinutes(10), Opened - TimeSpan.FromMinutes(10), Opened, Submitted);
        Assert.That(part.Lines, Has.Count.EqualTo(FeedbackLogJson.MaxAdminLines));
        Assert.That(part.Lines[0]!["message"]!.GetValue<string>(), Is.EqualTo("line 250"));
        Assert.That(part.Lines[^1]!["message"]!.GetValue<string>(), Is.EqualTo("line 399"));
        Assert.That(part.Window["dropped"]!.GetValue<int>(), Is.EqualTo(250));
    }

    private static DateTime Time(JsonNode node)
    {
        return DateTime.Parse(node.GetValue<string>(), null, System.Globalization.DateTimeStyles.RoundtripKind);
    }
}
