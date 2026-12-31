using System;
using Content.Client._WG.Feedback;
using Content.Shared._WG.Feedback;
using NUnit.Framework;

namespace Content.Tests._WG.Feedback;

/// <summary>A report that hasn't been sent comes back from the player's disk as it was, or not at all.</summary>
[TestFixture]
[TestOf(typeof(FeedbackDraft))]
public sealed class FeedbackDraftTest
{
    private static readonly FeedbackDraft Draft = new(
        new FeedbackForm(
            FeedbackKind.Bug,
            FeedbackWhen.Earlier,
            FeedbackSeverity.Blocking,
            "ships",
            "The helm = broken \\ stuck",
            "First line\n\nend\nkey=value\\n not a new line \u00e9\u4e16",
            "1. Sit.\n2. Steer.",
            string.Empty),
        Guid.NewGuid(),
        new DateTime(2026, 12, 30, 18, 4, 5, DateTimeKind.Utc),
        Guid.NewGuid());

    [Test]
    public void ComesBackAsItWas()
    {
        Assert.That(FeedbackDraft.Decode(Draft.Encode()), Is.EqualTo(Draft));
    }

    [Test]
    public void ADamagedOneIsNone()
    {
        var text = Draft.Encode();
        Assert.Multiple(() =>
        {
            Assert.That(FeedbackDraft.Decode(string.Empty), Is.Null);
            Assert.That(FeedbackDraft.Decode(new string('\0', text.Length)), Is.Null);
            Assert.That(FeedbackDraft.Decode("wg-feedback-draft 1\nend"), Is.Null);
            Assert.That(FeedbackDraft.Decode(text.Replace("draft 1", "draft 2")), Is.Null);
            Assert.That(FeedbackDraft.Decode(text.Replace("when=2", "when=9")), Is.Null);
            Assert.That(FeedbackDraft.Decode(text.Replace("kind=0", "kind=2")), Is.Null, "A survey has no draft.");
            Assert.That(FeedbackDraft.Decode(text.Replace("category=ships", "category=nonsense")), Is.Null);
            Assert.That(FeedbackDraft.Decode(text.Replace("opened=", "opened=9999999999")), Is.Null);
        });

        // Cut short anywhere, and with any one character gone wrong, it is a draft or none, and never throws.
        for (var i = 0; i < text.Length; i++)
        {
            var at = i;
            Assert.That(FeedbackDraft.Decode(text[..at]), Is.Null, $"Cut at {at}.");
            Assert.DoesNotThrow(() => FeedbackDraft.Decode(string.Concat(text[..at], "\uffff", text[(at + 1)..])));
        }
    }

    [Test]
    public void TextTooLongForAReportIsNotLost()
    {
        var form = Draft.Form with { Description = new string('x', 90000), Steps = new string('\n', 30000), Expected = new string('\u4e16', 30000) };
        Assert.That(FeedbackDraft.Decode((Draft with { Form = form }).Encode())!.Form, Is.EqualTo(form));
    }
}
