using Content.Shared._EinsteinEngines.Language;
using Content.Shared._WG.ChatFormatting;
using Content.Shared.Chat;
using Robust.Shared.Utility;

namespace Content.Server.Chat.Systems;

public sealed partial class ChatSystem
{
    /// <summary>
    /// Plays someone's words from a speaker as a whisper, as they were said. The speaker's own accent doesn't touch them,
    /// and it isn't speech: no microphone, recorder or radio picks it up, so a played line can't be sent on.
    /// </summary>
    public void WgPlayLine(EntityUid speaker, string name, WGStyledText words, LanguagePrototype language)
    {
        using var style = WgHoldStyle(speaker, words);
        name = FormattedMessage.EscapeText(name);
        var foreign = _language.ObfuscateSpeech(words.Text, language);
        foreach (var (session, data) in GetRecipients(speaker, WhisperMuffledRange))
        {
            if (session.AttachedEntity is not { Valid: true } listener
                || MessageRangeCheck(session, data, ChatTransmitRange.GhostRangeLimitNoAdminCheck) != MessageRangeCheckResult.Full
                || WgCantHear(listener, speaker, language)
                || WgMoyoCantSee(listener, speaker, language, data.Observer))
                continue;

            var heard = _language.CanUnderstand(listener, language.ID) ? words.Text : foreign;
            if (data.Range > WhisperClearRange)
                heard = ObfuscateMessageReadability(heard);

            var said = WgStyledSpeech(speaker, heard);
            var wrapped = data.Range <= WhisperClearRange || _examineSystem.InRangeUnOccluded(speaker, listener, WhisperMuffledRange)
                ? WrapWhisperMessage(speaker, "chat-manager-entity-whisper-wrap-message", name, said, language)
                : WrapWhisperMessage(speaker, "chat-manager-entity-whisper-unknown-wrap-message", string.Empty, said, language);
            _chatManager.ChatMessageToOne(ChatChannel.Whisper, WgUnstyled(said), wrapped, speaker, false, session.Channel);
        }
    }
}