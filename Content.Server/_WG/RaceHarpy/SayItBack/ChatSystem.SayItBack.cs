using Content.Shared._EinsteinEngines.Language;
using Content.Shared.Chat;
using Content.Shared.Database;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server.Chat.Systems;

public sealed partial class ChatSystem
{
    /// <summary>
    /// Says words again that someone else said, in the language they were said in and under the name the one who repeats
    /// them speaks with, which a voice mask changes. Chat and the bubble's header both say "repeats" beside the name, so a
    /// mask that copies the first speaker can't make it that person's line. No accent touches the words, and it isn't
    /// speech: no microphone, recorder or radio picks it up. <paramref name="first"/> is who said it first, for the admin
    /// log only, which also has the real name of the one who repeats.
    /// </summary>
    public void WgSayBack(EntityUid source, string words, LanguagePrototype language, string first)
    {
        var heard = new TransformSpeakerNameEvent(source, Name(source));
        RaiseLocalEvent(source, heard);
        var name = FormattedMessage.EscapeText(heard.VoiceName);
        var scrambled = _language.ObfuscateSpeech(words, language);

        if (TryComp<ActorComponent>(source, out var actor))
            _chatManager.EnsurePlayer(actor.PlayerSession.UserId)?.AddEntity(GetNetEntity(source));

        using var plain = WgNoStyle(source);
        var clear = Wrap(words, false);
        var foreign = Wrap(scrambled, true);
        foreach (var (session, data) in GetRecipients(source, VoiceRange))
        {
            var range = MessageRangeCheck(session, data, ChatTransmitRange.Normal);
            if (range == MessageRangeCheckResult.Disallowed || session.AttachedEntity is not { Valid: true } listener)
                continue;

            var understands = _language.CanUnderstand(listener, language.ID);
            var text = understands ? words : scrambled;
            var wrapped = understands ? clear : foreign;
            if (WgCantHear(listener, source, language))
            {
                text = ObfuscateMessageReadability(text, WgDeafReadability);
                wrapped = Wrap(text, !understands);
            }

            _chatManager.ChatMessageToOne(ChatChannel.Local, text, wrapped, data.BubbleSource ?? source,
                range == MessageRangeCheckResult.HideChat, session.Channel);
        }

        _replay.RecordServerMessage(new ChatMessage(ChatChannel.Local, words, clear, GetNetEntity(source), null));
        _adminLogger.Add(LogType.Chat, LogImpact.Low,
            $"{ToPrettyString(source):user} as {heard.VoiceName} said back what {first} said: {words}");

        string Wrap(string text, bool obfuscated)
        {
            return WrapMessage("wg-harpy-say-back-wrap", InGameICChatType.Speak, source, name, WgSafeSpeech(text), language, obfuscated);
        }
    }
}