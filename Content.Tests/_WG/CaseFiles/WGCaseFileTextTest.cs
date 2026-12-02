#nullable enable
using System;
using System.Linq;
using Content.Server._WG.CaseFiles;
using NUnit.Framework;

namespace Content.Tests._WG.CaseFiles;

/// <summary>Evidence pasted into a ticket keeps character names and loses other players' usernames.</summary>
[TestFixture]
[TestOf(typeof(WGCaseFileText))]
public sealed class WGCaseFileTextTest
{
    private static readonly string[] Usernames = { "CaptainFothel", "Bob", "Al" };

    private static string Clean(string text, string? keep = "CaptainFothel")
    {
        return WGCaseFileText.Sanitize(text, Usernames, keep, "[hidden]", "[deleted]");
    }

    [Test]
    public void EntityDetailsGo()
    {
        Assert.That(Clean("Rianea Starling (1234/n5678, MobHuman, Bob) hit Joe (12/n34, MobHuman, CaptainFothel) with a crowbar"),
            Is.EqualTo("Rianea Starling hit Joe with a crowbar"));
    }

    [Test]
    public void DeletedEntitiesAreNamed()
    {
        Assert.That(Clean("Rianea (1/n2, MobHuman)D threw 7/n8D"), Is.EqualTo("Rianea threw [deleted]"));
    }

    [Test]
    public void OtherUsernamesAreHiddenAndTheTicketOwnersStays()
    {
        Assert.That(Clean("Bob said to CaptainFothel: bobcat"), Is.EqualTo("[hidden] said to CaptainFothel: bobcat"));
        Assert.That(Clean("Bob said to CaptainFothel", keep: null), Is.EqualTo("[hidden] said to [hidden]"));
    }

    [Test]
    public void ShortNamesAreLeftAlone()
    {
        Assert.That(Clean("Al fell over"), Is.EqualTo("Al fell over"));
    }

    [Test]
    public void ChunksStayUnderTheLimit()
    {
        var lines = Enumerable.Repeat(new string('x', 400), 10).ToList();
        var chunks = WGCaseFileText.Chunk("Header", lines);

        Assert.That(chunks, Has.Count.GreaterThan(1));
        Assert.That(chunks.All(c => c.Length <= WGCaseFileText.ChunkLength));
        Assert.That(chunks[0], Does.StartWith("Header"));
        Assert.That(string.Join("\n", chunks).Count(c => c == 'x'), Is.EqualTo(4000));
    }

    /// <summary>A note longer than one message is split across messages, not cut.</summary>
    [Test]
    public void LongLinesAreSplitNotCut()
    {
        var words = string.Join(" ", Enumerable.Range(0, 400).Select(i => $"word{i}"));
        var chunks = WGCaseFileText.Chunk("Header", new[] { words });

        Assert.That(chunks, Has.Count.GreaterThan(1));
        Assert.That(chunks.All(c => c.Length <= WGCaseFileText.ChunkLength));
        Assert.That(chunks[0], Does.StartWith("Header"));

        // The header may go in a message of its own when the first piece doesn't fit beside it.
        var said = string.Join(" ", chunks).Split(new[] { ' ', '\n' }, StringSplitOptions.RemoveEmptyEntries).Skip(1);
        Assert.That(said, Is.EqualTo(words.Split(' ')));
    }
}
