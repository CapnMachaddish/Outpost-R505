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
            // The pooled client keeps its chat history from earlier tests, so each test matches its own words, newest first.
            var spoken = emotes.LastOrDefault(m => m.WrappedMessage.Contains("Over here"));
            var plain = emotes.LastOrDefault(m => m.WrappedMessage.Contains("shrugs"));
            Assert.That(spoken, Is.Not.Null, "The emote with speech didn't reach the client.");
            Assert.That(plain, Is.Not.Null, "The plain emote didn't reach the client.");

            Assert.Multiple(() =>
            {
                Assert.DoesNotThrow(() => FormattedMessage.FromMarkupOrThrow(spoken!.WrappedMessage), "The line doesn't parse.");
                Assert.That(spoken!.WrappedMessage, Does.Match("\\[color=#[0-9A-Fa-f]+\\]\"Over here\\.?\"\\[/color\\]"),
                    "The quoted words should be in the speech colour, in quotes.");
                Assert.That(spoken.WrappedMessage, Does.Contain("leans in"), "The narration should stay.");
                Assert.That(spoken.WrappedMessage, Does.Not.Contain("[waves]"), "Typed markup in the narration must not be a tag.");
                Assert.That(plain!.WrappedMessage[plain.WrappedMessage.IndexOf("[/bolditalic]", StringComparison.Ordinal)..], Does.Not.Contain("[color=#"),
                    "An emote without quotes colours only the name.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// An action typed before speech takes the verb's place, and is never part of what is said; an emote typed the
    /// same way speaks the words after the asterisk.
    /// </summary>
    [Test]
    public async Task AnActionBeforeSpeechTakesTheVerbsPlace()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var player = await GenitalConsentTestHelpers.AttachToNewBody(pair);
        var chat = pair.Server.System<ChatSystem>();

        await pair.Server.WaitPost(() =>
        {
            chat.TrySendInGameICMessage(player.Body, "Sighs loudly*hey so, where is everyone?", InGameICChatType.Speak,
                ChatTransmitRange.Normal, player: player.Session);
            chat.TrySendInGameICMessage(player.Body, "waves*Down here", InGameICChatType.Emote,
                ChatTransmitRange.Normal, player: player.Session);
            Assert.That(chat.WgSpeechActionVerb(player.Body), Is.Null, "The action outlived its message.");
        });
        await pair.RunTicksSync(15);

        await pair.Client.WaitAssertion(() =>
        {
            var history = pair.Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>().History
                .Select(h => h.Msg).ToList();
            // The pooled client keeps its chat history from earlier tests, so each test matches its own words, newest first.
            var said = history.LastOrDefault(m => m.Channel == ChatChannel.Local && m.WrappedMessage.Contains("everyone"));
            var waved = history.LastOrDefault(m => m.Channel == ChatChannel.Emotes && m.WrappedMessage.Contains("Down here"));
            Assert.That(said, Is.Not.Null, "The speech didn't reach the client.");
            Assert.That(waved, Is.Not.Null, "The emote didn't reach the client.");

            Assert.Multiple(() =>
            {
                Assert.DoesNotThrow(() => FormattedMessage.FromMarkupOrThrow(said!.WrappedMessage), "The line doesn't parse.");
                Assert.That(said!.WrappedMessage, Does.Contain("[italic]sighs loudly[/italic]"), "The action should stand where the verb was.");
                Assert.That(said.WrappedMessage, Does.Not.Contain("*"), "The asterisk should be gone.");
                Assert.That(said.Message, Does.StartWith("Hey so"), "Only the words are said, capitalised.");
                Assert.That(said.Message, Does.Not.Contain("sighs"));
                Assert.That(waved!.WrappedMessage, Does.Match("\\[color=#[0-9A-Fa-f]+\\]\"Down here\\.?\"\\[/color\\]"),
                    "The emote should speak the words after the asterisk.");
            });
        });

        await pair.CleanReturnAsync();
    }
}
