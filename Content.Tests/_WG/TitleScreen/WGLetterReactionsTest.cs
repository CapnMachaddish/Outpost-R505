using System.Collections.Generic;
using Content.Shared._WG.TitleScreen;
using NUnit.Framework;

namespace Content.Tests._WG.TitleScreen;

/// <summary>Which reaction a visit to the lobby gets.</summary>
[TestFixture]
[TestOf(typeof(WGLetterReactions))]
public sealed class WGLetterReactionsTest
{
    /// <summary>Each reaction's panel name reads back as that reaction, and an unknown name is refused.</summary>
    [Test]
    public void IdsRoundTrip()
    {
        foreach (var reaction in WGLetterReactions.All)
        {
            Assert.That(WGLetterReactions.TryParse(WGLetterReactions.Id(reaction), out var parsed), Is.True);
            Assert.That(parsed, Is.EqualTo(reaction));
        }

        Assert.That(WGLetterReactions.TryParse("random", out _), Is.False);
    }

    /// <summary>With nothing set, any of the ten can come up, and every one of them does over the range of rolls.</summary>
    [Test]
    public void DefaultsCoverAll()
    {
        var settings = new WGLetterSettings();
        var seen = new HashSet<WGLetterReaction>();
        for (var i = 0; i < 100; i++)
            seen.Add(WGLetterReactions.ForVisit(settings, null, i / 100f)!.Value);
        Assert.That(seen, Is.EquivalentTo(WGLetterReactions.All));
        Assert.That(settings.IdleRate, Is.Zero, "letters wait to be clicked unless the panel says otherwise");
    }

    /// <summary>A pick comes from the pool and stays for the visit while the pool still has it.</summary>
    [Test]
    public void PickFollowsThePool()
    {
        var settings = new WGLetterSettings { Pool = new HashSet<WGLetterReaction> { WGLetterReaction.Relay, WGLetterReaction.Hop } };
        Assert.That(WGLetterReactions.ForVisit(settings, null, 0f), Is.EqualTo(WGLetterReaction.Hop));
        Assert.That(WGLetterReactions.ForVisit(settings, null, 1f), Is.EqualTo(WGLetterReaction.Relay));
        Assert.That(WGLetterReactions.ForVisit(settings, WGLetterReaction.Relay, 0f), Is.EqualTo(WGLetterReaction.Relay), "kept");
        Assert.That(WGLetterReactions.ForVisit(settings, WGLetterReaction.Sparks, 0f), Is.EqualTo(WGLetterReaction.Hop), "no longer allowed");

        settings.Pool.Clear();
        Assert.That(WGLetterReactions.ForVisit(settings, WGLetterReaction.Hop, 0f), Is.Null);
    }

    /// <summary>The panel's choice wins over the pick, in the pool or not.</summary>
    [Test]
    public void PanelChoiceWins()
    {
        var settings = new WGLetterSettings
        {
            Pool = new HashSet<WGLetterReaction> { WGLetterReaction.Hop },
            Click = WGLetterReaction.Sparks,
        };
        Assert.That(WGLetterReactions.ForVisit(settings, WGLetterReaction.Hop, 0f), Is.EqualTo(WGLetterReaction.Sparks));
        var copy = settings.Clone();
        copy.Pool.Clear();
        copy.Click = null;
        Assert.That(settings.Pool, Is.Not.Empty);
        Assert.That(settings.Click, Is.EqualTo(WGLetterReaction.Sparks));
    }
}
