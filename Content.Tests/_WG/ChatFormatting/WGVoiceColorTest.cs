#nullable enable
using System.Linq;
using Content.Shared._WG.ChatFormatting;
using NUnit.Framework;

namespace Content.Tests._WG.ChatFormatting;

/// <summary>A profile's voice colours are stored in one form, and anything else becomes none.</summary>
[TestFixture]
[TestOf(typeof(WGVoiceColor))]
public sealed class WGVoiceColorTest
{
    [Test]
    [TestCase("#FF0000", "#ff0000")]
    [TestCase("red, #00f", "#ff0000,#0000ff")]
    [TestCase("", "")]
    [TestCase(null, "")]
    [TestCase("#ff0000[/color]", "")]
    [TestCase("notacolor", "")]
    public void ValidationKeepsOnlyColors(string? stored, string expected)
    {
        Assert.That(WGVoiceColor.Validate(stored), Is.EqualTo(expected));
    }

    [Test]
    public void TooManyColorsAreNone()
    {
        var most = string.Join(",", Enumerable.Repeat("#123456", WGChatStyle.MaxGradientColors));
        Assert.Multiple(() =>
        {
            Assert.That(WGVoiceColor.Validate(most), Is.EqualTo(most));
            Assert.That(WGVoiceColor.Validate(most + ",#123456"), Is.Empty);
        });
    }
}
