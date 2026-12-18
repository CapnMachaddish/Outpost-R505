using Content.Shared._WG.TitleScreen;
using NUnit.Framework;
using Robust.Shared.Utility;

namespace Content.Tests._WG.TitleScreen;

/// <summary>Pull request Markdown comes out as valid game markup, and the How to test section can be found.</summary>
[TestFixture]
[TestOf(typeof(WGMarkdown))]
public sealed class WGMarkdownTest
{
    private const string Body = """
        ## About the PR
        <!-- What did you change? -->

        Adds **bold**, *italic* and `code` to the [lobby](https://example.com), keeping snake_case_names.

        - [x] done item
        - [ ] open item
          - nested
        1. first

        > a quote

        | A | B |
        |---|:-:|
        | 1 | [2] |

        ```cs
        var x = list[0];
        ```

        ## How to test
        <!-- Describe the way it can be tested -->
        1. Join the lobby.
        2. Open the panel.

        ## Breaking changes
        None.
        """;

    /// <summary>A whole pull request description converts to markup the game can parse.</summary>
    [Test]
    public void OutputParses()
    {
        var markup = WGMarkdown.ToMarkup(Body);
        Assert.DoesNotThrow(() => FormattedMessage.FromMarkupOrThrow(markup), markup);
    }

    /// <summary>Headings, emphasis, code, links, lists, quotes, code blocks and tables come out as the matching markup.</summary>
    [Test]
    public void Converts()
    {
        var markup = WGMarkdown.ToMarkup(Body);
        Assert.Multiple(() =>
        {
            Assert.That(markup, Does.Contain("[head=2]About the PR[/head]"));
            Assert.That(markup, Does.Contain("[bold]bold[/bold]"));
            Assert.That(markup, Does.Contain("[italic]italic[/italic]"));
            Assert.That(markup, Does.Contain("[mono][color=#e5c25b]code[/color][/mono]"));
            Assert.That(markup, Does.Contain("[color=#56d4dc]lobby[/color]"));
            Assert.That(markup, Does.Not.Contain("https://example.com"));
            Assert.That(markup, Does.Contain("snake_case_names"));
            Assert.That(markup, Does.Contain("• "));
            Assert.That(markup, Does.Contain("1. first"));
            Assert.That(markup, Does.Contain("[italic]a quote[/italic]"));
            Assert.That(markup, Does.Contain("var x = list\\[0];"));
            Assert.That(markup, Does.Contain("\\[2]"));
            Assert.That(markup, Does.Not.Contain("What did you change"));
            Assert.That(markup, Does.Not.Contain("|---|"));
        });
    }

    /// <summary>Odd or broken Markdown still converts to markup the game can parse.</summary>
    [TestCase("plain [text] with \\ backslash")]
    [TestCase("**unclosed bold and *mixed** italic*")]
    [TestCase("<details><summary>More</summary>hidden</details> a < b")]
    [TestCase("![screenshot](https://example.com/a.png)")]
    [TestCase("```\nnever closed")]
    [TestCase("")]
    public void AnythingParses(string markdown)
    {
        Assert.DoesNotThrow(() => FormattedMessage.FromMarkupOrThrow(WGMarkdown.ToMarkup(markdown)));
    }

    /// <summary>HTML tags are dropped and their text kept, while a lone "<" stays.</summary>
    [Test]
    public void HtmlIsDropped()
    {
        var markup = WGMarkdown.ToMarkup("<details><summary>More</summary>hidden</details> a < b");
        Assert.That(markup, Is.EqualTo("Morehidden a < b"));
    }

    /// <summary>The How to test section is found whatever the heading's case.</summary>
    [Test]
    public void FindsHowToTest()
    {
        var section = WGMarkdown.Section(Body, "How to Test");
        Assert.That(section, Is.EqualTo("1. Join the lobby.\n2. Open the panel."));
    }

    /// <summary>A bold line on its own, with or without a colon, counts as a heading.</summary>
    [Test]
    public void BoldLineCountsAsHeading()
    {
        Assert.That(WGMarkdown.Section("**How to test:**\nClick it.\n\n**Changelog**\nx", "How to test"),
            Is.EqualTo("Click it."));
    }

    /// <summary>A code block closes only on a fence of its own kind, at least as long, with nothing after it.</summary>
    [Test]
    public void FencesCloseOnlyOnTheirOwnFence()
    {
        var markup = WGMarkdown.ToMarkup("````md\n```\n# not a heading\n```\n````\n~~~\n**not bold**\n~~~ trailing\n~~~\nafter");
        Assert.Multiple(() =>
        {
            Assert.That(markup, Does.Not.Contain("[head="), "a shorter fence inside a longer one doesn't close it");
            Assert.That(markup, Does.Contain("[mono][color=#e5c25b]```[/color][/mono]"));
            Assert.That(markup, Does.Not.Contain("[bold]"), "tilde fences hold code too");
            Assert.That(markup, Does.Contain("~~~ trailing"), "a fence with text after it doesn't close the block");
            Assert.That(markup, Does.EndWith("after"));
        });
    }

    /// <summary>A "# comment" inside a code block doesn't end the section it sits in.</summary>
    [Test]
    public void SectionKeepsFencedHashes()
    {
        var section = WGMarkdown.Section("## How to test\n```sh\n# build\necho ok\n```\n## Next\nx", "How to test");
        Assert.That(section, Is.EqualTo("```sh\n# build\necho ok\n```"));
    }

    /// <summary>Angle brackets in code spans and autolinks survive while real tags are dropped.</summary>
    [Test]
    public void CodeSpansAndAutolinksSurviveTagStripping()
    {
        var markup = WGMarkdown.ToMarkup("Uses `List<T>` and <https://example.com/a>, not <b>tags</b>.");
        Assert.Multiple(() =>
        {
            Assert.That(markup, Does.Contain("[mono][color=#e5c25b]List<T>[/color][/mono]"));
            Assert.That(markup, Does.Contain("https://example.com/a"));
            Assert.That(markup, Does.Contain("not tags."));
        });
        Assert.That(WGMarkdown.Section("## How to test\n`<Enter>`\n", "How to test"), Is.EqualTo("`<Enter>`"),
            "a section of only a code span isn't empty");
    }

    /// <summary>A comment marker shown as an example in code stays, and doesn't swallow the sections after it.</summary>
    [Test]
    public void CommentMarkersInCodeStay()
    {
        var fenced = "## About\n```html\n<!-- an example\n```\n## How to test\nDo it.";
        Assert.That(WGMarkdown.Section(fenced, "How to test"), Is.EqualTo("Do it."));
        Assert.That(WGMarkdown.ToMarkup(fenced), Does.Contain("<!-- an example"));

        var inline = "Start with `<!--` to hide a line.\n## How to test\nDo it.";
        Assert.That(WGMarkdown.Section(inline, "How to test"), Is.EqualTo("Do it."));
        Assert.That(WGMarkdown.ToMarkup(inline), Does.Contain("<!--"));

        // A span opened with several backticks closes only on as many, so its marker is code too.
        var doubled = "Use ``<!--``.\n## How to test\nDo it.";
        Assert.That(WGMarkdown.Section(doubled, "How to test"), Is.EqualTo("Do it."));
        Assert.That(WGMarkdown.ToMarkup(doubled), Does.Contain("[mono][color=#e5c25b]<!--[/color][/mono]"));
        Assert.That(WGMarkdown.ToMarkup("Run `` a`b `` now"), Does.Contain("[mono][color=#e5c25b]a`b[/color][/mono]"));

        // A code span can run onto the next line of its paragraph; a marker on that line is still code.
        var wrapped = "Use `example\n<!--`.\n## How to test\nDo it.";
        Assert.That(WGMarkdown.Section(wrapped, "How to test"), Is.EqualTo("Do it."));
        // A lone backtick with no closer in its paragraph is just a backtick, and a comment after it still goes.
        Assert.That(WGMarkdown.ToMarkup("It's 5` long <!-- note -->\n\nNext `one`"), Does.Not.Contain("note"));

        // A heading ends the paragraph, so a backtick left open before it can't pair with one after it.
        var stray = "Intro `unclosed\n## How to test\n<!-- private template note -->\nRun `client`.";
        Assert.That(WGMarkdown.ToMarkup(stray), Does.Not.Contain("private template note"));
        Assert.That(WGMarkdown.Section(stray, "How to test"), Is.EqualTo("Run `client`."));

        // An escaped backtick is plain text, so it can't pair with a real one and hide what follows.
        var escaped = "Show \\` and then `<!--`.\n## How to test\nJoin the lobby.";
        Assert.That(WGMarkdown.Section(escaped, "How to test"), Is.EqualTo("Join the lobby."));
        // A real comment outside code still goes, across lines too.
        Assert.That(WGMarkdown.ToMarkup("Keep <!-- drop\nthis --> me"), Is.EqualTo("Keep\nme").Or.EqualTo("Keep \n me"));
    }

    /// <summary>A code span that wraps onto the next line keeps everything in it, angle brackets included.</summary>
    [Test]
    public void WrappedCodeSpanStaysWhole()
    {
        Assert.That(WGMarkdown.ToMarkup("Use `example\n<Enter>`."),
            Does.Contain("[mono][color=#e5c25b]example <Enter>[/color][/mono]"));
    }

    /// <summary>A fence indented four spaces inside a block is code, so it can't close the block early.</summary>
    [Test]
    public void IndentedFenceDoesNotClose()
    {
        var section = WGMarkdown.Section("## How to test\n```sh\n    ```\n# build\nmake\n```\nDone.\n## Next\nx", "How to test");
        Assert.That(section, Does.Contain("# build").And.EndWith("Done."));

        // An opening fence one space in still leaves a four-space fence inside it as code.
        var shifted = WGMarkdown.Section("## How to test\n ```sh\n    ```\n# build\n ```\nDone.\n## Next\nx", "How to test");
        Assert.That(shifted, Does.Contain("# build").And.EndWith("Done."));
    }

    /// <summary>A fence four spaces in is indented code at the top level, but opens a block inside a list item.</summary>
    [Test]
    public void FencesOpenOnlyWhereTheyCan()
    {
        Assert.That(WGMarkdown.Section("    ```\n\n## How to test\nJoin lobby.", "How to test"), Is.EqualTo("Join lobby."));

        // Four spaces is where the text of "10. " starts, and of an item in an item.
        var numbered = WGMarkdown.Section("## How to test\n10. Build:\n    ```sh\n    # build\n    ```\nDone.\n## Next\nx", "How to test");
        Assert.That(numbered, Does.Contain("# build").And.EndWith("Done."));
        var nested = WGMarkdown.Section("## How to test\n- Build\n  - On Linux:\n\n    ```sh\n# build\n    ```\n- Done.\n## Next\nx", "How to test");
        Assert.That(nested, Does.Contain("# build").And.EndWith("- Done."));

        // Back out of the list, four spaces is code again.
        Assert.That(WGMarkdown.Section("- One\n\nText\n\n    ```\n\n## How to test\nJoin.", "How to test"), Is.EqualTo("Join."));
    }

    /// <summary>Brackets inside a link's label, balanced or escaped, belong to the label.</summary>
    [Test]
    public void LinkLabelsKeepTheirBrackets()
    {
        Assert.That(WGMarkdown.ToMarkup("[Guide [v2]](docs) end"), Is.EqualTo("[color=#56d4dc]Guide \\[v2][/color] end"));
        Assert.That(WGMarkdown.ToMarkup("[a \\] b](docs) end"), Is.EqualTo("[color=#56d4dc]a ] b[/color] end"));
        Assert.That(WGMarkdown.ToMarkup("![shot [2]](a.png) end"), Is.EqualTo("shot \\[2] end"));
        Assert.That(WGMarkdown.ToMarkup("[open [Guide](docs)"), Does.Contain("[color=#56d4dc]Guide[/color]"));
    }

    /// <summary>An escaped pipe stays inside its table cell, code spans included.</summary>
    [Test]
    public void EscapedPipeStaysInItsCell()
    {
        var markup = WGMarkdown.ToMarkup("| `a\\|b` | OR |");
        Assert.That(markup, Does.Contain("[mono][color=#e5c25b]a|b[/color][/mono]"));
        Assert.That(markup.Split("[color=#9aa3ad]|[/color]").Length, Is.EqualTo(2), "two cells, one bar between them");
    }

    /// <summary>Parentheses inside a link or picture address belong to it, so nothing of the address shows.</summary>
    [Test]
    public void LinkTargetsKeepTheirParentheses()
    {
        var markup = WGMarkdown.ToMarkup("[Guide](https://example.com/test_(old).md) next ![shot](a_(1).png) end");
        Assert.That(markup, Does.Not.Contain(".md)").And.Not.Contain(".png)"));
        Assert.That(markup, Does.Contain("[color=#56d4dc]Guide[/color] next shot end"));
    }
    /// <summary>A heading that is missing or has nothing under it gives no section.</summary>
    [Test]
    public void MissingOrEmptySection()
    {
        Assert.Multiple(() =>
        {
            Assert.That(WGMarkdown.Section("## About\ntext", "How to test"), Is.Null);
            Assert.That(WGMarkdown.Section("## How to test\n<!-- fill in -->\n## Next\n", "How to test"), Is.Null);
        });
    }
}
