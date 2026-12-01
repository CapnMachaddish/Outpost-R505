using System.Linq;
using System.Text;
using Content.Shared._EinsteinEngines.Language;
using Content.Shared._WG.EmoteSpeech;
using Content.Shared.Chat;
using Content.Shared.Database;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server.Chat.Systems;

public sealed partial class ChatSystem
{
    /// <summary>How a listener takes in an emote's spoken words.</summary>
    private enum WgHeard : byte
    {
        Clear,
        Foreign,
        Deaf,
    }

    /// <summary>
    /// Sends a typed emote whose quoted words are spoken: narration as an emote, and the quotes through the speaker's
    /// accents and language in the speech colour, garbled for a listener who doesn't know the language and missing for
    /// one who can't hear. False when the emote has nothing quoted, or the speaker can't speak, so it goes out as usual.
    /// </summary>
    private bool WgTrySendEmoteSpeech(EntityUid source, string name, EntityUid identity, string action,
        ChatTransmitRange range, NetUserId? author, LanguagePrototype language, bool hideLog)
    {
        action = WgQuoteEmoteAction(action);
        var segments = WGEmoteSpeechParser.Split(FormattedMessage.RemoveMarkupPermissive(action));
        if (!WGEmoteSpeechParser.HasSpeech(segments) || !_actionBlocker.CanSpeak(source))
            return false;

        // Accents apply once to what is said, as they do to speech.
        var spoken = new string[segments.Count];
        var foreign = new string[segments.Count];
        for (var i = 0; i < segments.Count; i++)
        {
            if (!segments[i].Spoken)
                continue;

            spoken[i] = TransformSpeech(source, segments[i].Text, language);
            foreign[i] = _language.ObfuscateSpeech(spoken[i], language);
        }

        var wraps = new Dictionary<WgHeard, string>();
        string Wrap(WgHeard heard)
        {
            if (wraps.TryGetValue(heard, out var cached))
                return cached;

            var built = Loc.GetString("chat-manager-entity-me-wrap-message",
                ("entityName", name),
                ("entity", identity),
                ("message", WgEmoteText(segments, spoken, foreign, heard, language)));
            wraps[heard] = built;
            return built;
        }

        var plain = FormattedMessage.RemoveMarkupPermissive(Wrap(WgHeard.Clear));
        foreach (var (session, data) in GetRecipients(source, VoiceRange))
        {
            var entRange = MessageRangeCheck(session, data, range);
            if (entRange == MessageRangeCheckResult.Disallowed || session.AttachedEntity is not { Valid: true } listener)
                continue;

            var heard = WgCantHear(listener, source, language) ? WgHeard.Deaf
                : _language.CanUnderstand(listener, language.ID) ? WgHeard.Clear
                : WgHeard.Foreign;
            _chatManager.ChatMessageToOne(ChatChannel.Emotes, plain, Wrap(heard), data.BubbleSource ?? source,
                entRange == MessageRangeCheckResult.HideChat, session.Channel, author: author);
        }

        _replay.RecordServerMessage(new ChatMessage(ChatChannel.Emotes, plain, Wrap(WgHeard.Clear), GetNetEntity(source), null,
            MessageRangeHideChatForReplay(range)));

        // Voice blips, triggers and recorders hear the words as speech.
        var said = string.Join(" ", spoken.Where(s => !string.IsNullOrWhiteSpace(s)));
        RaiseLocalEvent(source, new EntitySpokeEvent(source, said, null, false, language), true);

        if (!hideLog)
            _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Emote with speech from {ToPrettyString(source):user} as {name}: {action}");

        return true;
    }

    /// <summary>The emote as one listener takes it in: narration as written, quotes in the speech colour.</summary>
    private string WgEmoteText(List<WGEmoteSegment> segments, string[] spoken, string[] foreign, WgHeard heard,
        LanguagePrototype language)
    {
        var color = DefaultSpeakColor;
        if (language.SpeechOverride.Color is { } colorOverride)
            color = Color.InterpolateBetween(color, colorOverride, colorOverride.A);

        var text = new StringBuilder();
        for (var i = 0; i < segments.Count; i++)
        {
            if (!segments[i].Spoken)
            {
                text.Append(WgSafeSpeech(segments[i].Text, italic: true));
                continue;
            }

            if (heard == WgHeard.Deaf)
            {
                text.Append(Loc.GetString("wg-emote-speech-unheard"));
                continue;
            }

            var words = heard == WgHeard.Clear ? spoken[i] : foreign[i];
            text.Append($"[color={color.ToHex()}]\"{WgSafeSpeech(words, italic: true)}\"[/color]");
        }

        return text.ToString();
    }
}
