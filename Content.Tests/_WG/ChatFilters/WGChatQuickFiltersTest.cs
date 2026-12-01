using Content.Shared._WG.ChatFilters;
using NUnit.Framework;

namespace Content.Tests._WG.ChatFilters;

/// <summary>Quick filters turn the character being played into words to look for, and old keywords carry over.</summary>
[TestFixture]
[TestOf(typeof(WGChatQuickFilters))]
public sealed class WGChatQuickFiltersTest
{
    private static readonly WGChatIdentity Ada = new(
        "Ada \"Ace\" Lovelace", "Chief Engineer", "Astraeus Solar Federation", "Blue Sun", "BSN", "Ambition");

    [Test]
    public void EachFilterGivesItsWords()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGChatQuickFilters.Terms(WGChatQuickFilter.Name, Ada), Is.EqualTo(new[] { "Ada \"Ace\" Lovelace" }));
            Assert.That(WGChatQuickFilters.Terms(WGChatQuickFilter.FirstName, Ada), Is.EqualTo(new[] { "Ada" }));
            Assert.That(WGChatQuickFilters.Terms(WGChatQuickFilter.LastName, Ada), Is.EqualTo(new[] { "Lovelace" }));
            Assert.That(WGChatQuickFilters.Terms(WGChatQuickFilter.Job, Ada), Is.EqualTo(new[] { "Chief Engineer" }));
            Assert.That(WGChatQuickFilters.Terms(WGChatQuickFilter.Faction, Ada), Is.EqualTo(new[] { "Astraeus Solar Federation", "ASF" }));
            Assert.That(WGChatQuickFilters.Terms(WGChatQuickFilter.Company, Ada), Is.EqualTo(new[] { "Blue Sun", "BSN" }));
            Assert.That(WGChatQuickFilters.Terms(WGChatQuickFilter.Ship, Ada), Is.EqualTo(new[] { "Ambition" }));
        });
    }

    [Test]
    public void AFilterWithNothingToLookForGivesNoWords()
    {
        var urist = new WGChatIdentity("Urist");

        Assert.Multiple(() =>
        {
            Assert.That(WGChatQuickFilters.Terms(WGChatQuickFilter.Name, urist), Is.EqualTo(new[] { "Urist" }));
            Assert.That(WGChatQuickFilters.Terms(WGChatQuickFilter.FirstName, urist), Is.Empty, "One word is the whole name.");
            Assert.That(WGChatQuickFilters.Terms(WGChatQuickFilter.LastName, urist), Is.Empty);
            Assert.That(WGChatQuickFilters.Terms(WGChatQuickFilter.Faction, urist), Is.Empty);
            Assert.That(WGChatQuickFilters.Terms(WGChatQuickFilter.Ship, urist), Is.Empty);
            Assert.That(WGChatQuickFilters.Terms(WGChatQuickFilters.All, default), Is.Empty);
        });
    }

    [Test]
    public void AHyphenatedNameIsCalledByItsEnds()
    {
        var lizard = new WGChatIdentity("Eats-The-Food");

        Assert.Multiple(() =>
        {
            Assert.That(WGChatQuickFilters.NameParts("Eats-The-Food"), Is.EqualTo(new[] { "Eats", "The", "Food" }));
            Assert.That(WGChatQuickFilters.Terms(WGChatQuickFilter.FirstName, lizard), Is.EqualTo(new[] { "Eats" }));
            Assert.That(WGChatQuickFilters.Terms(WGChatQuickFilter.LastName, lizard), Is.EqualTo(new[] { "Food" }));
        });
    }

    [Test]
    [TestCase("Astraeus Solar Federation", "ASF")]
    [TestCase("Trans-Solarian Federation", "TSF")]
    [TestCase("Caelestinus Judges", "CJ")]
    [TestCase("TSFMC", "")]
    [TestCase("Order of the lost", "")]
    public void InitialsComeFromTheCapitalisedWords(string name, string expected)
    {
        Assert.That(WGChatQuickFilters.Initials(name), Is.EqualTo(expected));
    }

    [Test]
    [TestCase("Ambition NX-432", "Ambition")]
    [TestCase("Hauler TSF-12A", "Hauler")]
    [TestCase("Lucky Star", "Lucky Star")]
    [TestCase("The Red-Eye", "The Red-Eye")]
    [TestCase("X-1", "X-1")]
    public void AShipIsNamedWithoutItsRegistry(string grid, string expected)
    {
        Assert.That(WGChatQuickFilters.ShipName(grid), Is.EqualTo(expected));
    }

    [Test]
    public void TheSwitchedOnFiltersRoundTrip()
    {
        var enabled = WGChatQuickFilters.Parse("ship, name,bogus,LastName");

        Assert.Multiple(() =>
        {
            Assert.That(enabled, Is.EquivalentTo(new[] { WGChatQuickFilter.Name, WGChatQuickFilter.LastName, WGChatQuickFilter.Ship }));
            Assert.That(WGChatQuickFilters.Format(enabled), Is.EqualTo("Name,LastName,Ship"));
            Assert.That(WGChatQuickFilters.Parse(string.Empty), Is.Empty);
        });
    }

    [Test]
    public void OldKeywordsOfEveryCharacterCarryOver()
    {
        // What chat.words_highlights held: a line for each character, the keywords joined by an escaped new line.
        const string saved = "Ada Lovelace||@Ada\\n\"CE\"\\nreactor core\nBob Hale||ada\\nBobby\\n@\"Hale\"";

        Assert.That(WGChatFilterMigration.Terms(saved), Is.EqualTo(new[] { "Ada", "CE", "reactor core", "Bobby", "Hale" }));
    }

    [Test]
    public void TheOldestFormatWasOneBareList()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGChatFilterMigration.Terms("@Ada\n\"chief\"\n\n  captain "), Is.EqualTo(new[] { "Ada", "chief", "captain" }));
            Assert.That(WGChatFilterMigration.Terms(string.Empty), Is.Empty);
        });
    }

    [Test]
    public void CustomTermsRoundTripAndMerge()
    {
        var terms = WGChatFilterTerms.Parse("Ada\r\nreactor core\n\nada\n");
        var merged = WGChatFilterTerms.Merge(terms, new[] { "REACTOR CORE", " Bobby ", "" });

        Assert.Multiple(() =>
        {
            Assert.That(terms, Is.EqualTo(new[] { "Ada", "reactor core" }));
            Assert.That(merged, Is.EqualTo(new[] { "Ada", "reactor core", "Bobby" }));
            Assert.That(WGChatFilterTerms.Parse(WGChatFilterTerms.Format(merged)), Is.EqualTo(merged));
        });
    }
}
