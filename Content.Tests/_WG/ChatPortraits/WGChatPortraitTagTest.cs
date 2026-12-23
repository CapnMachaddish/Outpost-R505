using System.Linq;
using Content.Client._WG.ChatFade;
using Content.Client._WG.ChatPortraits;
using NUnit.Framework;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.Tests._WG.ChatPortraits;

/// <summary>The headshot tag of a chat line keeps its picture as the chat window fades and comes back.</summary>
[TestFixture]
[TestOf(typeof(WGChatPortraitTag))]
public sealed class WGChatPortraitTagTest
{
    private const string Hash = "AB12";

    [Test]
    public void TheHeadshotFadesWithItsLine()
    {
        var line = new FormattedMessage();
        WGChatPortraitTag.Add(line, Hash);
        line.PushColor(Color.White);
        line.AddText("hello");
        line.Pop();

        var faded = WGChatFade.Scale(line, 0.5f);
        var restored = WGChatFade.Scale(faded, 1f);

        Assert.Multiple(() =>
        {
            Assert.That(Tag(faded).Value.StringValue, Is.EqualTo(Hash));
            Assert.That(Tag(faded).Attributes, Has.Count.EqualTo(1), "a faded line's headshot is drawn fainter");
            Assert.That(Tag(restored).Value.StringValue, Is.EqualTo(Hash));
            Assert.That(Tag(restored).Attributes, Is.Empty, "and as before once the line is back");
            Assert.That(restored.Nodes, Has.Count.EqualTo(line.Nodes.Count));
        });
    }

    private static MarkupNode Tag(FormattedMessage message)
    {
        return message.Nodes.Single(node => node.Name == WGChatPortraitTag.TagName && !node.Closing);
    }
}
