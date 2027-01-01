using Content.Server._WG.Mentors;
using NUnit.Framework;

namespace Content.Tests._WG.Mentors;

/// <summary>The mentor tag goes before the speaker's name, never into the wrap's markup or words.</summary>
[TestFixture]
[TestOf(typeof(MentorChatTag))]
public sealed class MentorChatTagTest
{
    private const string Tag = "[M] ";

    [TestCase("Ada", "OOC: [bold]Ada:[/bold] hi", "OOC: [bold][M] Ada:[/bold] hi")]
    [TestCase("bold", "OOC: [bold]bold:[/bold] hi", "OOC: [bold][M] bold:[/bold] hi")]
    [TestCase("OOC", "OOC: [bold]OOC:[/bold] hi", "OOC: [bold][M] OOC:[/bold] hi")]
    [TestCase("color", "OOC: [bold][color=#fff]color[/color]:[/bold] hi", "OOC: [bold][color=#fff][M] color[/color]:[/bold] hi")]
    [TestCase("Bob", "LOOC: [bold]Bob:[/bold] Bob said hi", "LOOC: [bold][M] Bob:[/bold] Bob said hi")]
    public void TagGoesBeforeTheName(string name, string wrapped, string expected)
    {
        Assert.That(MentorChatTag.Insert(wrapped, name, Tag), Is.EqualTo(expected));
    }

    [Test]
    public void MissingNameLeavesTheLine()
    {
        Assert.Multiple(() =>
        {
            Assert.That(MentorChatTag.Insert("OOC: [bold]Ada:[/bold] hi", "Zed", Tag), Is.EqualTo("OOC: [bold]Ada:[/bold] hi"));
            Assert.That(MentorChatTag.Insert("OOC: [bold]Ada:[/bold] hi", "", Tag), Is.EqualTo("OOC: [bold]Ada:[/bold] hi"));
        });
    }
}
