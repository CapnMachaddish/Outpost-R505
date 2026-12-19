#nullable enable
using System.Linq;
using System.Threading.Tasks;
using Content.Client.Gameplay;
using Content.Client.UserInterface.Systems.Chat;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Genitals;
using Content.Server._WG.ChatFormatting;
using Content.Server.Chat.Systems;
using Content.Server.Radio.EntitySystems;
using Content.Server.Speech.Components;
using Content.Shared._WG.ChatFormatting;
using Content.Shared.Chat;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using Content.Shared.Radio.Components;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.ChatFormatting;

/// <summary>Hands what is said to a test while it is being said, as a radio or telephone takes it.</summary>
public sealed class WGChatStyleObserver : EntitySystem
{
    public Action<EntitySpokeEvent>? Spoke;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<EntitySpokeEvent>(ev => Spoke?.Invoke(ev));
    }
}

/// <summary>Colours a player types reach listeners on their words, and nowhere staff or the game took them off.</summary>
[TestFixture]
[TestOf(typeof(ChatSystem))]
public sealed class ChatStyleTest
{
    private const string Typed = "[color=#ff0000]crimson[/color] words";

    private static ChatUIController Controller(TestPair pair)
    {
        return pair.Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>();
    }

    /// <summary>
    /// The markup of the last line on the channel that has <paramref name="word"/> in it. Other lines arrive on the same
    /// channels, such as the vacuum warning a test map gives on Emotes.
    /// </summary>
    private static async Task<string> LastLine(TestPair pair, ChatChannel channel, string word)
    {
        await pair.RunTicksSync(10);
        string? raw = null;
        await pair.Client.WaitPost(() => raw = Controller(pair).History.Select(h => h.Msg).LastOrDefault(m =>
            m.Channel == channel
            && FormattedMessage.RemoveMarkupPermissive(m.WrappedMessage).Contains(word, StringComparison.OrdinalIgnoreCase))?.WrappedMessage);
        Assert.That(raw, Is.Not.Null, $"No {channel} line with \"{word}\" reached the client.");
        Assert.DoesNotThrow(() => FormattedMessage.FromMarkupOrThrow(raw!), "The line the listener got doesn't parse.");
        return raw!;
    }

    /// <summary>The colour each letter of a word in the line was sent with, or -1 for a letter with none.</summary>
    private static int[] ColorsOf(string markup, string word)
    {
        WGCharStyle[] styles = [];
        foreach (var node in FormattedMessage.FromMarkupOrThrow(markup).Nodes)
        {
            if (node.Name == WGChatStyleWire.TagName)
                styles = node.Closing ? [] : WGChatStyleWire.Decode(node.Value.StringValue!);
            else if (node.Name == null && node.Value.StringValue!.IndexOf(word, StringComparison.OrdinalIgnoreCase) is >= 0 and var at)
                return Enumerable.Range(at, word.Length).Select(i => i < styles.Length && styles[i].HasColor ? styles[i].Color : -1).ToArray();
        }

        return [];
    }

    /// <summary>Speech, whispers and emotes reach the client with each colour on the words it was typed on.</summary>
    [Test]
    public async Task TypedColorsReachListenersOnTheirWords()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var player = await GenitalConsentTestHelpers.AttachToNewBody(pair);
        var chat = pair.Server.System<ChatSystem>();

        foreach (var (type, channel) in new[]
                 {
                     (InGameICChatType.Speak, ChatChannel.Local),
                     (InGameICChatType.Whisper, ChatChannel.Whisper),
                     (InGameICChatType.Emote, ChatChannel.Emotes),
                 })
        {
            await pair.Server.WaitPost(() => chat.TrySendInGameICMessage(player.Body, Typed, type, ChatTransmitRange.Normal));
            var raw = await LastLine(pair, channel, "crimson");
            Assert.Multiple(() =>
            {
                Assert.That(ColorsOf(raw, "crimson"), Is.EqualTo(Enumerable.Repeat(0xFF0000, 7)), $"{type}: {raw}");
                Assert.That(ColorsOf(raw, "words"), Is.EqualTo(Enumerable.Repeat(-1, 5)), $"{type}: {raw}");
            });
        }

        // Quoted words in an emote and the narration around them are styled apart.
        await pair.Server.WaitPost(() => chat.TrySendInGameICMessage(player.Body,
            "waves. \"[color=#00ff00]Hello[/color] there\" and [color=#0000ff]bows[/color]", InGameICChatType.Emote, ChatTransmitRange.Normal));
        var emote = await LastLine(pair, ChatChannel.Emotes, "bows");
        Assert.Multiple(() =>
        {
            Assert.That(ColorsOf(emote, "Hello"), Is.EqualTo(Enumerable.Repeat(0x00FF00, 5)), emote);
            Assert.That(ColorsOf(emote, "bows"), Is.EqualTo(Enumerable.Repeat(0x0000FF, 4)), emote);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A device that says a line again keeps its colours and never prints the tag.</summary>
    [Test]
    public async Task ADeviceRepeatsALineInItsColors()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var player = await GenitalConsentTestHelpers.AttachToNewBody(pair);
        var chat = pair.Server.System<ChatSystem>();

        await pair.Server.WaitPost(() =>
        {
            var device = pair.Server.EntMan.SpawnAttachedTo(null, player.Map.GridCoords);
            var message = Typed;
            using (chat.WgBeginStyle(player.Body, ref message))
            {
                Assert.That(message, Is.EqualTo("crimson words"));
                using (chat.WgRepeatStyle(device, player.Body, message))
                {
                    chat.TrySendInGameICMessage(device, message, InGameICChatType.Speak, ChatTransmitRange.Normal, nameOverride: "radio", ignoreActionBlocker: true);
                }

                Assert.That(chat.WgStyleFor(player.Body, message).Styles, Is.Not.Null, "The line it repeats keeps its colors.");
            }

            Assert.That(chat.WgStyleFor(player.Body, message).Styles, Is.Null, "Nothing is held once the message is sent.");
        });

        var raw = await LastLine(pair, ChatChannel.Local, "crimson");
        Assert.Multiple(() =>
        {
            Assert.That(raw, Does.Contain("radio"));
            Assert.That(ColorsOf(raw, "crimson"), Is.EqualTo(Enumerable.Repeat(0xFF0000, 7)), raw);
            Assert.That(raw, Does.Not.Contain("[color=#ff0000]"), "The device must not print the tag.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>What repeats an emote's quoted words takes the colours of the quote, not of the same word before it.</summary>
    [Test]
    public async Task AnEmotesQuoteIsRepeatedInItsOwnColors()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var player = await GenitalConsentTestHelpers.AttachToNewBody(pair);
        var chat = pair.Server.System<ChatSystem>();
        var observer = pair.Server.System<WGChatStyleObserver>();

        WGStyledText heard = default;
        await pair.Server.WaitPost(() =>
        {
            observer.Spoke = ev => heard = chat.WgStyleFor(ev.Source, ev.Message);
            chat.TrySendInGameICMessage(player.Body, "mouths [color=#ff0000]hello[/color] then says \"[color=#0000ff]hello[/color]\"",
                InGameICChatType.Emote, ChatTransmitRange.Normal);
            observer.Spoke = null;
        });

        Assert.That(heard.Text, Does.Contain("ello"), "The quote wasn't spoken.");
        var at = heard.Text.IndexOf("ello", StringComparison.Ordinal);
        Assert.That(heard.Styles?.Skip(at).Take(4).Select(style => style.Color), Is.EqualTo(Enumerable.Repeat(0x0000FF, 4)));

        await pair.CleanReturnAsync();
    }

    /// <summary>A player staff blocked is heard without styling until the block is lifted.</summary>
    [Test]
    public async Task ABlockedPlayersWordsArrivePlain()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var player = await GenitalConsentTestHelpers.AttachToNewBody(pair);
        var chat = pair.Server.System<ChatSystem>();
        var blocks = pair.Server.System<WGChatStyleBlockSystem>();

        async Task SetBlocked(bool blocked)
        {
            Task<bool>? task = null;
            await pair.Server.WaitPost(() => task = blocks.SetBlocked(player.Session.UserId, blocked, "test"));
            for (var i = 0; i < 300 && !task!.IsCompleted; i++)
            {
                await pair.RunTicksSync(1);
            }

            Assert.That(task!.IsCompleted, Is.True, "Saving the block took too long.");
            Assert.That(await task, Is.True, "The block wasn't saved.");
        }

        await SetBlocked(true);
        await pair.Server.WaitPost(() => chat.TrySendInGameICMessage(player.Body, Typed, InGameICChatType.Speak, ChatTransmitRange.Normal));
        var raw = await LastLine(pair, ChatChannel.Local, "rimson");
        Assert.Multiple(() =>
        {
            Assert.That(raw, Does.Contain("rimson words"));
            Assert.That(raw, Does.Not.Contain(WGChatStyleWire.TagName));
            Assert.That(raw, Does.Not.Contain("[color=#ff0000]"));
        });

        await SetBlocked(false);
        Assert.That(blocks.IsBlocked(player.Session.UserId), Is.False);
        await pair.CleanReturnAsync();
    }

    /// <summary>A voice colour fills what was typed plain, gives way to typed colours, and is hidden by a voice override.</summary>
    [Test]
    public async Task AVoiceColorShowsUntilTheVoiceIsDisguised()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var player = await GenitalConsentTestHelpers.AttachToNewBody(pair);
        var chat = pair.Server.System<ChatSystem>();
        var entMan = pair.Server.EntMan;

        async Task<string> Say(string text)
        {
            await pair.Server.WaitPost(() => chat.TrySendInGameICMessage(player.Body, text, InGameICChatType.Speak, ChatTransmitRange.Normal));
            return await LastLine(pair, ChatChannel.Local, text.Split(' ')[^1]);
        }

        await pair.Server.WaitPost(() => entMan.System<SharedHumanoidAppearanceSystem>()
            .LoadProfile(player.Body, HumanoidCharacterProfile.RandomWithSpecies("Human").WithVoiceColor("#0000ff")));
        Assert.That(entMan.HasComponent<WGVoiceColorComponent>(player.Body), Is.True, "The profile's voice color didn't reach the body.");

        var plain = await Say("hello there");
        Assert.That(ColorsOf(plain, "there"), Is.EqualTo(Enumerable.Repeat(0x0000FF, 5)), plain);

        var typed = await Say("[color=#ff0000]crimson[/color] words");
        Assert.Multiple(() =>
        {
            Assert.That(ColorsOf(typed, "crimson"), Is.EqualTo(Enumerable.Repeat(0xFF0000, 7)), "A typed color wins.");
            Assert.That(ColorsOf(typed, "words"), Is.EqualTo(Enumerable.Repeat(0x0000FF, 5)), typed);
        });

        await pair.Server.WaitPost(() =>
        {
            var voice = entMan.EnsureComponent<VoiceOverrideComponent>(player.Body);
            voice.NameOverride = "Someone Else";
        });
        var disguised = await Say("guess who");
        Assert.Multiple(() =>
        {
            Assert.That(disguised, Does.Contain("Someone Else"));
            Assert.That(disguised, Does.Not.Contain(WGChatStyleWire.TagName), "The voice color gives the speaker away.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A radio line is styled in the wrap while its plain text, which voices read, has no tags.</summary>
    [Test]
    public async Task ARadioLineKeepsItsColorsOutOfThePlainText()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var player = await GenitalConsentTestHelpers.AttachToNewBody(pair);
        var chat = pair.Server.System<ChatSystem>();
        var radio = pair.Server.System<RadioSystem>();

        await pair.Server.WaitPost(() =>
        {
            // The player hears their own channel without a headset or a telecom server.
            pair.Server.EntMan.EnsureComponent<IntrinsicRadioReceiverComponent>(player.Body);
            pair.Server.EntMan.EnsureComponent<ActiveRadioComponent>(player.Body).ReceiveAllChannels = true;
            pair.Server.EntMan.EnsureComponent<TelecomExemptComponent>(player.Body);

            var message = Typed;
            using var style = chat.WgBeginStyle(player.Body, ref message);
            radio.SendRadioMessage(player.Body, message, SharedChatSystem.CommonChannel, player.Body);
        });

        var raw = await LastLine(pair, ChatChannel.Radio, "crimson");
        Assert.That(ColorsOf(raw, "crimson"), Is.EqualTo(Enumerable.Repeat(0xFF0000, 7)), raw);

        await pair.Client.WaitAssertion(() =>
        {
            var line = Controller(pair).History.Select(h => h.Msg).Last(m => m.Channel == ChatChannel.Radio);
            Assert.That(line.Message, Is.EqualTo("crimson words"), "Voices and the broadcast tower read this text.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A radio line carries the speaker's voice colour marked as one, and nothing of a disguised voice.</summary>
    [Test]
    public async Task ARadioLineMarksTheVoiceColor()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var player = await GenitalConsentTestHelpers.AttachToNewBody(pair);
        var radio = pair.Server.System<RadioSystem>();
        var entMan = pair.Server.EntMan;

        await pair.Server.WaitPost(() =>
        {
            entMan.EnsureComponent<IntrinsicRadioReceiverComponent>(player.Body);
            entMan.EnsureComponent<ActiveRadioComponent>(player.Body).ReceiveAllChannels = true;
            entMan.EnsureComponent<TelecomExemptComponent>(player.Body);
            entMan.System<SharedHumanoidAppearanceSystem>()
                .LoadProfile(player.Body, HumanoidCharacterProfile.RandomWithSpecies("Human").WithVoiceColor("#0000ff"));
            radio.SendRadioMessage(player.Body, "crimson words", SharedChatSystem.CommonChannel, player.Body);
        });

        var raw = await LastLine(pair, ChatChannel.Radio, "crimson");
        var styles = FormattedMessage.FromMarkupOrThrow(raw).Nodes
            .Where(node => node.Name == WGChatStyleWire.TagName && !node.Closing)
            .SelectMany(node => WGChatStyleWire.Decode(node.Value.StringValue!))
            .ToArray();
        Assert.That(styles, Is.Not.Empty, raw);
        Assert.That(styles, Is.All.EqualTo(WGCharStyle.Colored(0x0000FF).WithRadioVoice()), raw);

        await pair.Server.WaitPost(() =>
        {
            entMan.EnsureComponent<VoiceOverrideComponent>(player.Body).NameOverride = "Someone Else";
            radio.SendRadioMessage(player.Body, "guess who", SharedChatSystem.CommonChannel, player.Body);
        });
        var disguised = await LastLine(pair, ChatChannel.Radio, "guess");
        Assert.That(disguised, Does.Not.Contain(WGChatStyleWire.TagName), "The voice color gives the speaker away.");

        await pair.CleanReturnAsync();
    }

    /// <summary>A message that starts with a style tag stays on its channel, while any other bracket is still OOC.</summary>
    [Test]
    public async Task AStyleTagAtTheStartIsNotOoc()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        await GenitalConsentTestHelpers.AttachToNewBody(pair);
        // Emotes are only offered in the game's own screen, which a test pair doesn't open by itself.
        await pair.Client.WaitPost(() => pair.Client.ResolveDependency<IStateManager>().RequestStateChange<GameplayState>());
        await pair.RunTicksSync(5);

        await pair.Client.WaitAssertion(() =>
        {
            var controller = Controller(pair);
            Assert.Multiple(() =>
            {
                Assert.That(Split("[color=red]hi"), Is.EqualTo((ChatSelectChannel.None, "[color=red]hi")));
                Assert.That(Split("[gradient=red,blue]hi"), Is.EqualTo((ChatSelectChannel.None, "[gradient=red,blue]hi")));
                Assert.That(Split("[color=red hi"), Is.EqualTo((ChatSelectChannel.None, "[color=red hi")), "An unfinished tag stays put too.");
                Assert.That(Split("[color=red]@waves"), Is.EqualTo((ChatSelectChannel.Emotes, "[color=red]waves")));
                Assert.That(Split("[color=red][hi"), Is.EqualTo((ChatSelectChannel.None, "[color=red][hi")));
                Assert.That(Split("[hi"), Is.EqualTo((ChatSelectChannel.OOC, "hi")), "Any other bracket is still OOC.");
            });

            (ChatSelectChannel, string) Split(string text)
            {
                var split = controller.SplitInputContents(text);
                return (split.chatChannel, split.text);
            }
        });

        await pair.CleanReturnAsync();
    }
}
