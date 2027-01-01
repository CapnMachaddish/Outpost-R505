using Content.Client._WG.ChatInput;
using Content.Client._WG.Subtle;
using Content.Client.UserInterface.Systems.Chat.Controls;
using Content.Client.UserInterface.Systems.Chat.Widgets;
using Content.Shared._WG.ChatLimits;
using Content.Shared.CCVar;
using Content.Shared.Chat;
using Content.Shared.Radio;
using Robust.Client.Console;
using Robust.Shared.Utility;

namespace Content.Client.UserInterface.Systems.Chat;

public sealed partial class ChatUIController
{
    /// <summary>How long after a message is sent a refusal from the server is taken to be about it, in seconds.</summary>
    private const float WgRefusalWindow = 3f;

    [Dependency] private IClientConsoleHost _wgConsole = default!;

    /// <summary>The last message sent, kept briefly so a refusal can put it back where it was typed.</summary>
    private WgSent? _wgLastSent;

    /// <summary>How many refusals the server has sent this client, for tests.</summary>
    public int WgRefusals { get; private set; }

    /// <summary>A Subtle written but not sent; the next Subtle composer starts from it, and it never goes to the chat box.</summary>
    public string WgSubtleDraft { get; set; } = string.Empty;

    /// <summary>
    /// What the composer held when it was closed without sending, with the channel it was set to. The next composer
    /// starts from it; it never goes back to the chat box.
    /// </summary>
    public WGComposerDraft? WgComposerDraft { get; set; }

    /// <summary>How many messages sent from the composer are kept.</summary>
    public const int WgComposerSentMax = 20;

    private readonly List<WGComposerSent> _wgComposerSent = new();

    /// <summary>What was sent from the composer since the game started, newest first.</summary>
    public IReadOnlyList<WGComposerSent> WgComposerSent => _wgComposerSent;

    /// <summary>Keeps a message sent from the composer; one sent again moves to the front.</summary>
    public void WgRememberComposed(WGComposerSent sent)
    {
        _wgComposerSent.Remove(sent);
        _wgComposerSent.Insert(0, sent);
        if (_wgComposerSent.Count > WgComposerSentMax)
            _wgComposerSent.RemoveAt(WgComposerSentMax);
    }

    /// <summary>The target the last subtle emote was set to, and the body it was set for.</summary>
    private (EntityUid Owner, WGSubtleChoice Choice)? _wgLastSubtle;

    /// <summary>
    /// The target the last subtle emote was sent to or set to; the next composer starts on it. It belongs to the body
    /// that picked it, so a new body or round starts over.
    /// </summary>
    public WGSubtleChoice? WgLastSubtleChoice
    {
        get => _wgLastSubtle is { } last && last.Owner == _player.LocalEntity ? last.Choice : null;
        set => _wgLastSubtle = value is { } choice && _player.LocalEntity is { } owner ? (owner, choice) : null;
    }

    /// <summary>The chat input, the text as typed, when it went, and how the composer was set if it came from there.</summary>
    private sealed record WgSent(ChatInputBox Box, string Text, TimeSpan At, WGComposeDraft? Composer);

    /// <summary>
    /// Keeps the new lines of an emote, subtle emote or LOOC, which read as paragraphs, and joins every other channel's
    /// lines with spaces, since speech and radio are one line said aloud.
    /// </summary>
    public static string WgFoldNewlines(ChatSelectChannel channel, string text)
    {
        text = text.Replace("\r", string.Empty);
        if (channel is ChatSelectChannel.Emotes or ChatSelectChannel.Subtle or ChatSelectChannel.LOOC)
            return text;

        return text.Replace('\n', ' ');
    }

    /// <summary>
    /// Why a message on <paramref name="channel"/> can't go out right now, as far as the client can tell: the body
    /// can't use the channel, or the server has it switched off. Null when nothing stops it.
    /// </summary>
    public string? WgCannotSend(ChatSelectChannel channel)
    {
        if (channel == ChatSelectChannel.Console)
            return null;

        // A ghost's Local goes to dead chat, as the server sends it.
        channel = MapLocalIfGhost(channel);
        if ((CanSendChannels & channel) == 0)
        {
            return Loc.GetString("wg-chat-refused-channel",
                ("channel", FormattedMessage.EscapeText(ChannelSelectorButton.ChannelSelectorName(channel))));
        }

        // Admins have their own switches, which the client isn't told.
        if (_admin.IsAdmin())
            return null;

        return channel switch
        {
            ChatSelectChannel.OOC when !_config.GetCVar(CCVars.OocEnabled) => Loc.GetString("chat-manager-ooc-chat-disabled-message"),
            ChatSelectChannel.LOOC or ChatSelectChannel.SubtleOOC when !_config.GetCVar(CCVars.LoocEnabled) => Loc.GetString("chat-manager-looc-chat-disabled-message"),
            _ => null,
        };
    }

    /// <summary>
    /// The last look at a message before the chat box sends it. True when it must not go out from there: a Subtle
    /// moves to the composer, where its reach is picked, and a channel that can't be used keeps the text and flashes
    /// the box. Otherwise the text is remembered for <see cref="WgOnRefused"/>.
    /// </summary>
    private bool WgHoldSend(ChatBox box, ChatSelectChannel channel, string body)
    {
        var input = box.ChatInput;
        if (channel == ChatSelectChannel.Subtle)
        {
            input.Input.Clear();
            UpdateSelectedChannel(box);
            input.WgOpenComposer(subtle: true, text: body);
            return true;
        }

        if (WgCannotSend(channel) is { } why)
        {
            box.AddLine(why, Color.Orange);
            input.WgFlashRefused();
            return true;
        }

        _wgLastSent = new WgSent(input, input.Input.Text, _timing.RealTime, null);
        return false;
    }

    /// <summary>
    /// Sends what the composer holds: on <paramref name="picked"/> unless a prefix names another channel, or as a
    /// subtle emote with the reach in <paramref name="subtle"/>. On Radio it goes to <paramref name="radio"/>, the
    /// channel picked in the composer, or the headset's main one for null. False when the client can tell it wouldn't
    /// go out, with the reason; the composer keeps the text.
    /// </summary>
    public bool WgSendComposed(ChatInputBox box, string raw, ChatSelectChannel picked, WGSubtleChoice? subtle, out string refusal,
        RadioChannelPrototype? radio = null)
    {
        refusal = string.Empty;
        var channel = ChatSelectChannel.Subtle;
        var text = raw.Trim();
        var prefixed = false;
        if (subtle == null)
        {
            (var prefixChannel, text, _, _) = SplitInputContents(raw);
            prefixed = prefixChannel != ChatSelectChannel.None;
            channel = prefixed ? prefixChannel : picked;
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            refusal = Loc.GetString("wg-chat-refused-empty");
            return false;
        }

        var limit = WGChatLimits.MaxFor(_config, channel);
        if (text.Length > limit)
        {
            refusal = Loc.GetString("chat-manager-max-message-length", ("maxMessageLength", limit));
            return false;
        }

        if (WgCannotSend(channel) is { } why)
        {
            refusal = why;
            return false;
        }

        // Radio goes through the say command, so it needs its key, as the chat box gives it.
        if (!prefixed && channel == ChatSelectChannel.Radio)
            text = ChannelSelectorButton.WgRadioPrefix(radio) + text;

        text = WgFoldNewlines(channel, text);
        _wgLastSent = new WgSent(box, raw, _timing.RealTime, new WGComposeDraft(picked, subtle, radio?.ID));
        _typingIndicator?.ClientSubmittedChatText();

        if (subtle is { Ags: true } ags)
            _wgConsole.ExecuteCommand($"ags {ags.CommandWord} \"{CommandParsing.Escape(text)}\"");
        else
            _manager.SendMessage(text, channel);

        return true;
    }

    /// <summary>
    /// The server refused a message. If one was sent a moment ago, its text goes back where it was typed, the chat box
    /// or the composer, which flashes. Whatever the player has typed since is left alone.
    /// </summary>
    public void WgOnRefused()
    {
        WgRefusals++;
        if (_wgLastSent is not { } sent)
            return;

        _wgLastSent = null;
        if (sent.Box.Disposed || _timing.RealTime - sent.At > TimeSpan.FromSeconds(WgRefusalWindow))
            return;

        if (sent.Composer is { } draft)
        {
            sent.Box.WgOpenComposer(draft.Subtle != null, sent.Text, draft, refused: true);
            return;
        }

        if (sent.Box.Input.TextLength == 0)
            sent.Box.Input.SetText(sent.Text);

        sent.Box.WgFlashRefused();
    }
}
