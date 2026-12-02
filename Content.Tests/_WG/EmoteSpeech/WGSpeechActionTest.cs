using Content.Shared._WG.EmoteSpeech;
using NUnit.Framework;

namespace Content.Tests._WG.EmoteSpeech;

/// <summary>An action typed before speech: where it ends, how it reads, and the lines it leaves alone.</summary>
[TestFixture]
[TestOf(typeof(WGSpeechAction))]
public sealed class WGSpeechActionTest
{
    [Test]
    [TestCase("Sighs loudly over the frequency before wuffing out*Hey so, where is everyone?",
        "sighs loudly over the frequency before wuffing out", "Hey so, where is everyone?", "one asterisk")]
    [TestCase("*sighs* Hey so", "sighs", "Hey so", "a leading pair")]
    [TestCase("*sighs*I *really* mean it", "sighs", "I *really* mean it", "a leading pair leaves the speech's own asterisks")]
    [TestCase("shrugs, * fine.", "shrugs", "fine.", "a trailing comma and spaces")]
    [TestCase("ID badge flashes* Security!", "ID badge flashes", "Security!", "a word in capitals stays")]
    public void ActionsAreSplitOff(string message, string action, string speech, string reason)
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGSpeechAction.TrySplit(message, out var foundAction, out var foundSpeech), reason);
            Assert.That(foundAction, Is.EqualTo(action), reason);
            Assert.That(foundSpeech, Is.EqualTo(speech), reason);
        });
    }

    [Test]
    [TestCase("Hello there", "no asterisk")]
    [TestCase("I *really* mean it", "two asterisks without a leading one")]
    [TestCase("sighs*", "nothing said")]
    [TestCase("*Hello", "nothing to act")]
    [TestCase("* Hello", "an empty action")]
    [TestCase("*sighs", "a leading asterisk never closed")]
    public void OtherLinesAreLeftAlone(string message, string reason)
    {
        Assert.That(WGSpeechAction.TrySplit(message, out _, out _), Is.False, reason);
    }

    [Test]
    public void SpeechIsCapitalised()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGSpeechAction.Capitalize("hey so"), Is.EqualTo("Hey so"));
            Assert.That(WGSpeechAction.Capitalize("Hey"), Is.EqualTo("Hey"));
            Assert.That(WGSpeechAction.Capitalize("..."), Is.EqualTo("..."));
            Assert.That(WGSpeechAction.Capitalize(string.Empty), Is.Empty);
        });
    }
}
