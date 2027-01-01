using Content.Client._WG.Humanoid;
using NUnit.Framework;

namespace Content.Tests._WG.Humanoid;

/// <summary>Tile names wrap onto two lines between words, and only the second line is cut short.</summary>
[TestFixture]
[TestOf(typeof(WolfgateTileCaption))]
public sealed class WolfgateTileCaptionTest
{
    // Every character 6 units wide.
    private static float Measure(string text) => text.Length * 6f;

    [Test]
    public void ShortNameStaysOnOneLine()
    {
        Assert.That(WolfgateTileCaption.Split("Beard (Full)", 96, Measure), Is.EqualTo(("Beard (Full)", "")));
    }

    [Test]
    public void LongNameWrapsBetweenWords()
    {
        Assert.That(WolfgateTileCaption.Split("Beard (Abraham Lincoln)", 96, Measure),
            Is.EqualTo(("Beard (Abraham", "Lincoln)")));
    }

    [Test]
    public void OverflowEndsInEllipsis()
    {
        var (first, second) = WolfgateTileCaption.Split("Beard (Five o Clock Shadow Very Long Indeed)", 96, Measure);
        Assert.That(first, Is.EqualTo("Beard (Five o"));
        Assert.That(second, Does.EndWith("…"));
        Assert.That(Measure(second), Is.LessThanOrEqualTo(96));
    }

    [Test]
    public void SingleLongWordBreaksInside()
    {
        var (first, second) = WolfgateTileCaption.Split("Supercalifragilisticexpialidocious", 96, Measure);
        Assert.That(Measure(first), Is.LessThanOrEqualTo(96));
        Assert.That(first + second.TrimEnd('…'), Does.StartWith("Supercalifragilistic"));
        Assert.That(Measure(second), Is.LessThanOrEqualTo(96));
    }

    [Test]
    public void TooWideEmojiIsNotSplitInHalf()
    {
        // Two emoji, each one surrogate pair 12 units wide, in 8 units: each line holds one whole pair.
        var (first, second) = WolfgateTileCaption.Split("\U0001F43A\U0001F43A", 8, Measure);
        Assert.That(first, Is.EqualTo("\U0001F43A"));
        Assert.That(second, Is.EqualTo("\U0001F43A…"));
    }
}
