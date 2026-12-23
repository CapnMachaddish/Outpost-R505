#nullable enable
using System.Linq;
using Content.Client.UserInterface.Systems.Chat;
using Content.IntegrationTests.Tests._WG.Genitals;
using Content.Server._WG.NanoChat;
using Content.Server.Chat.Managers;
using Content.Server.Chat.Systems;
using Content.Shared.Chat;
using Robust.Client.UserInterface;

namespace Content.IntegrationTests.Tests._WG.NanoChat;

/// <summary>
/// LOOC and OOC keep a player's emoji and wrap them in a font tag so they draw; local speech still loses them.
/// </summary>
[TestFixture]
[TestOf(typeof(WGEmojiFilter))]
public sealed class WGChatEmojiTest
{
    private const string Emoji = "😀";

    [Test]
    public async Task LoocAndOocKeepEmoji()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var player = await GenitalConsentTestHelpers.AttachToNewBody(pair);
        var chat = server.System<ChatSystem>();
        var chatManager = server.ResolveDependency<IChatManager>();

        await server.WaitPost(() =>
        {
            chat.TrySendInGameICMessage(player.Body, $"emojilocal {Emoji}", InGameICChatType.Speak, ChatTransmitRange.Normal,
                player: player.Session);
            chat.TrySendInGameOOCMessage(player.Body, $"emojilooc {Emoji}", InGameOOCChatType.Looc, false, player: player.Session);
            chatManager.TrySendOOCMessage(player.Session, $"emojiooc {Emoji}", OOCChatType.OOC);
        });
        await pair.RunTicksSync(15);

        await pair.Client.WaitAssertion(() =>
        {
            var history = pair.Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>().History;
            ChatMessage Received(ChatChannel channel, string tag) => history
                .Select(h => h.Msg)
                .Single(m => m.Channel == channel && m.Message.Contains(tag, StringComparison.OrdinalIgnoreCase));

            Assert.Multiple(() =>
            {
                Assert.That(Received(ChatChannel.Local, "emojilocal").Message, Does.Not.Contain(Emoji),
                    "Local speech kept an emoji.");

                foreach (var (channel, tag) in new[] { (ChatChannel.LOOC, "emojilooc"), (ChatChannel.OOC, "emojiooc") })
                {
                    var message = Received(channel, tag);
                    Assert.That(message.Message, Does.Contain(Emoji), $"{channel} lost its emoji.");
                    Assert.That(message.WrappedMessage, Does.Contain($"[font=\"Default\"]{Emoji}[/font]"),
                        $"{channel} didn't wrap its emoji in the font that draws them.");
                }
            });
        });

        await pair.CleanReturnAsync();
    }
}
