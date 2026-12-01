using Content.Shared._WG.ChatFormatting;
using Content.Shared._WG.ChatInput;
using NUnit.Framework;

namespace Content.Tests._WG.ChatInput;

/// <summary>The composer's formatting buttons wrap, unwrap and start emphasis in the right places.</summary>
[TestFixture]
[TestOf(typeof(WGChatFormatEdit))]
public sealed class WGChatFormatEditTest
{
    [Test]
    public void WrapsTheSelection()
    {
        var result = WGChatFormatEdit.Toggle("she leans in close", 4, 9, WGChatFormatEdit.Italic);

        Assert.Multiple(() =>
        {
            Assert.That(result.Text, Is.EqualTo("she |leans| in close"));
            Assert.That(result.Text[result.SelectionStart..result.SelectionEnd], Is.EqualTo("leans"));
            Assert.That(WGChatEmphasis.Safe(result.Text), Is.EqualTo("she [italic]leans[/italic] in close"));
        });
    }

    [Test]
    public void EachButtonHasItsDelimiter()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGChatFormatEdit.Toggle("word", 0, 4, WGChatFormatEdit.Bold).Text, Is.EqualTo("+word+"));
            Assert.That(WGChatFormatEdit.Toggle("word", 0, 4, WGChatFormatEdit.Italic).Text, Is.EqualTo("|word|"));
            Assert.That(WGChatFormatEdit.Toggle("word", 0, 4, WGChatFormatEdit.Small).Text, Is.EqualTo("^word^"));
        });
    }

    [Test]
    public void SelectionMayRunBackwards()
    {
        Assert.That(WGChatFormatEdit.Toggle("a word", 6, 2, WGChatFormatEdit.Bold).Text, Is.EqualTo("a +word+"));
    }

    [Test]
    public void SpacesStayOutsideTheEmphasis()
    {
        var result = WGChatFormatEdit.Toggle("one two three", 3, 8, WGChatFormatEdit.Bold);

        Assert.Multiple(() =>
        {
            Assert.That(result.Text, Is.EqualTo("one +two+ three"));
            Assert.That(result.Text[result.SelectionStart..result.SelectionEnd], Is.EqualTo("two"));
        });
    }

    [Test]
    public void PressingAgainTakesItOff()
    {
        var wrapped = WGChatFormatEdit.Toggle("a quiet word", 2, 7, WGChatFormatEdit.Small);
        var unwrapped = WGChatFormatEdit.Toggle(wrapped.Text, wrapped.SelectionStart, wrapped.SelectionEnd, WGChatFormatEdit.Small);

        Assert.Multiple(() =>
        {
            Assert.That(wrapped.Text, Is.EqualTo("a ^quiet^ word"));
            Assert.That(unwrapped.Text, Is.EqualTo("a quiet word"));
            Assert.That(unwrapped.Text[unwrapped.SelectionStart..unwrapped.SelectionEnd], Is.EqualTo("quiet"));
        });
    }

    [Test]
    public void SelectingTheDelimitersTooTakesItOff()
    {
        var result = WGChatFormatEdit.Toggle("a +loud+ word", 2, 8, WGChatFormatEdit.Bold);

        Assert.Multiple(() =>
        {
            Assert.That(result.Text, Is.EqualTo("a loud word"));
            Assert.That(result.Text[result.SelectionStart..result.SelectionEnd], Is.EqualTo("loud"));
        });
    }

    [Test]
    public void OtherEmphasisNests()
    {
        var result = WGChatFormatEdit.Toggle("a |soft| word", 2, 8, WGChatFormatEdit.Bold);

        Assert.Multiple(() =>
        {
            Assert.That(result.Text, Is.EqualTo("a +|soft|+ word"));
            Assert.That(WGChatEmphasis.Safe(result.Text), Is.EqualTo("a [bold][italic]soft[/italic][/bold] word"));
        });
    }

    [Test]
    public void NothingSelectedStartsAPair()
    {
        var result = WGChatFormatEdit.Toggle("say  now", 4, 4, WGChatFormatEdit.Italic);

        Assert.Multiple(() =>
        {
            Assert.That(result.Text, Is.EqualTo("say || now"));
            Assert.That(result.SelectionStart, Is.EqualTo(5));
            Assert.That(result.SelectionEnd, Is.EqualTo(5));
        });
    }

    [Test]
    public void AnEmptyPairIsTakenBackOut()
    {
        var started = WGChatFormatEdit.Toggle("say ", 4, 4, WGChatFormatEdit.Bold);
        var undone = WGChatFormatEdit.Toggle(started.Text, started.SelectionStart, started.SelectionEnd, WGChatFormatEdit.Bold);

        Assert.Multiple(() =>
        {
            Assert.That(started.Text, Is.EqualTo("say ++"));
            Assert.That(undone.Text, Is.EqualTo("say "));
            Assert.That(undone.SelectionStart, Is.EqualTo(4));
            Assert.That(undone.SelectionEnd, Is.EqualTo(4));
        });
    }

    [Test]
    public void OnlySpacesSelectedStartsAPairAtTheCaret()
    {
        var result = WGChatFormatEdit.Toggle("a   b", 1, 4, WGChatFormatEdit.Bold);

        Assert.Multiple(() =>
        {
            Assert.That(result.Text, Is.EqualTo("a++   b"));
            Assert.That(result.SelectionStart, Is.EqualTo(2));
        });
    }

    [Test]
    public void TheSameDelimiterInsideIsEscaped()
    {
        var result = WGChatFormatEdit.Toggle("2 + 2", 0, 5, WGChatFormatEdit.Bold);

        Assert.Multiple(() =>
        {
            Assert.That(result.Text, Is.EqualTo("+2 ~+ 2+"));
            Assert.That(WGChatEmphasis.Safe(result.Text), Is.EqualTo("[bold]2 + 2[/bold]"));
        });
    }

    [Test]
    public void AnEscapedDelimiterIsNotEscapedTwice()
    {
        Assert.That(WGChatFormatEdit.Toggle("2 ~+ 2", 0, 6, WGChatFormatEdit.Bold).Text, Is.EqualTo("+2 ~+ 2+"));
    }

    [Test]
    public void AnEscapedDelimiterOutsideIsNotAWrap()
    {
        // The ~+ before the word is a literal plus, so the word isn't bold yet.
        Assert.That(WGChatFormatEdit.Toggle("~+word+", 2, 6, WGChatFormatEdit.Bold).Text, Is.EqualTo("~++word++"));
    }

    [Test]
    public void ATrailingTildeStaysOutside()
    {
        // Inside, it would escape the closing delimiter.
        Assert.That(WGChatFormatEdit.Toggle("wave~", 0, 5, WGChatFormatEdit.Italic).Text, Is.EqualTo("|wave|~"));
    }

    [Test]
    public void EmphasisSpansParagraphs()
    {
        var result = WGChatFormatEdit.Toggle("one\n\ntwo", 0, 8, WGChatFormatEdit.Italic);

        Assert.Multiple(() =>
        {
            Assert.That(result.Text, Is.EqualTo("|one\n\ntwo|"));
            Assert.That(WGChatEmphasis.Safe(result.Text), Is.EqualTo("[italic]one\n\ntwo[/italic]"));
        });
    }

    [Test]
    public void OutOfRangeSelectionIsClamped()
    {
        Assert.That(WGChatFormatEdit.Toggle("word", -3, 99, WGChatFormatEdit.Bold).Text, Is.EqualTo("+word+"));
    }
}
