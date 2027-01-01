using Content.Shared._WG.MarkupTags;
using NUnit.Framework;
using Robust.Shared.Utility;

namespace Content.Tests._WG.MarkupTags;

/// <summary>Closing tags that close nothing are dropped, and everything else in a message stays as it was.</summary>
[TestFixture]
[TestOf(typeof(WGMarkupTags))]
public sealed class WGMarkupTagsTest
{
    [Test]
    [TestCase("a[/color]b", "ab", "a closing tag alone")]
    [TestCase("[color=red]a[/color][/color] b", "[color=red]a[/color] b", "one closing tag too many")]
    [TestCase("[/bold][bold]a[/bold]", "[bold]a[/bold]", "closed before it opens")]
    [TestCase("[bold]a[/italic] b[/bold]", "[bold]a b[/bold]", "another tag's closing")]
    [TestCase("[font size=14]a[/font][/font] b", "[font size=14]a[/font] b", "attributes stay")]
    [TestCase("[head]a[/head]", "[head]a", "a heading without a level opens nothing")]
    [TestCase("[head=2]a[/head][/head]", "[head=2]a[/head]", "a heading with one does")]
    public void StrayClosingsAreDropped(string typed, string expected, string reason)
    {
        var tidied = FormattedMessage.FromMarkupPermissive(typed).DropStrayClosings();
        Assert.That(tidied.ToMarkup(), Is.EqualTo(FormattedMessage.FromMarkupPermissive(expected).ToMarkup()), reason);
    }

    [Test]
    [TestCase("plain text", "no tags")]
    [TestCase("[color=red]a [bold]b[/bold][/color]", "nested")]
    [TestCase("[bold][italic]a[/bold][/italic]", "closed in another order")]
    [TestCase("[color=red]a", "left open")]
    [TestCase("[bullet/]a [cmdlink=\"a\" command=\"b\"/]", "self-closing")]
    [TestCase("\\[/color] a", "escaped")]
    public void TheRestIsTheSameMessage(string typed, string reason)
    {
        var message = FormattedMessage.FromMarkupPermissive(typed);
        Assert.That(message.DropStrayClosings(), Is.SameAs(message), reason);
    }
}
