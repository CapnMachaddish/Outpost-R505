using System.Linq;
using Content.Client._WG.TitleScreen;
using Content.Shared._WG.TitleScreen;
using NUnit.Framework;

namespace Content.Tests._WG.TitleScreen;

/// <summary>The wordmark's letters have their shapes, their places in the word and their cells in the bloom.</summary>
[TestFixture]
[TestOf(typeof(WGWordmarkLetters))]
public sealed class WGWordmarkLettersTest
{
    /// <summary>The letters run side by side, and the bloom's cells end to end, as wordmark.py draws them.</summary>
    [Test]
    public void LettersSitSideBySide()
    {
        Assert.That(WGWordmarkLetters.Count, Is.EqualTo(WGLetterReactions.Letters), "the panel counts the letters the same");
        Assert.That(WGWordmarkLetters.Width, Is.EqualTo(94));
        Assert.That(WGWordmarkLetters.BloomWidth, Is.EqualTo(144));
        for (var i = 1; i < WGWordmarkLetters.Count; i++)
        {
            Assert.That(WGWordmarkLetters.StartOf(i),
                Is.EqualTo(WGWordmarkLetters.StartOf(i - 1) + WGWordmarkLetters.WidthOf(i - 1) + WGWordmarkLetters.Gap));
            Assert.That(WGWordmarkLetters.BloomCell(i).Left, Is.EqualTo(WGWordmarkLetters.BloomCell(i - 1).Right));
        }
    }

    /// <summary>Every letter's pixels stay inside its own box and reach its top and bottom.</summary>
    [Test]
    public void PixelsFillTheirLetter()
    {
        for (var i = 0; i < WGWordmarkLetters.Count; i++)
        {
            var runs = WGWordmarkLetters.Runs(i);
            Assert.That(runs.Min(r => r.X), Is.Zero);
            Assert.That(runs.Max(r => r.X + r.Length), Is.EqualTo(WGWordmarkLetters.WidthOf(i)));
            Assert.That(runs.Min(r => r.Y), Is.Zero);
            Assert.That(runs.Max(r => r.Y), Is.EqualTo(WGWordmarkLetters.Cap - 1));
            Assert.That(runs.Where(r => r.Y == 0).All(r => r.Lit), Is.True, "the top of a stroke is its lit edge");
        }
    }

    /// <summary>A point finds the letter it is on or nearest to, and nothing past the bloom at either end.</summary>
    [Test]
    public void PointsFindTheirLetter()
    {
        for (var i = 0; i < WGWordmarkLetters.Count; i++)
        {
            Assert.That(WGWordmarkLetters.At(WGWordmarkLetters.StartOf(i)), Is.EqualTo(i));
            Assert.That(WGWordmarkLetters.At(WGWordmarkLetters.MiddleOf(i)), Is.EqualTo(i));
        }

        Assert.That(WGWordmarkLetters.At(-WGWordmarkLetters.Pad), Is.Zero);
        Assert.That(WGWordmarkLetters.At(-WGWordmarkLetters.Pad - 0.1f), Is.Null);
        Assert.That(WGWordmarkLetters.At(WGWordmarkLetters.Width + WGWordmarkLetters.Pad), Is.Null);
    }
}
