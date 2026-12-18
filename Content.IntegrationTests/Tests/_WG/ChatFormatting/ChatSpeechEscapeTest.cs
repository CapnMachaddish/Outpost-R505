#nullable enable
using System.Linq;
using Content.Client.UserInterface.Systems.Chat;
using Content.IntegrationTests.Tests._WG.Genitals;
using Content.Server.Chat.Systems;
using Content.Shared.Chat;
using Robust.Client.UserInterface;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.ChatFormatting;

/// <summary>Markup a player types shows as text to listeners; only emphasis and the style tags change how it looks.</summary>
[TestFixture]
[TestOf(typeof(ChatSystem))]
public sealed class ChatSpeechEscapeTest
{
    private const string Typed = "[color=red]red[/color] [font size=40]big[/font] |soft|";

    [Test]
    public void SafeSpeechEscapesMarkupAndKeepsEmphasis()
    {
        var safe = ChatSystem.WgSafeSpeech(Typed);
        var parsed = FormattedMessage.FromMarkupOrThrow(safe);

        Assert.Multiple(() =>
        {
            Assert.That(safe, Does.Contain("[italic]soft[/italic]"), "Emphasis must still convert.");
            Assert.That(parsed.Nodes.Any(n => n.Name == "color"), Is.False, "Typed color markup must not become a tag.");
            Assert.That(parsed.Nodes.Any(n => n.Name == "font"), Is.False, "Typed font markup must not become a tag.");
        });
    }

    [Test]
    public void TagLookupSkipsEscapedTags()
    {
        var spoken = ChatSystem.WgSafeSpeech("I am not [/Name] or [/BubbleContent]");
        var wrapped = $"[Name]Ann[/Name] says, \"[BubbleContent]{spoken}[/BubbleContent]\"";
        var message = new ChatMessage(ChatChannel.Local, spoken, wrapped, default, null);

        Assert.Multiple(() =>
        {
            Assert.That(SharedChatSystem.GetStringInsideTag(message, "Name"), Is.EqualTo("Ann"));
            Assert.That(SharedChatSystem.GetStringInsideTag(message, "BubbleContent"), Is.EqualTo(spoken));
        });
    }

    [Test]
    [TestCase(InGameICChatType.Speak, ChatChannel.Local)]
    [TestCase(InGameICChatType.Whisper, ChatChannel.Whisper)]
    [TestCase(InGameICChatType.Emote, ChatChannel.Emotes)]
    public async Task ListenersSeeTypedMarkupAsText(InGameICChatType type, ChatChannel channel)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var player = await GenitalConsentTestHelpers.AttachToNewBody(pair);
        var chat = pair.Server.System<ChatSystem>();

        // A stray [ used to throw out of the emote path and drop the message.
        await pair.Server.WaitPost(() =>
            Assert.DoesNotThrow(() => chat.TrySendInGameICMessage(player.Body, Typed + " [", type, ChatTransmitRange.Normal)));
        await pair.RunTicksSync(10);

        await pair.Client.WaitAssertion(() =>
        {
            var history = pair.Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>().History;
            // Other lines arrive on these channels too, such as the vacuum warning a test map gives on Emotes.
            var line = history.Select(h => h.Msg).LastOrDefault(m => m.Channel == channel && m.WrappedMessage.Contains("soft"));
            Assert.That(line, Is.Not.Null, $"No {channel} line reached the client.");

            var raw = line!.WrappedMessage;
            Assert.Multiple(() =>
            {
                Assert.That(raw, Does.Not.Contain("[color=red]"), "A typed color must be taken off, not passed on as it is.");
                Assert.That(ContainsUnescaped(raw, "[wgstyle="), Is.True, "The typed color didn't reach the listener.");
                Assert.That(ContainsUnescaped(raw, "[font size=40]"), Is.False, "Typed font markup reached the listener as a tag.");
                Assert.DoesNotThrow(() => FormattedMessage.FromMarkupOrThrow(raw), "The line the listener got doesn't parse.");
                // Whispers and emotes strip typed markup, as before; speech shows it as text.
                if (type == InGameICChatType.Speak)
                    Assert.That(raw, Does.Contain(@"\[font size=40]"), "Typed markup in speech should show as text.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Whether the tag appears anywhere not escaped with a backslash.</summary>
    private static bool ContainsUnescaped(string raw, string tag)
    {
        for (var i = raw.IndexOf(tag, StringComparison.Ordinal); i >= 0; i = raw.IndexOf(tag, i + 1, StringComparison.Ordinal))
        {
            if (i == 0 || raw[i - 1] != '\\')
                return true;
        }

        return false;
    }
}
