using System.Collections.Generic;
using System.Linq;
using Content.Shared._WG.Performance;
using NUnit.Framework;

namespace Content.Tests._WG.Performance;

/// <summary>Checks a pass hands out every item once, in even shares, inside the ticks it was given.</summary>
[TestFixture]
[TestOf(typeof(WGPassShare<int>))]
public sealed class WGPassShareTest
{
    [TestCase(0, 15)]
    [TestCase(1, 15)]
    [TestCase(15, 15)]
    [TestCase(100, 15)]
    [TestCase(7, 1)]
    public void EveryItemOncePerPass(int count, int ticks)
    {
        var share = new WGPassShare<int>();
        var items = Enumerable.Range(0, count).ToList();
        var most = (count + ticks - 1) / ticks;
        for (var pass = 0; pass < 3; pass++)
        {
            var handed = new List<int>();
            share.Start(items, ticks);
            for (var tick = 0; tick < ticks; tick++)
            {
                var taken = share.Take();
                Assert.That(taken, Has.Count.LessThanOrEqualTo(most));
                handed.AddRange(taken);
            }

            Assert.That(handed, Is.EqualTo(items));
            Assert.That(share.Take(), Is.Empty);
        }
    }

    /// <summary>A pass started before the last one ended still owes the items the last one never reached.</summary>
    [Test]
    public void AnEarlyPassKeepsWhatWasLeft()
    {
        var share = new WGPassShare<int>();
        share.Start(Enumerable.Range(0, 10), 10);
        var handed = new List<int>(share.Take());
        share.Start(Enumerable.Range(0, 10), 1);
        handed.AddRange(share.Take());

        Assert.That(handed, Has.Count.EqualTo(20));
        Assert.That(handed.GroupBy(i => i).All(g => g.Count() == 2));
    }
}
