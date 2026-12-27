using Content.Shared._WG.EmoteSpeech;
using Content.Shared.Chat;
using Content.Shared.Database;
using Content.Shared.Radio.Components;
using Robust.Shared.Player;

namespace Content.Server.Chat.Systems;

// An action typed before speech takes the speech verb's place; see Content.Server/_WG/EmoteSpeech.
public sealed partial class ChatSystem
{
    /// <summary>The action of the message being sent right now, and who is sending it.</summary>
    private (EntityUid Source, string Verb)? _wgSpeechAction;

    /// <summary>
    /// Takes an action typed before the speech off <paramref name="message"/> and holds it for the wraps of this one
    /// message, the radio's included, until <see cref="WgEndSpeechAction"/>.
    /// </summary>
    private void WgBeginSpeechAction(EntityUid source, ref string message, bool hideLog)
    {
        _wgSpeechAction = null;

        // A radio speaker says again words whose action was already taken off; an asterisk left in them is text.
        if (HasComp<RadioSpeakerComponent>(source) || !WGSpeechAction.TrySplit(message, out var action, out var speech))
            return;

        // The action is seen rather than heard, so it is never garbled or accented; the words are.
        var typed = message.Trim();
        WgStyleFrom(source, typed, (typed.StartsWith(WGSpeechAction.Marker) ? typed.IndexOf(WGSpeechAction.Marker, 1) : typed.IndexOf(WGSpeechAction.Marker)) + 1);
        message = WGSpeechAction.Capitalize(speech);
        _wgSpeechAction = (source, $"[italic]{WgSafeSpeech(action, italic: true)}[/italic]");

        // The speech's own log line has the words only.
        if (!hideLog && HasComp<ActorComponent>(source))
            _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Speech action from {ToPrettyString(source):user}: {action}");
    }

    private void WgEndSpeechAction()
    {
        _wgSpeechAction = null;
    }

    /// <summary>The action <paramref name="source"/> typed before the message being sent, as markup for a wrap's verb.</summary>
    public string? WgSpeechActionVerb(EntityUid source)
    {
        return _wgSpeechAction is { } held && held.Source == source ? held.Verb : null;
    }

    /// <summary>
    /// A whisper's wrap has "whispers" written into it rather than a verb, so a whisper with an action swaps it for a
    /// wrap that takes the action in its place. Any other wrap is left as it is.
    /// </summary>
    private LocId WgWhisperActionWrap(LocId wrapId, InGameICChatType chatType, EntityUid source)
    {
        if (chatType != InGameICChatType.Whisper || WgSpeechActionVerb(source) == null)
            return wrapId;

        return wrapId.Id switch
        {
            "chat-manager-entity-whisper-wrap-message" => "wg-emote-speech-whisper-action-wrap",
            "chat-manager-entity-whisper-unknown-wrap-message" => "wg-emote-speech-whisper-unknown-action-wrap",
            _ => wrapId,
        };
    }

    /// <summary>
    /// An emote typed as <c>*sighs*Hey</c> with Local selected arrives as <c>sighs*Hey</c>: the words after the
    /// asterisk are put in quotes, so the emote speaks them.
    /// </summary>
    private static string WgQuoteEmoteAction(string emote)
    {
        if (emote.Contains('"') || emote.Contains('“') || !WGSpeechAction.TrySplit(emote, out var action, out var speech))
            return emote;

        return $"{action}, \"{speech}\"";
    }
}
