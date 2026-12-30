using System.Linq;
using Content.Shared._WG.VgContracts;
using NUnit.Framework;

namespace Content.Tests._WG.VgContracts;

[TestFixture]
[TestOf(typeof(WGVgContractRules))]
public sealed class WGVgContractRulesTest
{
    private static readonly int[] Sums = { 0, 1, 2, 5, 999, 1_000, 1_001, 3_001, 4_999_999, WGVgContractRules.MaxPrice };

    [TestCase("3000", 3000)]
    [TestCase("3,000", 3000)]
    [TestCase("3.000", 3000)]
    [TestCase("5 000 000", 5000000)]
    [TestCase("20,000,000", 20000000)]
    [TestCase("3000.1", 0)]
    [TestCase("3,00,000", 0)]
    [TestCase("3,000.000", 0)]
    [TestCase("1,,000", 0)]
    [TestCase("999", 0)]
    [TestCase("20,000,001", 0)]
    [TestCase("999999999999", 0)]
    public void WholePricesOnly(string text, int expected)
    {
        Assert.That(WGVgContractRules.TryPrice(text, out var amount), Is.EqualTo(expected != 0));
        if (expected != 0)
            Assert.That(amount, Is.EqualTo(expected));
    }

    /// <summary>However a sum divides, the shares are whole, within one of each other, and add to it exactly.</summary>
    [Test]
    public void SharesAddToTheSumExactly()
    {
        foreach (var total in Sums)
        {
            for (var count = 1; count <= WGVgContractRules.MaxTargets; count++)
            {
                var shares = Enumerable.Range(0, count).Select(i => WGVgContractRules.Share(total, i, count)).ToList();
                Assert.Multiple(() =>
                {
                    Assert.That(shares.Sum(), Is.EqualTo(total), $"{total} over {count}");
                    Assert.That(shares.Max() - shares.Min(), Is.LessThanOrEqualTo(1), $"{total} over {count}");
                    Assert.That(shares.Min(), Is.GreaterThanOrEqualTo(0), $"{total} over {count}");
                });
            }
        }
    }

    [Test]
    public void AShareOutsideTheListIsNothing()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGVgContractRules.Share(1_000, -1, 3), Is.Zero);
            Assert.That(WGVgContractRules.Share(1_000, 3, 3), Is.Zero);
            Assert.That(WGVgContractRules.Share(1_000, 0, 0), Is.Zero);
        });
    }

    /// <summary>Half of an odd price is the larger half first, and the two parts always make the price.</summary>
    [Test]
    public void ThePartPaidBeforeFollowsThePayMode()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGVgContractRules.Before(1_001, WGVgPayMode.Before), Is.EqualTo(1_001));
            Assert.That(WGVgContractRules.Before(1_001, WGVgPayMode.Half), Is.EqualTo(501));
            Assert.That(WGVgContractRules.Before(1_000, WGVgPayMode.Half), Is.EqualTo(500));
            Assert.That(WGVgContractRules.Before(1_001, WGVgPayMode.After), Is.Zero);
            Assert.That(WGVgContractRules.Before(WGVgContractRules.MaxPrice, WGVgPayMode.Half), Is.EqualTo(WGVgContractRules.MaxPrice / 2));
        });
    }
}
