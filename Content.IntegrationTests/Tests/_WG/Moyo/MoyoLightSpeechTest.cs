#nullable enable
using System.Linq;
using System.Numerics;
using Content.Client.Chat.UI;
using Content.Client.UserInterface.Systems.Chat;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server.Chat.Systems;
using Content.Server.Station.Systems;
using Content.Shared._EinsteinEngines.Language;
using Content.Shared._EinsteinEngines.Language.Components;
using Content.Shared.Chat;
using Content.Shared.Mind;
using Content.Shared.Players;
using Content.Shared.Preferences;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using ClientChatManager = Content.Client.Chat.Managers.IChatManager;
using ClientLanguageSystem = Content.Client._EinsteinEngines.Language.Systems.LanguageSystem;
using ServerLanguageSystem = Content.Server._EinsteinEngines.Language.LanguageSystem;

namespace Content.IntegrationTests.Tests._WG.Moyo;

/// <summary>
/// Speech in light reaches the player: a Moyo spawned as a player knows it on the server and on its client, reads
/// another Moyo's light, and sees its own, by the <c>^lux</c> prefix and with the language picked. Every language
/// with a chat wrap of its own, light among them, still gets its speech bubble.
/// </summary>
[TestFixture]
public sealed class MoyoLightSpeechTest
{
    private const int MaxWaitTicks = 120;
    private static readonly ProtoId<LanguagePrototype> Light = "WGMoyoLight";

    [Test]
    public async Task PlayerSeesSpeechInLightTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var minds = entMan.System<SharedMindSystem>();
        var chatSys = entMan.System<ChatSystem>();
        var languages = entMan.System<ServerLanguageSystem>();
        var map = await WolfmedGameTest.CreateTestMap(pair);
        var session = server.PlayerMan.GetSessionById(client.Session!.UserId);
        var chat = client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>();
        var light = server.ResolveDependency<IPrototypeManager>().Index(Light);

        EntityUid player = default, other = default;
        await server.WaitPost(() =>
        {
            minds.WipeMind(session.ContentData()?.Mind);
            player = entMan.System<StationSpawningSystem>().SpawnPlayerMob(map.GridCoords, "Contractor",
                HumanoidCharacterProfile.RandomWithSpecies("WGMoyo"), station: null);
            other = entMan.SpawnAtPosition("WGMobMoyo", map.GridCoords.Offset(new Vector2(1f, 0f)));
            minds.TransferTo(minds.CreateMind(session.UserId).Owner, player);
        });
        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            Assert.That(languages.CanSpeak(player, Light), "A Moyo spawned as a player cannot speak in light.");
            Assert.That(languages.CanUnderstand(player, Light), "A Moyo spawned as a player cannot read light.");
        });

        // The language menu lists what the client's copy of the speaker holds.
        await client.WaitAssertion(() =>
        {
            var speaker = client.System<ClientLanguageSystem>().GetLocalSpeaker();
            Assert.That(speaker, Is.Not.Null, "The client has no language speaker for its Moyo.");
            Assert.That(speaker!.SpokenLanguages, Does.Contain(Light), "The language menu would not list Lux.");
        });

        // Another Moyo's light, read in clear.
        var sent = chat.History.Count;
        await server.WaitPost(() => chatSys.TrySendInGameICMessage(other, "The trench keeps its light.", InGameICChatType.Speak,
            ChatTransmitRange.Normal, languageOverride: light));
        var read = await WaitForMessage(pair, chat, sent, "trench keeps");
        Assert.That(read.Channel, Is.EqualTo(ChatChannel.Local));

        // Its own, by the prefix, typed into the client.
        sent = chat.History.Count;
        await client.WaitPost(() =>
            client.ResolveDependency<ClientChatManager>().SendMessage("^lux the tide turns", ChatSelectChannel.Local));
        var prefixed = await WaitForMessage(pair, chat, sent, "tide turns");
        Assert.That(prefixed.WrappedMessage, Does.StartWith("[italic]"), $"The prefix did not put the words in light: {prefixed.WrappedMessage}");

        // And with the language picked from the menu.
        await client.WaitPost(() => client.System<ClientLanguageSystem>().RequestSetLanguage(Light));
        await pair.RunTicksSync(10);
        await server.WaitAssertion(() =>
            Assert.That(entMan.GetComponent<LanguageSpeakerComponent>(player).CurrentLanguage, Is.EqualTo(Light.Id),
                "Picking Lux from the menu did not make it the current language."));
        sent = chat.History.Count;
        await client.WaitPost(() =>
            client.ResolveDependency<ClientChatManager>().SendMessage("the water is cold", ChatSelectChannel.Local));
        var picked = await WaitForMessage(pair, chat, sent, "water is cold");
        Assert.That(picked.WrappedMessage, Does.StartWith("[italic]"), $"The picked language did not put the words in light: {picked.WrappedMessage}");

        await server.WaitPost(() =>
        {
            entMan.DeleteEntity(player);
            entMan.DeleteEntity(other);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A language with a chat wrap of its own still gets a speech bubble. The bubble draws the wrap's BubbleContent
    /// alone, and a tag closed in there but opened outside it threw when the bubble was measured, so speech in light and
    /// in sign showed in the chat log and never over the speaker.
    /// </summary>
    [Test]
    public async Task WrappedLanguagesDrawBubblesTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var minds = entMan.System<SharedMindSystem>();
        var chatSys = entMan.System<ChatSystem>();
        var map = await WolfmedGameTest.CreateTestMap(pair);
        var session = server.PlayerMan.GetSessionById(client.Session!.UserId);
        var chat = client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>();
        var wrapped = server.ResolveDependency<IPrototypeManager>()
            .EnumeratePrototypes<LanguagePrototype>()
            .Where(language => language.SpeechOverride.MessageWrapOverrides.Count > 0)
            .OrderBy(language => language.ID)
            .ToList();
        Assert.That(wrapped.Select(language => language.ID), Does.Contain(Light.Id), "Speech in light lost its own wrap.");

        EntityUid player = default, speaker = default;
        await server.WaitPost(() =>
        {
            minds.WipeMind(session.ContentData()?.Mind);
            player = entMan.SpawnAtPosition("WGMobMoyo", map.GridCoords);
            speaker = entMan.SpawnAtPosition("WGMobMoyo", map.GridCoords.Offset(new Vector2(1f, 0f)));
            minds.TransferTo(minds.CreateMind(session.UserId).Owner, player);
        });
        await pair.RunTicksSync(10);
        var sender = entMan.GetNetEntity(speaker);

        foreach (var language in wrapped)
        {
            foreach (var (said, bubbleType) in new[]
                     {
                         (InGameICChatType.Speak, SpeechBubble.SpeechType.Say),
                         (InGameICChatType.Whisper, SpeechBubble.SpeechType.Whisper),
                     })
            {
                var before = chat.History.Count;
                await server.WaitPost(() => chatSys.TrySendInGameICMessage(speaker, "The deep remembers.", said,
                    ChatTransmitRange.Normal, languageOverride: language));
                for (var i = 0; i < MaxWaitTicks && !chat.History.Skip(before).Any(FromSpeaker); i++)
                    await pair.RunTicksSync(1);

                Assert.That(chat.History.Skip(before).Any(FromSpeaker), $"The client never saw a {said} in {language.ID}.");
                var msg = chat.History.Skip(before).First(FromSpeaker).Msg;
                await client.WaitAssertion(() =>
                {
                    // Never put in the UI tree, so there is nothing to take out of it afterwards.
                    Assert.DoesNotThrow(
                        () => SpeechBubble.CreateSpeechBubble(bubbleType, msg, client.EntMan.GetEntity(msg.SenderEntity)),
                        $"A {said} in {language.ID} has no speech bubble: {msg.WrappedMessage}");
                });
            }
        }

        await server.WaitPost(() =>
        {
            entMan.DeleteEntity(player);
            entMan.DeleteEntity(speaker);
        });
        await pair.CleanReturnAsync();

        bool FromSpeaker((Robust.Shared.Timing.GameTick Tick, ChatMessage Msg) entry) =>
            entry.Msg.SenderEntity == sender && entry.Msg.Channel is ChatChannel.Local or ChatChannel.Whisper;
    }

    /// <summary>The first message with this text among those the client took in after the first <paramref name="sent"/>.</summary>
    private static async Task<ChatMessage> WaitForMessage(TestPair pair, ChatUIController chat, int sent, string text)
    {
        bool Match((Robust.Shared.Timing.GameTick Tick, ChatMessage Msg) entry) =>
            entry.Msg.Message.Contains(text, StringComparison.OrdinalIgnoreCase);

        for (var i = 0; i < MaxWaitTicks && !chat.History.Skip(sent).Any(Match); i++)
            await pair.RunTicksSync(1);

        var arrived = chat.History.Skip(sent).ToList();
        Assert.That(arrived.Any(Match), $"The client never saw \"{text}\". It saw: " +
                                        string.Join(" | ", arrived.Select(entry => entry.Msg.WrappedMessage)));
        return arrived.First(Match).Msg;
    }
}
