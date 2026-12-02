using Content.Client.UserInterface.Systems.Chat;
using Content.Shared._WG.ChatFormatting;
using Content.Shared._WG.EmoteSpeech;
using Content.Shared.Chat;
using Content.Shared.IdentityManagement;
using Content.Shared.Speech;
using Robust.Client.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._WG.ChatInput;

/// <summary>
/// Builds a draft the way the chat log will show it once sent: the channel's own wrap, colour and font around the
/// text, with emphasis applied only on the channels that take it.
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

    /// <summary>Whether the channel turns |italic|, +bold+ and ^small^ into formatting; the others show them as typed.</summary>
    public static bool TakesEmphasis(ChatSelectChannel channel)
    {
        return channel is ChatSelectChannel.Local
            or ChatSelectChannel.Whisper
            or ChatSelectChannel.Radio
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
    public static string Markup(ChatSelectChannel channel, string body, IEntityManager entities, IPlayerManager player, IPrototypeManager prototypes)
    {
        body = ChatUIController.WgFoldNewlines(channel, body).Trim();

        // An action typed before speech takes the verb's place; in an emote, the words after it are quoted.
        string? actionVerb = null;
        if (channel is ChatSelectChannel.Local or ChatSelectChannel.Radio
            && WGSpeechAction.TrySplit(body, out var action, out var speech))
        {
            body = WGSpeechAction.Capitalize(speech);
            actionVerb = $"[italic]{WGChatEmphasis.Safe(FormattedMessage.RemoveMarkupPermissive(action), italic: true)}[/italic]";
        }
        else if (channel == ChatSelectChannel.Emotes && !body.Contains('"') && WGSpeechAction.TrySplit(body, out var emote, out var said))
        {
            body = $"{emote}, \"{said}\"";
        }

        var message = TakesEmphasis(channel)
            ? WGChatEmphasis.Safe(FormattedMessage.RemoveMarkupPermissive(body), WrapIsItalic(channel))
            : FormattedMessage.EscapeText(body);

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
