using Content.Server.Administration.Systems;
using NUnit.Framework;

namespace Content.Tests._WG.AHelpTickets;

/// <summary>Ahelp lines copied to a Discord thread are cut to fit one message, counting the escapes the link adds.</summary>
[TestFixture]
public sealed class DiscordFitTest
{
    [Test]
    public void ShortLinesAreLeftAlone()
    {
        Assert.That(BwoinkSystem.WGFitDiscord("how do I dock?", 100), Is.EqualTo("how do I dock?"));
    }

    [Test]
    public void LongLinesAreCutWithAnEllipsis()
    {
        var cut = BwoinkSystem.WGFitDiscord(new string('a', 50), 10);
        Assert.That(cut, Is.EqualTo(new string('a', 9) + "…"));
    }

    [Test]
    public void EscapedCharactersCountTwice()
    {
        // Each '/' becomes "\/" on the way to Discord.
        var cut = BwoinkSystem.WGFitDiscord(new string('/', 50), 10);
        Assert.That(cut, Is.EqualTo(new string('/', 4) + "…"));
    }
}
