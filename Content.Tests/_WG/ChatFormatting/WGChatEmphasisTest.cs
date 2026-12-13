using Content.Shared._WG.ChatFormatting;
using NUnit.Framework;
using Robust.Shared.Utility;

namespace Content.Tests._WG.ChatFormatting;

/// <summary>Emphasis inside emphasis adds up: each tag names every style in force, since a tag swaps the whole font.</summary>
[TestFixture]
[TestOf(typeof(WGChatEmphasis))]
public sealed class WGChatEmphasisTest
{
    [Test]
    [TestCase("+a |b| c+", "[bold]a [bolditalic]b[/bolditalic] c[/bold]", "italic inside bold")]
    [TestCase("|a +b+ c|", "[italic]a [bolditalic]b[/bolditalic] c[/italic]", "bold inside italic")]
    [TestCase("+|both|+", "[bold][bolditalic]both[/bolditalic][/bold]", "bold around italic, same words")]
    [TestCase("|+both+|", "[italic][bolditalic]both[/bolditalic][/italic]", "italic around bold, same words")]
    [TestCase("^quiet^", "[font size=8]quiet[/font]", "small alone")]
    [TestCase("+a ^b^+", "[bold]a [bold size=8]b[/bold][/bold]", "small inside bold")]
    [TestCase("^a +b+^", "[font size=8]a [bold size=8]b[/bold][/font]", "bold inside small")]
    [TestCase("|a ^b^|", "[italic]a [italic size=8]b[/italic][/italic]", "small inside italic")]
    [TestCase("^a |b|^", "[font size=8]a [italic size=8]b[/italic][/font]", "italic inside small")]
    [TestCase("+|^all^|+", "[bold][bolditalic][bolditalic size=8]all[/bolditalic][/bolditalic][/bold]", "all three")]
    [TestCase("+a |b ^c^ d| e+",
        "[bold]a [bolditalic]b [bolditalic size=8]c[/bolditalic] d[/bolditalic] e[/bold]",
        "three deep, with text between")]
    [TestCase("+a+ |b|", "[bold]a[/bold] [italic]b[/italic]", "side by side stays separate")]
    public void NestedEmphasisAddsUp(string input, string expected, string reason)
    {
        Assert.That(WGChatEmphasis.Convert(input), Is.EqualTo(expected), reason);
    }

    [Test]
    [TestCase("nods", "nods", "plain")]
    [TestCase("+nods+", "[bolditalic]nods[/bolditalic]", "bold in an italic wrap")]
    [TestCase("|nods|", "[italic]nods[/italic]", "italic in an italic wrap")]
    [TestCase("^nods^", "[italic size=8]nods[/italic]", "small in an italic wrap keeps the italics")]
    [TestCase("+a ^b^+", "[bolditalic]a [bolditalic size=8]b[/bolditalic][/bolditalic]", "small inside bold in an italic wrap")]
    public void AnItalicWrapCountsAsItalic(string input, string expected, string reason)
    {
        Assert.That(WGChatEmphasis.Convert(input, italic: true), Is.EqualTo(expected), reason);
    }

    [Test]
    [TestCase("+a |b+ c|", "[bold]a [bolditalic]b[/bolditalic][/bold][italic] c[/italic]", "bold ends inside italic")]
    [TestCase("|a +b| c+", "[italic]a [bolditalic]b[/bolditalic][/italic][bold] c[/bold]", "italic ends inside bold")]
    [TestCase("a^b+c|d^e+f|g",
        "a[font size=8]b[bold size=8]c[bolditalic size=8]d[/bolditalic][/bold][/font][bold][bolditalic]e[/bolditalic][/bold][italic]f[/italic]g",
        "three that cross, each closing after the next opens")]
    public void CrossingEmphasisClosesAndReopens(string input, string expected, string reason)
    {
        Assert.That(WGChatEmphasis.Convert(input), Is.EqualTo(expected), reason);
    }

    [Test]
    [TestCase("C++ and C++", "C++ and C++", "two together hold nothing")]
    [TestCase("+++loud+++", "++[bold]loud[/bold]++", "a pair inside doubled delimiters")]
    [TestCase("|+|+", "|+|+", "pairs that hold only each other")]    [TestCase("2 + 2", "2 + 2", "a lone delimiter")]
    [TestCase("|a ~| b|", "[italic]a | b[/italic]", "an escaped delimiter")]
    public void UnpairedDelimitersShowAsTyped(string input, string expected, string reason)
    {
        Assert.That(WGChatEmphasis.Convert(input), Is.EqualTo(expected), reason);
    }

    [Test]
    public void EveryResultParsesAsMarkup()
    {
        foreach (var input in new[] { "+a |b ^c^ d| e+", "^a +b+^", "|+x+| ~+ +y", "+[bold]typed[/bold] |x|+", "a^b+c|d^e+f|g", "|+^|+^|+^" })
        {
            foreach (var italic in new[] { false, true })
            {
                var markup = WGChatEmphasis.Safe(input, italic);
                Assert.That(FormattedMessage.ValidMarkup(markup), Is.True, $"{input} gave markup that doesn't parse: {markup}");
            }
        }
    }

    [Test]
    public void SpansAreReadAsTheConverterReadsThem()
    {
        //                                   0123456789012345
        var spans = WGChatEmphasis.Spans("a +b |c| d+ ~|e ^f");

        Assert.That(spans, Is.EqualTo(new[]
        {
            new WGEmphasisSpan(2, 10, '+'),
            new WGEmphasisSpan(5, 7, '|'),
        }));
    }

    [Test]
    [TestCase("^can you not please?^", true, "a whole message in small")]
    [TestCase("^quiet^ then loud", true, "small at the start")]
    [TestCase("^canHello", false, "a language prefix")]
    [TestCase("^canHello ^quiet^", false, "a language prefix before small text")]
    [TestCase("^^", false, "an empty pair stays as typed")]
    [TestCase("hello ^quiet^", false, "small that doesn't open the message")]
    public void SmallAtTheStartIsNotALanguagePrefix(string input, bool expected, string reason)
    {
        Assert.That(WGChatEmphasis.OpensSmall(input), Is.EqualTo(expected), reason);
    }
}
