#nullable enable
using System;
using System.Linq;
using System.Threading.Tasks;
using Content.Shared._WG.Feedback;
using NUnit.Framework;

namespace Content.Tests._WG.Feedback;

/// <summary>What a log keeps for a report: which lines count as one, which window they fall in, and how far back it answers.</summary>
[TestFixture]
[TestOf(typeof(FeedbackLogStore))]
public sealed class FeedbackLogStoreTest
{
    private static readonly DateTime Start = new(2026, 12, 30, 18, 0, 0, DateTimeKind.Utc);

    private static DateTime At(double minutes)
    {
        return Start + TimeSpan.FromMinutes(minutes);
    }

    private static FeedbackLogStore Store(int maxLines = 100, int maxBytes = 1024 * 1024)
    {
        return new FeedbackLogStore(maxLines, maxBytes, Start);
    }

    [Test]
    public void AlternatingLinesAreCountedWhereverTheyFall()
    {
        var store = Store();
        for (var i = 0; i < 50; i++)
        {
            store.Add("warning", "net", $"Unknown messageId {i}", At(20 + i * 0.1));
            store.Add("error", "ui", $"Window {i * 7} broke at 1.{i}", At(20 + i * 0.1));
        }

        // The same words from elsewhere, or at another level, are another line.
        store.Add("error", "net", "Unknown messageId 3", At(25));
        store.Add("warning", "loc", "Unknown messageId 3", At(25));

        var slice = store.Read(At(26), FeedbackWhen.Now, 10, () => At(27));
        var net = slice.Entries.Single(e => e is { Level: "warning", Sawmill: "net" });
        Assert.Multiple(() =>
        {
            Assert.That(slice.Entries, Has.Count.EqualTo(4));
            Assert.That(net.Repeats, Is.EqualTo(50));
            Assert.That(net.Message, Is.EqualTo("Unknown messageId 0"), "The first text is the example.");
            Assert.That(net.First, Is.EqualTo(At(20)));
            Assert.That(net.Last, Is.EqualTo(At(24.9)).Within(TimeSpan.FromMilliseconds(1)));
            Assert.That(slice.Entries.Single(e => e.Sawmill == "ui").Repeats, Is.EqualTo(50));
        });
    }

    [Test]
    public void NothingLoggedAfterTheEndCounts()
    {
        var store = Store();
        store.Add("warning", "net", "In time", At(26));
        Task? late = null;
        var slice = store.Read(null, FeedbackWhen.Now, 10, () =>
        {
            // From another thread, just as the report is read.
            late = Task.Run(() => store.Add("warning", "net", "In time", At(27.1)));
            Assert.That(late.Wait(100), Is.False, "It was logged after the end was taken, and would count.");
            return At(27);
        });
        Assert.That(late!.Wait(5000), Is.True, "It was not logged at all.");
        Assert.Multiple(() =>
        {
            Assert.That(slice.To, Is.EqualTo(At(27)));
            Assert.That(slice.Entries.Single().Repeats, Is.EqualTo(1));
            Assert.That(slice.Entries.Single().Last, Is.EqualTo(At(26)));
            Assert.That(store.Read(null, FeedbackWhen.Now, 10, () => At(28)).Entries.Single().Repeats, Is.EqualTo(2));
        });
    }

    [TestCase("no digits", "no digits")]
    [TestCase("12", "#")]
    [TestCase("a1b22c", "a#b#c")]
    [TestCase("9 lives, 100%", "# lives, #%")]
    [TestCase("", "")]
    public void NumbersAreTakenOut(string message, string expected)
    {
        Assert.That(FeedbackLogStore.WithoutNumbers(message), Is.EqualTo(expected));
    }

    [TestCase(FeedbackWhen.Now, 50, 2)]
    [TestCase(FeedbackWhen.Minutes, 40, 3)]
    [TestCase(FeedbackWhen.Earlier, 0, 5)]
    public void TheAnswerSetsTheWindow(FeedbackWhen when, int from, int expected)
    {
        var store = Store();
        foreach (var minute in new[] { 5, 30, 45, 55, 63 })
        {
            store.Add("warning", "test", "tick", At(minute));
            store.Add("error", "test", $"only at {minute} {new string('x', minute)}", At(minute));
        }

        var slice = store.Read(At(60), when, 10, () => At(65));
        Assert.Multiple(() =>
        {
            Assert.That(slice.From, Is.EqualTo(At(from)));
            Assert.That(slice.To, Is.EqualTo(At(65)));
            Assert.That(slice.Entries.Single(e => e.Message == "tick").Repeats, Is.EqualTo(expected), "Occurrences outside the window were counted.");
            Assert.That(slice.Entries.Count(e => e.IsError), Is.EqualTo(expected));
            Assert.That(slice.Entries.Select(e => e.First), Is.All.GreaterThanOrEqualTo(slice.From));
        });
    }

    [Test]
    public void AWindowStartsOnTheMinuteSoItsCountsAreExact()
    {
        var store = Store();
        store.Add("warning", "test", "tick", At(49.99));
        store.Add("warning", "test", "tick", At(50.01));

        var slice = store.Read(At(60.5), FeedbackWhen.Now, 10, () => At(61));
        Assert.That(slice.From, Is.EqualTo(At(50)));
        Assert.That(slice.Entries.Single().Repeats, Is.EqualTo(1));
        Assert.That(slice.Entries.Single().First, Is.EqualTo(At(50.01)));
    }

    [Test]
    public void ALogThatBeganLaterSaysSo()
    {
        var slice = Store().Read(At(3), FeedbackWhen.Now, 10, () => At(4));
        Assert.That(slice.From, Is.EqualTo(At(-7)));
        Assert.That(slice.CoveredFrom, Is.EqualTo(Start));

        slice = Store().Read(At(30), FeedbackWhen.Now, 10, () => At(31));
        Assert.That(slice.CoveredFrom, Is.EqualTo(slice.From), "All of the window is covered.");
    }

    [Test]
    public void LettingALineGoMovesWhatIsCovered()
    {
        var store = Store(3);
        for (var i = 0; i < 5; i++)
        {
            store.Add("warning", "test", new string('x', i + 1), At(51 + i));
        }

        var slice = store.Read(At(60), FeedbackWhen.Now, 10, () => At(61));
        Assert.Multiple(() =>
        {
            Assert.That(slice.Entries.Select(e => e.Message.Length), Is.EqualTo(new[] { 3, 4, 5 }));
            Assert.That(slice.CoveredFrom, Is.GreaterThan(At(52)).And.LessThan(At(53)));
        });

        // One logged again is not the oldest any more.
        store.Add("warning", "test", "xxx", At(60));
        store.Add("warning", "test", "new", At(60));
        slice = store.Read(At(60), FeedbackWhen.Now, 10, () => At(61));
        Assert.That(slice.Entries.Select(e => e.Message), Is.EquivalentTo(new[] { "xxxxx", "xxx", "new" }));
    }

    [Test]
    public void LinesGoAfterTwoHours()
    {
        var store = Store();
        store.Add("error", "test", "old", At(1));
        store.Add("error", "test", "still going", At(1));
        store.Add("error", "test", "still going", At(200));

        var slice = store.Read(At(200), FeedbackWhen.Earlier, 10, () => At(201));
        Assert.Multiple(() =>
        {
            Assert.That(store.Count, Is.EqualTo(1));
            Assert.That(slice.Entries.Single().Repeats, Is.EqualTo(1));
            Assert.That(slice.From, Is.EqualTo(At(81)));
            Assert.That(slice.CoveredFrom, Is.EqualTo(At(81)));
        });
    }

    [Test]
    public void AFloodFromSeveralThreadsStaysWithinTheLimits()
    {
        const int maxLines = 200;
        const int maxBytes = 256 * 1024;
        var store = Store(maxLines, maxBytes);
        store.Add("error", "test", "the error that matters", At(1));

        Parallel.For(0, 8, thread =>
        {
            var random = new Random(thread);
            for (var i = 0; i < 5000; i++)
            {
                // Letters, so that each is a line of its own.
                var word = new string(Enumerable.Range(0, 12).Select(_ => (char) ('a' + random.Next(26))).ToArray());
                store.Add("warning", "flood", word + new string('x', random.Next(6000)), At(2 + i / 5000.0));
            }
        });

        var slice = store.Read(At(5), FeedbackWhen.Now, 10, () => At(6));
        Assert.Multiple(() =>
        {
            Assert.That(store.Count, Is.LessThanOrEqualTo(maxLines + 1));
            Assert.That(store.Bytes, Is.LessThanOrEqualTo(maxBytes + 1000));
            Assert.That(slice.Entries.Select(e => e.Message), Does.Contain("the error that matters"), "The warnings pushed the error out.");
            Assert.That(slice.Entries.Select(e => e.Message.Length), Is.All.LessThanOrEqualTo(FeedbackRules.MaxLogLine));
            Assert.That(slice.CoveredFrom, Is.GreaterThan(At(2)), "Lines were let go, and the log didn't say so.");
        });
    }

    [Test]
    public void OneLineFromSeveralThreadsLosesNoCount()
    {
        var store = Store();
        Parallel.For(0, 8, _ =>
        {
            for (var i = 0; i < 5000; i++)
            {
                store.Add("warning", "flood", $"tick {i}", At(i / 1000.0));
            }
        });

        Assert.That(store.Read(At(5), FeedbackWhen.Now, 10, () => At(6)).Entries.Single().Repeats, Is.EqualTo(40000));
    }

    [Test]
    public void WhatIsFurthestFromTheMomentGoesFirstAndErrorsLast()
    {
        var store = Store();
        store.Add("error", "test", "far error", At(1));
        store.Add("warning", "test", "far", At(2));
        store.Add("warning", "test", "near", At(9));
        store.Add("warning", "test", "after", At(12));
        var entries = store.Read(At(10), FeedbackWhen.Now, 10, () => At(13)).Entries;

        Assert.Multiple(() =>
        {
            Assert.That(Kept(4), Is.EqualTo(new[] { "far error", "far", "near", "after" }));
            Assert.That(Kept(3), Is.EqualTo(new[] { "far error", "near", "after" }));
            Assert.That(Kept(2), Is.EqualTo(new[] { "far error", "near" }));
            Assert.That(Kept(1), Is.EqualTo(new[] { "far error" }));
            Assert.That(FeedbackTrim.Fit(entries, At(10), _ => 10, 100, 25), Has.Count.EqualTo(2), "The size is a limit too.");
        });
        return;

        string[] Kept(int count)
        {
            return FeedbackTrim.Fit(entries, At(10), _ => 1, count, 100).Select(e => e.Message).ToArray();
        }
    }
}
