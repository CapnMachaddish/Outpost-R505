#nullable enable
using System.Linq;
using Content.Client.UserInterface.Systems.Chat;
using Content.IntegrationTests.Tests._WG.Genitals;
using Content.Server.Chat.Systems;
using Content.Shared.Chat;
using Robust.Client.UserInterface;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.EmoteSpeech;

/// <summary>Quoted words in a typed emote are spoken: they reach the listener in the speech colour.</summary>
[TestFixture]
[TestOf(typeof(ChatSystem))]
public sealed class EmoteSpeechTest
{
    [Test]
    public async Task QuotedWordsAreSpoken()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var player = await GenitalConsentTestHelpers.AttachToNewBody(pair);
        var chat = pair.Server.System<ChatSystem>();

        await pair.Server.WaitPost(() =>
        {
            chat.TrySendInGameICMessage(player.Body, "leans in. \"Over here.\" [waves]", InGameICChatType.Emote,
                ChatTransmitRange.Normal, player: player.Session);
            chat.TrySendInGameICMessage(player.Body, "shrugs", InGameICChatType.Emote, ChatTransmitRange.Normal,
                player: player.Session);
        });
        await pair.RunTicksSync(15);

        await pair.Client.WaitAssertion(() =>
        {
            var emotes = pair.Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>().History
                .Select(h => h.Msg).Where(m => m.Channel == ChatChannel.Emotes).ToList();
            var spoken = emotes.FirstOrDefault(m => m.WrappedMessage.Contains("Over here"));
            var plain = emotes.FirstOrDefault(m => m.WrappedMessage.Contains("shrugs"));
            Assert.That(spoken, Is.Not.Null, "The emote with speech didn't reach the client.");
            Assert.That(plain, Is.Not.Null, "The plain emote didn't reach the client.");

            Assert.Multiple(() =>
            {
                Assert.DoesNotThrow(() => FormattedMessage.FromMarkupOrThrow(spoken!.WrappedMessage), "The line doesn't parse.");
                Assert.That(spoken!.WrappedMessage, Does.Match("\\[color=#[0-9A-Fa-f]+\\]\"Over here\\.?\"\\[/color\\]"),
                    "The quoted words should be in the speech colour, in quotes.");
                Assert.That(spoken.WrappedMessage, Does.Contain("leans in"), "The narration should stay.");
                Assert.That(spoken.WrappedMessage, Does.Not.Contain("[waves]"), "Typed markup in the narration must not be a tag.");
                Assert.That(plain!.WrappedMessage, Does.Not.Contain("[color=#"), "An emote without quotes stays as it was.");
            });
        });

        await pair.CleanReturnAsync();
    }
}
