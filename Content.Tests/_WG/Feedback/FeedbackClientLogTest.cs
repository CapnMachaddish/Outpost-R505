using System;
using System.Linq;
using Content.Client._WG.Feedback;
using Content.Shared._WG.Feedback;
using NUnit.Framework;

namespace Content.Tests._WG.Feedback;

/// <summary>What the client reads from the debug console, and how much of it a report carries.</summary>
[TestFixture]
[TestOf(typeof(FeedbackClientLog))]
public sealed class FeedbackClientLogTest
{
    [Test]
    public void WarningsAndWorseAreRead()
    {
        var log = new FeedbackClientLog();
        var time = log.Now;
        log.Add("[INFO] net: connected", time);
        log.Add("> a command", time);
        log.Add("[WARN] loc.en: Unknown messageId (en-US): thing-12", time);
        log.Add("[ERRO] ui: broke\nat Window.Draw()", time);
        log.Add("[FATL] no sawmill here", time);

        var lines = log.Read(time, FeedbackWhen.Now, 10, () => time).Lines;
        Assert.That(lines.Select(l => (l.Level, l.Sawmill, l.Message)), Is.EquivalentTo(new[]
        {
            ("warning", "loc.en", "Unknown messageId (en-US): thing-12"),
            ("error", "ui", "broke\nat Window.Draw()"),
            ("fatal", "", "no sawmill here"),
        }));
    }

    [Test]
    public void TimesAreAgesAndTheLogSaysWhereItBegan()
    {
        var log = new FeedbackClientLog();
        var start = log.Now;
        log.Add("[WARN] test: tick 1", start + TimeSpan.FromMinutes(1));
        log.Add("[WARN] test: tick 2", start + TimeSpan.FromMinutes(3));

        var opened = start + TimeSpan.FromMinutes(4);
        var data = log.Read(opened, FeedbackWhen.Minutes, 10, () => start + TimeSpan.FromMinutes(5));
        var line = data.Lines.Single();
        Assert.Multiple(() =>
        {
            Assert.That(line.Repeats, Is.EqualTo(2));
            Assert.That(line.FirstAge, Is.EqualTo(TimeSpan.FromMinutes(4)));
            Assert.That(line.LastAge, Is.EqualTo(TimeSpan.FromMinutes(2)));
            Assert.That(data.FromAge, Is.GreaterThanOrEqualTo(TimeSpan.FromMinutes(21)).And.LessThan(TimeSpan.FromMinutes(22)));
            Assert.That(data.CoveredAge, Is.EqualTo(TimeSpan.FromMinutes(5)).Within(TimeSpan.FromSeconds(10)));
            Assert.That(data.Dropped, Is.Zero);
        });
    }

    [Test]
    public void AFloodIsCutToWhatAMessageMayHold()
    {
        var log = new FeedbackClientLog();
        var time = log.Now;
        for (var i = 0; i < 450; i++)
        {
            log.Add($"[ERRO] flood: {Letters(i)} {new string('x', 900)}", time + TimeSpan.FromSeconds(i));
        }

        var data = log.Read(time, FeedbackWhen.Now, 10, () => time + TimeSpan.FromSeconds(450));
        Assert.Multiple(() =>
        {
            Assert.That(data.Lines.Sum(l => l.Message.Length), Is.LessThanOrEqualTo(FeedbackRules.MaxClientLogSize));
            Assert.That(data.Lines, Is.Not.Empty);
            Assert.That(data.Lines.Count + data.Dropped, Is.EqualTo(450), "The lines left out are not all counted.");
            Assert.That(data.Lines[0].Message, Does.StartWith(Letters(0)), "The lines nearest the moment went first.");
        });
    }

    private static string Letters(int number)
    {
        return new string(new[] { (char) ('a' + number / 26), (char) ('a' + number % 26) });
    }
}
