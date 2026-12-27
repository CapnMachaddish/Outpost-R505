using System.Linq;
using System.Text;
using Content.Shared._EinsteinEngines.Language;
using Content.Shared._WG.ChatFormatting;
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
        action = FormattedMessage.RemoveMarkupPermissive(action);
        var segments = WGEmoteSpeechParser.Split(action);
        if (!WGEmoteSpeechParser.HasSpeech(segments) || !_actionBlocker.CanSpeak(source))
            return false;

        // The colours typed over each part; the parts are the action in order, without its quotation marks.
        var styled = new WGStyledText[segments.Count];
        var typed = WgStyleFor(source, action);
        for (var i = 0; i < segments.Count; i++)
        {
            styled[i] = typed.Slice(segments[i].Start, segments[i].Text.Length);
        }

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
                ("message", WgEmoteText(segments, styled, spoken, foreign, heard, language)));
            wraps[heard] = built;
            return built;
        }

        var plain = FormattedMessage.RemoveMarkupPermissive(Wrap(WgHeard.Clear));
        // An emote under another name or voice, a disguise or a caller's own, gets no headshot.
        var ownName = name == FormattedMessage.EscapeText(Name(source)) && WgOwnVoice(source);
        var quiet = WgVoiceIsQuiet(source, language);
        foreach (var (session, data) in GetRecipients(source, VoiceRange))
        {
            var entRange = MessageRangeCheck(session, data, range);
            if (entRange == MessageRangeCheckResult.Disallowed || session.AttachedEntity is not { Valid: true } listener)
                continue;

            var tooFar = quiet && !data.Observer && data.Range > WhisperClearRange;
            var heard = tooFar || WgCantHear(listener, source, language) ? WgHeard.Deaf
                : _language.CanUnderstand(listener, language.ID) ? WgHeard.Clear
                : WgHeard.Foreign;
            var hidden = entRange == MessageRangeCheckResult.HideChat;
            _chatManager.ChatMessageToOne(ChatChannel.Emotes, plain, Wrap(heard), data.BubbleSource ?? source,
                hidden, session.Channel, author: author,
                wgPortrait: ownName && !hidden ? WgPortrait(source, listener, session, data) : null);
        }

        _replay.RecordServerMessage(new ChatMessage(ChatChannel.Emotes, plain, Wrap(WgHeard.Clear), GetNetEntity(source), null,
            MessageRangeHideChatForReplay(range)));

        // Voice blips, triggers and recorders hear the words as speech.
        var said = string.Join(" ", spoken.Where(s => !string.IsNullOrWhiteSpace(s)));
        // A radio or telephone that repeats them takes the colours of the quotes, not of the narration.
        using (WgHoldStyle(source, WgSpokenStyle(styled, spoken)))
        {
            RaiseLocalEvent(source, new EntitySpokeEvent(source, said, null, quiet, language), true);
        }

        if (!hideLog)
            _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Emote with speech from {ToPrettyString(source):user} as {name}: {action}");

        return true;
    }

    /// <summary>The spoken parts of an emote joined as they are said, each in the colours typed over it.</summary>
    private static WGStyledText WgSpokenStyle(WGStyledText[] styled, string[] spoken)
    {
        var parts = new List<WGStyledText>();
        for (var i = 0; i < spoken.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(spoken[i]))
                continue;

            if (parts.Count > 0)
                parts.Add(new WGStyledText(" "));

            parts.Add(styled[i].AlignTo(spoken[i]));
        }

        return WGStyledText.Concat(parts.ToArray());
    }

    /// <summary>The emote as one listener takes it in: narration as written, quotes in the speech colour where the player gave none.</summary>
    private string WgEmoteText(List<WGEmoteSegment> segments, WGStyledText[] styled, string[] spoken, string[] foreign, WgHeard heard,
        LanguagePrototype language)
    {
        var color = DefaultSpeakColor;
        if (language.SpeechOverride.Color is { } colorOverride)
            color = Color.InterpolateBetween(color, colorOverride, colorOverride.A);

        // The parts share one motion limit, as one message.
        var budget = WgMotionBudget();
        var text = new StringBuilder();
        for (var i = 0; i < segments.Count; i++)
        {
            if (!segments[i].Spoken)
            {
                text.Append(WGChatEmphasis.Safe(WGChatStyle.LimitMotion(styled[i], ref budget), italic: true));
                continue;
            }

            if (heard == WgHeard.Deaf)
            {
                text.Append(Loc.GetString("wg-emote-speech-unheard"));
                continue;
            }

            var words = heard == WgHeard.Clear ? spoken[i] : foreign[i];
            text.Append($"[color={color.ToHex()}]\"{WGChatEmphasis.Safe(WGChatStyle.LimitMotion(styled[i].AlignTo(words), ref budget), italic: true)}\"[/color]");
        }

        return text.ToString();
    }
}
