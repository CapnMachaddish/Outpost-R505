using Content.Client.UserInterface.Systems.Chat;
using Content.Shared._WG.ChatFormatting;
using Content.Shared._WG.EmoteSpeech;
using Content.Shared.Chat;
using Content.Shared.IdentityManagement;
using Content.Shared.Speech;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._WG.ChatInput;

/// <summary>
/// Builds a draft the way the chat log will show it once sent: the channel's own wrap, colour and font around the
/// text, with emphasis and typed colours applied only on the channels that take them.
/// </summary>
/// <remarks>
/// The server still has the last word. Word replacements, accents, languages, a voice mask and the capital letter and
/// full stop speech gets are applied there and aren't shown.
/// </remarks>
public static class WGChatPreview
{
    /// <summary>The colour speech is wrapped in before a language tints it.</summary>
    private static readonly Color SpeakColor = Color.White;

    private static readonly ProtoId<SpeechVerbPrototype> DefaultVerb = "Default";

    /// <summary>Whether the channel takes |italic|, +bold+, ^small^ and the style tags; the others show them as typed.</summary>
    public static bool TakesEmphasis(ChatSelectChannel channel)
    {
        return channel is ChatSelectChannel.Local
            or ChatSelectChannel.Whisper
            or ChatSelectChannel.Radio
            or ChatSelectChannel.CollectiveMind
            or ChatSelectChannel.Emotes
            or ChatSelectChannel.Subtle;
    }

    /// <summary>Whether the channel's wrap sets the whole message in italics, so bold in it is bold italic.</summary>
    public static bool WrapIsItalic(ChatSelectChannel channel)
    {
        return channel is ChatSelectChannel.Emotes or ChatSelectChannel.Subtle;
    }

    /// <summary>Whether a message on the channel keeps its new lines when sent.</summary>
    public static bool KeepsNewlines(ChatSelectChannel channel)
    {
        return ChatUIController.WgFoldNewlines(channel, "\n") == "\n";
    }

    /// <summary>The colour the chat log gives the channel's lines.</summary>
    public static Color ChannelColor(ChatSelectChannel channel)
    {
        return ((ChatChannel) channel).TextColor();
    }

    /// <summary>The message as markup for the chat log, built as the server builds it for the channel.</summary>
    public static string Markup(ChatSelectChannel channel, string body, IEntityManager entities, IPlayerManager player, IPrototypeManager prototypes,
        IConfigurationManager cfg)
    {
        body = ChatUIController.WgFoldNewlines(channel, body).Trim();

        var styled = TakesEmphasis(channel) ? WGChatStyle.Parse(body) : new WGStyledText(body);
        body = styled.Text;

        // The server's limits: styling can be off, and only so many letters move, counted as typed and again as sent.
        var letters = cfg.GetCVar(WGChatStyleCVars.Motion) ? cfg.GetCVar(WGChatStyleCVars.MotionLetters) : 0;
        styled = cfg.GetCVar(WGChatStyleCVars.Enabled) ? WGChatStyle.LimitMotion(styled, letters) : new WGStyledText(body);

        // An action typed before speech takes the verb's place; in an emote, the words after it are quoted.
        string? actionVerb = null;
        if (channel is ChatSelectChannel.Local or ChatSelectChannel.Radio
            && WGSpeechAction.TrySplit(body, out var action, out var speech))
        {
            // The words take their own colours, not the action's.
            styled = AfterAction(styled, body).AlignTo(speech);
            body = WGSpeechAction.Capitalize(speech);
            actionVerb = $"[italic]{WGChatEmphasis.Safe(FormattedMessage.RemoveMarkupPermissive(action), italic: true)}[/italic]";
        }
        else if (channel == ChatSelectChannel.Emotes && !body.Contains('"') && WGSpeechAction.TrySplit(body, out var emote, out var said))
        {
            var marker = ActionMarker(body);
            styled = WGStyledText.Concat(
                styled.Slice(0, marker).AlignTo(emote),
                new WGStyledText(", \""),
                AfterAction(styled, body).AlignTo(said),
                new WGStyledText("\""));
            body = styled.Text;
        }

        string message;
        if (!TakesEmphasis(channel))
        {
            message = FormattedMessage.EscapeText(body);
        }
        else
        {
            var words = styled.AlignTo(FormattedMessage.RemoveMarkupPermissive(body));
            message = channel == ChatSelectChannel.Emotes ? EmoteMarkup(words, letters) : WGChatEmphasis.Safe(WGChatStyle.LimitMotion(words, letters), WrapIsItalic(channel));
        }

        if (channel == ChatSelectChannel.OOC && player.LocalSession is { } session)
            return Loc.GetString("chat-manager-send-ooc-wrap-message", ("playerName", session.Name), ("message", message));

        if (player.LocalEntity is not { } uid || !entities.EntityExists(uid))
            return message;

        // Emotes and LOOC name the body as others see it, not the voice.
        var identity = Identity.Entity(uid, entities);
        var name = FormattedMessage.EscapeText(Identity.Name(uid, entities));

        switch (channel)
        {
            case ChatSelectChannel.Subtle:
                return Loc.GetString("wg-subtle-wrap-message", ("entityName", name), ("entity", identity), ("message", message));

            case ChatSelectChannel.Emotes:
                return Loc.GetString("chat-manager-entity-me-wrap-message", ("entityName", name), ("entity", identity), ("message", message));

            case ChatSelectChannel.LOOC:
                return Loc.GetString("chat-manager-entity-looc-wrap-message", ("entityName", name), ("message", message));

            case ChatSelectChannel.SubtleOOC:
                return Loc.GetString("wg-sooc-wrap-message", ("entityName", name), ("message", message));

            case ChatSelectChannel.Local:
            case ChatSelectChannel.Whisper:
                return Speech(channel, uid, name, message, actionVerb, entities, prototypes);

            case ChatSelectChannel.Radio when actionVerb != null:
                return $"{actionVerb}, \"{message}\"";

            default:
                return message;
        }
    }

    /// <summary>Where the asterisk that ends an action typed before speech is.</summary>
    private static int ActionMarker(string body)
    {
        var text = body.TrimStart();
        var lead = body.Length - text.Length;
        var marker = text.StartsWith(WGSpeechAction.Marker)
            ? text.IndexOf(WGSpeechAction.Marker, 1)
            : text.IndexOf(WGSpeechAction.Marker);
        return Math.Max(marker, 0) + lead;
    }

    /// <summary>The words after an action typed before speech, with their own styling.</summary>
    private static WGStyledText AfterAction(WGStyledText styled, string body)
    {
        var start = ActionMarker(body) + 1;
        return styled.Slice(start, body.Length - start);
    }

    /// <summary>
    /// An emote as the server writes it: narration and each quote styled apart, with the quotation marks plain, since
    /// the server puts them back around the spoken words. The parts share the <paramref name="letters"/> that may move.
    /// </summary>
    private static string EmoteMarkup(WGStyledText words, int letters)
    {
        var segments = WGEmoteSpeechParser.Split(words.Text);
        if (!WGEmoteSpeechParser.HasSpeech(segments))
            return WGChatEmphasis.Safe(WGChatStyle.LimitMotion(words, letters), italic: true);

        var markup = new System.Text.StringBuilder();
        foreach (var segment in segments)
        {
            var styled = WGChatStyle.LimitMotion(words.Slice(segment.Start, segment.Text.Length), ref letters);
            var part = WGChatEmphasis.Safe(styled, italic: true);
            markup.Append(segment.Spoken ? $"\"{part}\"" : part);
        }

        return markup.ToString();
    }

    private static string Speech(ChatSelectChannel channel, EntityUid uid, string name, string message, string? actionVerb, IEntityManager entities, IPrototypeManager prototypes)
    {
        var verbId = entities.TryGetComponent(uid, out SpeechComponent? speech) ? speech.SpeechVerb : DefaultVerb;
        if (!prototypes.TryIndex(verbId, out var verb))
            return message;

        if (channel == ChatSelectChannel.Whisper)
        {
            return Loc.GetString("chat-manager-entity-whisper-wrap-message",
                ("color", SpeakColor),
                ("entityName", name),
                ("fontType", verb.FontId),
                ("message", message));
        }

        if (verb.SpeechVerbStrings.Count == 0)
            return message;

        return Loc.GetString(verb.Bold ? "chat-manager-entity-say-bold-wrap-message" : "chat-manager-entity-say-wrap-message",
            ("color", SpeakColor),
            ("entityName", name),
            ("verb", actionVerb ?? Loc.GetString(verb.SpeechVerbStrings[0])),
            ("fontType", verb.FontId),
            ("fontSize", verb.FontSize),
            ("message", message));
    }
}
