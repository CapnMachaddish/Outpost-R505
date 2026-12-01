using Content.Server._WG.ShiftEnd;
using NUnit.Framework;

namespace Content.Tests._WG.ShiftEnd;

/// <summary>Only the newest read for a key is kept, whatever order reads finish in, and across a clear.</summary>
[TestFixture]
[TestOf(typeof(WGLatestReads<>))]
public sealed class WGLatestReadsTest
{
    [Test]
    public void OlderReadFinishingLastIsDropped()
    {
        var reads = new WGLatestReads<int>();
        var first = reads.Start(1);
        var second = reads.Start(1);

        Assert.Multiple(() =>
        {
            Assert.That(reads.IsLatest(1, second), Is.True);
            Assert.That(reads.IsLatest(1, first), Is.False, "An older read overwrote a newer one.");
        });
    }

    [Test]
    public void KeysAreIndependent()
    {
        var reads = new WGLatestReads<int>();
        var one = reads.Start(1);
        var two = reads.Start(2);

        Assert.Multiple(() =>
        {
            Assert.That(reads.IsLatest(1, one), Is.True);
            Assert.That(reads.IsLatest(2, two), Is.True);
            Assert.That(reads.IsLatest(2, one), Is.False);
        });
    }

    /// <summary>A read started before a call-off finishes after a new call's read: only the new one counts.</summary>
    [Test]
    public void ReadFromBeforeAClearIsDroppedAfterARestart()
    {
        var reads = new WGLatestReads<int>();
        var beforeCancel = reads.Start(1);

        reads.Clear();
        Assert.That(reads.IsLatest(1, beforeCancel), Is.False, "A read survived the clear.");

        var afterRestart = reads.Start(1);
        Assert.Multiple(() =>
        {
            Assert.That(afterRestart, Is.Not.EqualTo(beforeCancel), "A token was reused after the clear.");
            Assert.That(reads.IsLatest(1, beforeCancel), Is.False, "The old read passed for the new one.");
            Assert.That(reads.IsLatest(1, afterRestart), Is.True);
        });
    }
}
