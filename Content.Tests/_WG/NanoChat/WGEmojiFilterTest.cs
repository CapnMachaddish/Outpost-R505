using Content.Server._WG.NanoChat;
using NUnit.Framework;

namespace Content.Tests._WG.NanoChat;

/// <summary>Game chat loses its emoji but keeps older symbols (#982).</summary>
[TestFixture]
[TestOf(typeof(WGEmojiFilter))]
public sealed class WGEmojiFilterTest
{
    [TestCase("hello 😀", "hello ")]
    [TestCase("👍🏽 nice", " nice")]
    [TestCase("👨‍👩‍👧 family", " family")]
    [TestCase("❤️ love", "❤ love")]
    [TestCase("1️⃣ first", "1 first")]
    [TestCase("plain ♥ and ★ stay", "plain ♥ and ★ stay")]
    [TestCase("no emoji at all", "no emoji at all")]
    public void StripsEmojiOnly(string input, string expected)
    {
        Assert.That(WGEmojiFilter.Strip(input), Is.EqualTo(expected));
    }

    [TestCase("hello 😀", "hello [font=\"Default\"]😀[/font]")]
    [TestCase("👋🚀 then 😡", "[font=\"Default\"]👋🚀[/font] then [font=\"Default\"]😡[/font]")]
    [TestCase("no emoji at all", "no emoji at all")]
    public void WrapsEmojiInTheDefaultFont(string input, string expected)
    {
        Assert.That(WGEmojiFilter.WrapForDisplay(input), Is.EqualTo(expected));
    }

    [Test]
    public void EveryPickerEmojiIsStripped()
    {
        foreach (var emoji in new[] { "😀", "😂", "😊", "😍", "😎", "😉", "😢", "😭", "😡", "😮", "🤔", "😴", "👍", "👎", "👋", "🙏", "👀", "💙", "💀", "🔥", "🎉", "🍺", "🚀", "💰" })
            Assert.That(WGEmojiFilter.Strip(emoji), Is.Empty, emoji);
    }
}
