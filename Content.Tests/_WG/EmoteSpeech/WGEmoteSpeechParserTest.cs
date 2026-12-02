using System.Linq;
using Content.Shared._WG.EmoteSpeech;
using NUnit.Framework;

namespace Content.Tests._WG.EmoteSpeech;

[TestFixture]
[TestOf(typeof(WGEmoteSpeechParser))]
public sealed class WGEmoteSpeechParserTest
{
    private static (string Text, bool Spoken)[] Split(string emote)
    {
        return WGEmoteSpeechParser.Split(emote).Select(s => (s.Text, s.Spoken)).ToArray();
    }

    [Test]
    public void NarrationAndQuotes()
    {
        Assert.That(Split("leans in. \"Over here.\" She waves."), Is.EqualTo(new[]
        {
            ("leans in. ", false),
            ("Over here.", true),
            (" She waves.", false),
        }));
    }

    [Test]
    public void NoQuotesIsAllNarration()
    {
        var segments = WGEmoteSpeechParser.Split("waves");
        Assert.Multiple(() =>
        {
            Assert.That(segments, Has.Count.EqualTo(1));
            Assert.That(WGEmoteSpeechParser.HasSpeech(segments), Is.False);
        });
    }

    [Test]
    public void UnclosedQuoteRunsToTheEnd()
    {
        Assert.That(Split("sighs. \"Fine, then"), Is.EqualTo(new[] { ("sighs. ", false), ("Fine, then", true) }));
    }

    [Test]
    public void CurlyQuotes()
    {
        Assert.That(Split("nods. “Sure.”"), Is.EqualTo(new[] { ("nods. ", false), ("Sure.", true) }));
    }

    [Test]
    public void EmptyQuotesSayNothing()
    {
        Assert.That(WGEmoteSpeechParser.HasSpeech(WGEmoteSpeechParser.Split("shrugs \"\" and leaves")), Is.False);
    }

    [Test]
    public void SegmentsAreCapped()
    {
        var emote = string.Concat(Enumerable.Repeat("a \"b\" ", 40));
        var segments = WGEmoteSpeechParser.Split(emote);
        Assert.Multiple(() =>
        {
            Assert.That(segments, Has.Count.LessThanOrEqualTo(WGEmoteSpeechParser.MaxSegments));
            Assert.That(string.Concat(segments.Select(s => s.Text)).Length, Is.GreaterThan(0));
        });
    }
}
