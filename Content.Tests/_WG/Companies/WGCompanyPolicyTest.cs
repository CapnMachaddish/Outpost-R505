using System.Collections.Generic;
using Content.Shared._WG.Companies;
using NUnit.Framework;
using Robust.Shared.Maths;

namespace Content.Tests._WG.Companies;

/// <summary>Covers payroll shares, cuts, the rank tree, name rules and radar colours.</summary>
[TestFixture]
public sealed class WGCompanyPolicyTest
{
    [TestCase(1000, 600, 100)]
    [TestCase(600, 600, 100)]
    [TestCase(300, 600, 50)]
    [TestCase(0, 600, 0)]
    [TestCase(100, 0, 100)]
    public void PayrollSharesShortfallsEvenly(long balance, long due, int expected)
    {
        Assert.That(WGCompanyPolicy.PayrollShare(balance, due), Is.EqualTo(expected));
    }

    [TestCase(1000, 10, 100)]
    [TestCase(999, 10, 99)]
    [TestCase(1000, 0, 0)]
    [TestCase(1000, 90, 500)]
    [TestCase(-5, 10, 0)]
    public void CutsRoundDownAndCap(int amount, int cut, int expected)
    {
        Assert.That(WGCompanyPolicy.CutOf(amount, cut), Is.EqualTo(expected));
    }

    [TestCase("  Pay your members.  ", true, "Pay your members.")]
    [TestCase("   ", false, "")]
    [TestCase(null, false, "")]
    [TestCase("Two\nlines", false, "Two\nlines")]
    public void NoticesAreOneTrimmedLine(string text, bool valid, string expected)
    {
        Assert.That(WGCompanyPolicy.TryNormalizeNotice(text, out var notice), Is.EqualTo(valid));
        Assert.That(notice, Is.EqualTo(expected));
        Assert.That(WGCompanyPolicy.TryNormalizeNotice(new string('a', WGCompanyPolicy.MaximumNoticeLength + 1), out _), Is.False);
    }

    /// <summary>
    /// Two branches under the owner: officer 1 over member 2 over recruit 3, and engineer 4 over mechanics 5 and 6.
    /// </summary>
    private static readonly (int Id, int? Parent)[] Branches = { (1, null), (4, null), (2, 1), (5, 4), (6, 4), (3, 2) };

    [Test]
    public void RanksManageOnlyTheirOwnBranch()
    {
        var parents = WGCompanyPolicy.MendParents(Branches);
        Assert.Multiple(() =>
        {
            foreach (var (id, _) in Branches)
            {
                Assert.That(WGCompanyPolicy.Outranks(parents, null, id), Is.True, "The owner outranks every rank.");
                Assert.That(WGCompanyPolicy.Outranks(parents, id, null), Is.False, "Nobody outranks the owner.");
                Assert.That(WGCompanyPolicy.Outranks(parents, id, id), Is.False, "No rank outranks itself.");
                Assert.That(WGCompanyPolicy.Outranks(parents, id, WGCompanyPolicy.NoRank), Is.True, "A member with no rank is below them all.");
                Assert.That(WGCompanyPolicy.Outranks(parents, WGCompanyPolicy.NoRank, id), Is.False);
            }
            Assert.That(WGCompanyPolicy.Outranks(parents, 1, 2), Is.True);
            Assert.That(WGCompanyPolicy.Outranks(parents, 1, 3), Is.True, "A rank manages its whole branch, not just the next rank.");
            Assert.That(WGCompanyPolicy.Outranks(parents, 3, 1), Is.False);
            Assert.That(WGCompanyPolicy.Outranks(parents, 1, 4), Is.False, "Branches can't touch each other.");
            Assert.That(WGCompanyPolicy.Outranks(parents, 1, 5), Is.False);
            Assert.That(WGCompanyPolicy.Outranks(parents, 4, 3), Is.False);
            Assert.That(WGCompanyPolicy.Outranks(parents, 5, 6), Is.False, "Ranks under the same parent don't manage each other.");
            Assert.That(WGCompanyPolicy.Outranks(parents, null, 99), Is.False, "A rank of another company is nobody's here.");
        });
    }

    [Test]
    public void ParentsStayInTheEditorsBranchAndNeverLoop()
    {
        var parents = WGCompanyPolicy.MendParents(Branches);
        Assert.Multiple(() =>
        {
            Assert.That(WGCompanyPolicy.CanPlaceUnder(parents, null, 5, 1), Is.True, "The owner moves ranks between branches.");
            Assert.That(WGCompanyPolicy.CanPlaceUnder(parents, null, 5, null), Is.True);
            Assert.That(WGCompanyPolicy.CanPlaceUnder(parents, null, 1, 1), Is.False, "A rank can't answer to itself.");
            Assert.That(WGCompanyPolicy.CanPlaceUnder(parents, null, 1, 3), Is.False, "Or to a rank below it.");
            Assert.That(WGCompanyPolicy.CanPlaceUnder(parents, null, 5, 99), Is.False, "Or to a rank of another company.");
            Assert.That(WGCompanyPolicy.CanPlaceUnder(parents, null, null, 99), Is.False);
            Assert.That(WGCompanyPolicy.CanPlaceUnder(parents, null, 5, WGCompanyPolicy.NoRank), Is.False);
            Assert.That(WGCompanyPolicy.CanPlaceUnder(parents, 1, 3, 1), Is.True, "An editor may use their own rank as the parent.");
            Assert.That(WGCompanyPolicy.CanPlaceUnder(parents, 1, null, 2), Is.True);
            Assert.That(WGCompanyPolicy.CanPlaceUnder(parents, 1, 3, null), Is.False, "Only the owner puts ranks directly under the owner.");
            Assert.That(WGCompanyPolicy.CanPlaceUnder(parents, 1, 3, 4), Is.False, "An editor can't give a rank to another branch.");
            Assert.That(WGCompanyPolicy.CanPlaceUnder(parents, 2, null, 1), Is.False, "Or put one above their own rank.");
        });
    }

    [Test]
    public void LoopsEndAndAreCut()
    {
        var looped = new Dictionary<int, int?> { [1] = 3, [2] = 1, [3] = 2, [4] = 1, [5] = 99 };
        var mended = WGCompanyPolicy.MendParents(new (int, int?)[] { (4, 1), (1, 3), (2, 1), (3, 2), (5, 99) });
        Assert.Multiple(() =>
        {
            Assert.That(WGCompanyPolicy.Outranks(looped, 1, 2), Is.False, "Nobody but the owner manages a rank in a loop.");
            Assert.That(WGCompanyPolicy.Outranks(looped, 2, 1), Is.False);
            Assert.That(WGCompanyPolicy.Outranks(looped, null, 1), Is.True);
            Assert.That(WGCompanyPolicy.CanPlaceUnder(looped, null, 4, 2), Is.False);
            Assert.That(mended, Is.EqualTo(new Dictionary<int, int?> { [4] = 1, [1] = null, [2] = 1, [3] = 2, [5] = null }),
                "The loop is cut once, a rank hanging off it stays, and a missing parent becomes the owner.");
        });
    }

    [Test]
    public void LevelOrderKeepsLinesAndEndsAtTheLowestRank()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGCompanyPolicy.LevelOrder(new (int, int?)[] { (7, null), (3, 7), (9, 3) }), Is.EqualTo(new[] { 0, 1, 2 }),
                "A single line keeps its order.");
            // The new top rank 4 came last in the list, but new members still start at rank 3.
            Assert.That(WGCompanyPolicy.LevelOrder(new (int, int?)[] { (1, null), (2, 1), (3, 2), (4, null) }), Is.EqualTo(new[] { 0, 3, 1, 2 }));
            Assert.That(WGCompanyPolicy.LevelOrder(new (int, int?)[] { (2, 1), (3, 2), (6, null), (1, null) }), Is.EqualTo(new[] { 2, 3, 0, 1 }),
                "Ranks under the same parent keep the order they came in.");
            Assert.That(WGCompanyPolicy.LevelOrder(new (int, int?)[] { (1, 2), (2, 1), (3, null) }), Is.EqualTo(new[] { 2, 0, 1 }), "Nothing is dropped.");
        });
    }

    [Test]
    public void NamesAndTagsAreNormalized()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGCompanyPolicy.TryNormalizeName("  Hawkline   Salvage ", out var name), Is.True);
            Assert.That(name, Is.EqualTo("Hawkline Salvage"));
            Assert.That(WGCompanyPolicy.TryNormalizeName("<b>bad</b>", out _), Is.False);
            Assert.That(WGCompanyPolicy.TryNormalizeTag(" hawk ", out var tag), Is.True);
            Assert.That(tag, Is.EqualTo("HAWK"));
            Assert.That(WGCompanyPolicy.TryNormalizeTag("H", out _), Is.False);
            Assert.That(WGCompanyPolicy.TryNormalizeTag("HAWKEYE", out _), Is.False);
            Assert.That(WGCompanyPolicy.WithinWithdrawCap(false, 300, 200, 100), Is.True);
            Assert.That(WGCompanyPolicy.WithinWithdrawCap(false, 300, 200, 101), Is.False);
            Assert.That(WGCompanyPolicy.WithinWithdrawCap(true, 0, 0, 1000000), Is.True);
        });
    }

    [Test]
    public void ApplicationsArePlainLines()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGCompanyPolicy.TryNormalizeApplication(" I fly.\r\nI fix. ", out var message), Is.True);
            Assert.That(message, Is.EqualTo("I fly.\nI fix."));
            Assert.That(WGCompanyPolicy.TryNormalizeApplication(null, out message), Is.True);
            Assert.That(message, Is.Empty);
            Assert.That(WGCompanyPolicy.TryNormalizeApplication(new string('a', WGCompanyPolicy.MaximumApplicationLength + 1), out _), Is.False);
            Assert.That(WGCompanyPolicy.TryNormalizeApplication("bell\u0007", out _), Is.False);
        });
    }

    [TestCase("#FFD700")]
    [TestCase("#3399FF")]
    [TestCase("#FFFFFF")]
    public void BrightColoursKeepTheirRadarColour(string hex)
    {
        var colour = Color.FromHex(hex);
        Assert.That(WGCompanyPolicy.RadarColour(colour), Is.EqualTo(colour));
    }

    [TestCase("#000000")]
    [TestCase("#0000FF")]
    [TestCase("#301040")]
    [TestCase("#800000")]
    public void DarkColoursLiftToTheRadarMinimum(string hex)
    {
        var colour = Color.FromHex(hex);
        var radar = WGCompanyPolicy.RadarColour(colour);
        Assert.Multiple(() =>
        {
            Assert.That(WGCompanyPolicy.Luminance(radar), Is.EqualTo(WGCompanyPolicy.MinimumRadarLuminance).Within(0.001f));
            Assert.That(radar.A, Is.EqualTo(colour.A));
            // Lifting toward white keeps the strongest channel the strongest, so the hue survives.
            if (colour.B > colour.R && colour.B > colour.G)
                Assert.That(radar.B, Is.GreaterThan(radar.R).And.GreaterThan(radar.G));
        });
    }
}
