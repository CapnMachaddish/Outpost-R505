using System.Linq;
using Content.Shared._WG.StaffMentions;
using NUnit.Framework;

namespace Content.Tests._WG.StaffMentions;

/// <summary>Checks how pings are found, taken out of text, marked in markup and completed with Tab.</summary>
[TestFixture]
[TestOf(typeof(WGStaffMentionText))]
public sealed class WGStaffMentionTextTest
{
    private static readonly string[] Names = { "Ada", "adam_k", "Zoe" };

    [Test]
    public void FindsOnlineNamesWhateverTheCase()
    {
        var found = WGStaffMentionText.Find("hi @ada and @ZOE, not @nobody", Names);
        Assert.That(found.Select(m => m.Name), Is.EqualTo(new[] { "Ada", "Zoe" }));
        Assert.That(found[0].Start, Is.EqualTo(3));
        Assert.That(found[0].Length, Is.EqualTo(4));
    }

    [Test]
    public void IgnoresAnAtInsideAWord()
    {
        Assert.That(WGStaffMentionText.Find("mail ada@zoe or @@zoe", Names), Is.Empty);
    }

    [Test]
    public void TakesTheWholeName()
    {
        // "@adam_k" is one name, not "@ada" followed by "m_k".
        var found = WGStaffMentionText.Find("@adam_k look", Names);
        Assert.That(found.Single().Name, Is.EqualTo("adam_k"));
        Assert.That(WGStaffMentionText.Find("@adams look", Names), Is.Empty);
    }

    [TestCase("@ada, over here", "over here")]
    [TestCase("@ada: over here", "over here")]
    [TestCase("over here @ada", "over here")]
    [TestCase("hey @ada, over here", "hey, over here")]
    [TestCase("hey @ada over here", "hey over here")]
    [TestCase("@ada @zoe look", "look")]
    [TestCase("@ada", "")]
    public void StripLeavesNoGaps(string text, string expected)
    {
        var found = WGStaffMentionText.Find(text, Names);
        Assert.That(WGStaffMentionText.Strip(text, found), Is.EqualTo(expected));
    }

    [Test]
    public void MarksTextButNotTags()
    {
        var markup = "[color=#fff @ada]x[/color] hello @Ada and @adam_k";
        var marked = WGStaffMentionText.Mark(markup, "ada", "<", ">", out var found);
        Assert.That(found, Is.True);
        Assert.That(marked, Is.EqualTo("[color=#fff @ada]x[/color] hello <@Ada> and @adam_k"));
    }

    [Test]
    public void MarkLeavesOtherNamesAlone()
    {
        var marked = WGStaffMentionText.Mark("hello @zoe", "ada", "<", ">", out var found);
        Assert.That(found, Is.False);
        Assert.That(marked, Is.EqualTo("hello @zoe"));
    }

    [Test]
    public void TabCompletesAndCycles()
    {
        Assert.That(WGStaffMentionText.TryComplete("hi @ad", 6, Names, null, false, out var first), Is.True);
        Assert.That(first!.Text, Is.EqualTo("hi @Ada "));
        Assert.That(first.Caret, Is.EqualTo(8));

        Assert.That(WGStaffMentionText.TryComplete(first.Text, first.Caret, Names, first, false, out var second), Is.True);
        Assert.That(second!.Text, Is.EqualTo("hi @adam_k "));

        // Past the last match it comes round to the first; Ctrl+Tab goes back.
        WGStaffMentionText.TryComplete(second.Text, second.Caret, Names, second, false, out var wrapped);
        Assert.That(wrapped!.Text, Is.EqualTo("hi @Ada "));
        WGStaffMentionText.TryComplete(wrapped.Text, wrapped.Caret, Names, wrapped, true, out var back);
        Assert.That(back!.Text, Is.EqualTo("hi @adam_k "));
    }

    [Test]
    public void TabKeepsTheRestOfTheText()
    {
        WGStaffMentionText.TryComplete("@z look", 2, Names, null, false, out var next);
        Assert.That(next!.Text, Is.EqualTo("@Zoe look"));
        Assert.That(next.Caret, Is.EqualTo(4));

        // The rest of a word under the caret is replaced with the name.
        WGStaffMentionText.TryComplete("@zxy", 2, Names, null, false, out var inWord);
        Assert.That(inWord!.Text, Is.EqualTo("@Zoe "));
    }

    [Test]
    public void TabOutsideAPingIsLeftAlone()
    {
        Assert.That(WGStaffMentionText.TryComplete("hello ad", 8, Names, null, false, out _), Is.False);
        Assert.That(WGStaffMentionText.TryComplete("mail ada@zo", 11, Names, null, false, out _), Is.False);
    }

    [Test]
    public void TabWithNoMatchTakesTheKey()
    {
        Assert.That(WGStaffMentionText.TryComplete("@qq", 3, Names, null, false, out var next), Is.True);
        Assert.That(next, Is.Null);
    }

    [Test]
    public void TabAfterABareAtListsEveryone()
    {
        WGStaffMentionText.TryComplete("@", 1, Names, null, false, out var next);
        Assert.That(next!.Candidates, Is.EqualTo(new[] { "Ada", "adam_k", "Zoe" }));
    }
}
