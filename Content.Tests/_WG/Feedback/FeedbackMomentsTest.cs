using System;
using Content.Server._WG.Feedback;
using Content.Server.Database;
using NUnit.Framework;
using Robust.Shared.Network;

namespace Content.Tests._WG.Feedback;

/// <summary>What the server holds of a player who opened the report form, and of the report it last stored for them.</summary>
[TestFixture]
[TestOf(typeof(FeedbackMoments))]
public sealed class FeedbackMomentsTest
{
    private static readonly DateTime Start = new(2026, 12, 30, 18, 0, 0, DateTimeKind.Utc);
    private static readonly NetUserId User = new(Guid.NewGuid());
    private static readonly NetUserId Other = new(Guid.NewGuid());

    private FeedbackMoments _moments = default!;
    private int _taken;

    [SetUp]
    public void SetUp()
    {
        _moments = new FeedbackMoments();
        _taken = 0;
    }

    private void Open(Guid id, double minutes, NetUserId? user = null, int round = 1)
    {
        _moments.Open(user ?? User, id, Start + TimeSpan.FromMinutes(minutes), round, () => $"snapshot {++_taken}");
    }

    private FeedbackMoments.Moment Find(Guid id, double minutes, NetUserId? user = null)
    {
        return _moments.Find(user ?? User, id, Start + TimeSpan.FromMinutes(minutes));
    }

    [Test]
    public void OnlyThePlayerWhoOpenedItGetsIt()
    {
        var id = Guid.NewGuid();
        Open(id, 0);
        Assert.Multiple(() =>
        {
            Assert.That(Find(id, 1)!.Snapshot, Is.EqualTo("snapshot 1"));
            Assert.That(Find(id, 1)!.OpenedUtc, Is.EqualTo(Start));
            Assert.That(Find(id, 1, Other), Is.Null, "Another player's.");
            Assert.That(Find(Guid.NewGuid(), 1), Is.Null, "One that was never opened.");
            Assert.That(Find(Guid.Empty, 1), Is.Null);
        });
    }

    [Test]
    public void ItGoesAfterAQuarterOfAnHourButItsTimeIsKnown()
    {
        var id = Guid.NewGuid();
        Open(id, 0);
        Assert.Multiple(() =>
        {
            Assert.That(Find(id, 14.9)!.Snapshot, Is.Not.Null);
            Assert.That(Find(id, 15)!.Snapshot, Is.Null);
            Assert.That(Find(id, 60)!.OpenedUtc, Is.EqualTo(Start));
            Assert.That(Find(id, 121), Is.Null);
        });
    }

    [Test]
    public void OnlyTheNewestIsHeld()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        Open(first, 0);
        Open(second, 1);
        Assert.That(Find(first, 1), Is.Null);
        Assert.That(Find(second, 1)!.Snapshot, Is.EqualTo("snapshot 2"));
    }

    [Test]
    public void ComingBackToTheSameFormKeepsItsMoment()
    {
        var id = Guid.NewGuid();
        Open(id, 0);
        Open(id, 5, round: 2);
        Assert.That(Find(id, 6), Is.EqualTo(new FeedbackMoments.Moment(id, Start, 1, "snapshot 1")));

        Open(id, 20);
        Assert.That(Find(id, 20)!.Snapshot, Is.EqualTo("snapshot 2"), "Too old to come back to.");
    }

    [Test]
    public void AClientThatKeepsAskingCostsOneSnapshotInFiveSeconds()
    {
        var last = Guid.Empty;
        for (var i = 0; i < 6000; i++)
        {
            last = Guid.NewGuid();
            Open(last, i / 6000.0);
        }

        Assert.That(_taken, Is.EqualTo(12));
        Assert.That(Find(last, 1), Is.Not.Null, "The last form has no moment.");
    }

    [Test]
    public void AReportSentAgainIsKnownByItsKeyAndText()
    {
        var receipts = new FeedbackReceipts();
        var key = Guid.NewGuid();
        receipts.Add(User, key, Report("It broke again."), 7);
        Assert.Multiple(() =>
        {
            Assert.That(receipts.Find(User, key, Report("It broke again.")), Is.EqualTo(7));
            Assert.That(receipts.Find(User, key, Report("It broke again. Here too.")), Is.Null, "What was added is lost.");
            Assert.That(receipts.Find(User, Guid.NewGuid(), Report("It broke again.")), Is.Null);
            Assert.That(receipts.Find(User, Guid.Empty, Report("It broke again.")), Is.Null);
            Assert.That(receipts.Find(Other, key, Report("It broke again.")), Is.Null);
        });
    }

    private static WolfgateFeedbackReport Report(string description)
    {
        return new WolfgateFeedbackReport { Kind = "bug", Title = "A title", Description = description };
    }
}
