using System;
using System.Diagnostics;
using System.Linq;
using Content.Shared._WG.ChatFormatting;
using NUnit.Framework;

namespace Content.Tests._WG.ChatFormatting;

/// <summary>Colours stay on their words when accents, prefixes and scrambling change the message.</summary>
[TestFixture]
[TestOf(typeof(WGStyleAlign))]
public sealed class WGStyleAlignTest
{
    /// <summary>Colours that tell each character apart: its index in the words as typed.</summary>
    private static int[] Map(string from, string to)
    {
        var styles = Enumerable.Range(0, from.Length).Select(i => new WGCharStyle(i)).ToArray();
        return WGStyleAlign.Map(from, styles, to).Select(style => style.Value).ToArray();
    }

    /// <summary>Styles stay on their letters through capitals, punctuation, prefixes, muffling and drawn-out letters.</summary>
    [Test]
    [TestCase("hello there", "hello there", "0,1,2,3,4,5,6,7,8,9,10", "the same words")]
    [TestCase("hello there", "Hello there.", "0,1,2,3,4,5,6,7,8,9,10,10", "a capital and a full stop")]
    [TestCase("hello there", "h~~l~ t~~~e", "0,1,2,3,4,5,6,7,8,9,10", "muffled")]
    [TestCase(";hello", "Hello.", "1,2,3,4,5,5", "a prefix taken off and a full stop added")]
    [TestCase(":e hello", "Hello.", "3,4,5,6,7,7", "a radio key taken off")]
    [TestCase("so is it", "so isss it", "0,1,2,3,4,4,4,5,6,7", "an accent drawing out a letter")]
    [TestCase("a b", "", "", "nothing left")]
    public void ColorsFollowTheirWords(string from, string to, string expected, string reason)
    {
        Assert.That(string.Join(",", Map(from, to)), Is.EqualTo(expected), reason);
    }

    /// <summary>Words replaced outright take the styles spread evenly, in the order they were typed.</summary>
    [Test]
    public void ReplacedWordsSpreadTheirColors()
    {
        var mapped = Map("one two three", "zorb blat krin vok dast");
        Assert.Multiple(() =>
        {
            Assert.That(mapped, Is.Ordered, "The colours must run the same way they were typed.");
            Assert.That(mapped[0], Is.EqualTo(0));
            Assert.That(mapped[^1], Is.EqualTo(12));
        });
    }

    /// <summary>An added word leaves the styles of the words around it in place.</summary>
    [Test]
    public void AWordAddedInTheMiddleMovesNothingElse()
    {
        var mapped = Map("red green blue", "red um green blue");
        Assert.Multiple(() =>
        {
            Assert.That(mapped.Take(3), Is.EqualTo(new[] { 0, 1, 2 }));
            Assert.That(mapped.Skip(7), Is.EqualTo(Enumerable.Range(4, 10)));
        });
    }

    /// <summary>A long message whose words mostly differ takes the even-spread fallback and stays fast.</summary>
    [Test]
    public void ALongMessageStaysFast()
    {
        var from = string.Concat(Enumerable.Range(0, 2500).Select(i => (char) ('a' + i % 26) + " "));
        var to = string.Concat(Enumerable.Range(0, 2500).Select(i => (char) ('a' + i * 7 % 26) + " "));
        Map("warm up", "warmed up");

        var watch = Stopwatch.StartNew();
        var mapped = Map(from, to);
        watch.Stop();

        Assert.Multiple(() =>
        {
            Assert.That(mapped, Has.Length.EqualTo(to.Length));
            Assert.That(watch.ElapsedMilliseconds, Is.LessThan(500));
        });
    }
}
