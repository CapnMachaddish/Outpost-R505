using System;
using System.Linq;
using System.Text.Json.Nodes;
using Content.Server.Symphony;
using NUnit.Framework;

namespace Content.Tests.Symphony;

/// <summary>The hub drops a server whose /status is over 2 KiB, however many pull requests are test merged.</summary>
[TestFixture]
[TestOf(typeof(SymphonyTestMerges))]
public sealed class SymphonyTestMergesTest
{
    private const string Sha = "551f7db196f32ae9810d8fd4f21d712e26f3e1a3";

    private static SymphonyTestMerges.Merged[] Merged(int count)
    {
        return Enumerable.Range(1000, count)
            .Select(n => new SymphonyTestMerges.Merged(n, "Grid Stasis, Off by Default: Pause Idle Grids in Space", "ImogenOC", Sha,
                $"https://github.com/VanguardControl/Wolfgate/pull/{n}"))
            .ToArray();
    }

    /// <summary>The fields the engine and the game ticker send, with a long name and tags.</summary>
    private static JsonObject Status(bool ticker)
    {
        var json = new JsonObject
        {
            ["name"] = "[EN][MRP][18+][PvPvE] Wolfgate", ["players"] = 150,
            ["tags"] = new JsonArray("lang:en", "rp:med", "region:eu_w", "18+", "whitelist"),
            ["symphony_module"] = 22,
        };
        if (ticker)
            AddTicker(json);
        return json;
    }

    private static void AddTicker(JsonObject json, string map = "Caelestinus Central")
    {
        json["map"] = map;
        json["round_id"] = 50700;
        json["soft_max_players"] = 150;
        json["panic_bunker"] = false;
        json["run_level"] = 1;
        json["preset"] = "Contested Sector";
        json["round_start_time"] = "2026-12-15T12:38:54.3865218Z";
    }

    /// <summary>What Lupine adds after every handler, with longer numbers than it has today.</summary>
    private static void AddEngine(JsonObject json)
    {
        json["lupine"] = new JsonObject { ["build"] = "lupine-1299.12.14-1000", ["protocol"] = 65535, ["min_protocol"] = 65535 };
    }

    [Test]
    public void ReplyStaysUnderTheHubLimit([Values(0, 1, 5, 8, 12, 20, 40)] int count, [Values] bool tickerFirst)
    {
        var json = Status(tickerFirst);
        var list = SymphonyTestMerges.Fit(Sha, Merged(count), Array.Empty<SymphonyTestMerges.Failed>(), SymphonyStatusSystem.TestMergeBudget(json, "Caelestinus Central", "Contested Sector"));
        json["symphony_test_merges"] = list;
        json["symphony_round_duration"] = 1652.4316809;
        json["symphony_paused"] = false;
        if (!tickerFirst)
            AddTicker(json);
        AddEngine(json);

        Assert.That(SymphonyTestMerges.Size(json), Is.LessThanOrEqualTo(2048));
        var numbers = list["merged"].AsArray().Select(pr => (int) pr["number"]);
        Assert.That(numbers, Is.EqualTo(Enumerable.Range(1000, count)));
    }

    [Test]
    public void LongMapNameStillFitsWhenTheTickerRunsLast()
    {
        var map = new string('x', 500) + "\u00e9\u00e9";
        var json = Status(false);
        json["symphony_test_merges"] = SymphonyTestMerges.Fit(Sha, Merged(12), Array.Empty<SymphonyTestMerges.Failed>(),
            SymphonyStatusSystem.TestMergeBudget(json, map, "Contested Sector"));
        json["symphony_round_duration"] = 1652.4316809;
        json["symphony_paused"] = false;
        AddTicker(json, map);
        AddEngine(json);
        Assert.That(SymphonyTestMerges.Size(json), Is.LessThanOrEqualTo(2048));
    }

    [Test]
    public void ListTooLongForItsNumbersIsCutAndSaysSo()
    {
        var failed = new[] { new SymphonyTestMerges.Failed(7, "Broken", "merge conflict") };
        var list = SymphonyTestMerges.Fit(Sha, Merged(300), failed, 1000);
        var kept = list["merged"].AsArray().Count;
        Assert.That(SymphonyTestMerges.Size(list), Is.LessThanOrEqualTo(1000));
        Assert.That(kept, Is.GreaterThan(0));
        Assert.That(list["failed"].AsArray(), Is.Empty);
        Assert.That((int) list["omitted"], Is.EqualTo(301 - kept));
    }

    [Test]
    public void ShorteningATitleKeepsEmojiWhole()
    {
        var title = new string('a', 36) + "\U0001F600BBB";
        var merged = new[] { new SymphonyTestMerges.Merged(1, title, "", "", new string('u', 200)) };
        var failed = new[] { new SymphonyTestMerges.Failed(2, title, "") };
        var list = SymphonyTestMerges.Fit("", merged, failed, 250);
        var expected = new string('a', 36) + "...";
        Assert.That((string) list["merged"][0]["title"], Is.EqualTo(expected));
        Assert.That((string) list["failed"][0]["title"], Is.EqualTo(expected));
    }

    [Test]
    public void DetailIsDroppedOnlyWhenNeeded()
    {
        var failed = new[] { new SymphonyTestMerges.Failed(7, "Broken", "merge conflict") };
        var full = SymphonyTestMerges.Fit(Sha, Merged(2), failed, 5000);
        Assert.That((string) full["merged"][0]["sha"], Is.EqualTo(Sha));
        Assert.That((string) full["failed"][0]["reason"], Is.EqualTo("merge conflict"));

        var less = SymphonyTestMerges.Fit(Sha, Merged(2), failed, SymphonyTestMerges.Size(full) - 1);
        Assert.That(less["merged"][0]["sha"], Is.Null);
        Assert.That((string) less["merged"][0]["url"], Does.EndWith("/pull/1000"));
    }
}
