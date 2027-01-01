#nullable enable
using Content.Client._WG.Mentors;
using Content.Server._WG.Mentors;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Mentors;

/// <summary>The server writes the mentor icon's tag by the name the client draws, and the client draws it once.</summary>
[TestFixture]
[TestOf(typeof(MentorIconTag))]
public sealed class MentorIconTagTest
{
    [Test]
    public void ServerAndClientNamesMatch()
    {
        Assert.That(MentorChatTag.TagName, Is.EqualTo(MentorIconTag.TagName));
    }

    [Test]
    public async Task OneIconPerTag()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        await pair.Client.WaitAssertion(() =>
        {
            var line = MentorChatTag.Insert("OOC: [bold]Ada:[/bold] hi", "Ada", $"[{MentorChatTag.TagName}/] ");
            var label = new RichTextLabel();
            label.SetMessage(FormattedMessage.FromMarkupOrThrow(line), (Type[]?) null);
            Assert.That(label.ChildCount, Is.EqualTo(1), "The icon isn't drawn exactly once.");
        });

        await pair.CleanReturnAsync();
    }
}
