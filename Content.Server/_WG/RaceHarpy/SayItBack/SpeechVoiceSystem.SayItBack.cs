using Content.Shared._EinsteinEngines.Language;
using Content.Shared._WG.Voice;
using Content.Shared.Speech;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._WG.Voice;

public sealed partial class SpeechVoiceSystem
{
    /// <summary>The voice a line being said now is heard in, with whatever a mask or a drug does to it. Null for none.</summary>
    public SpeechVoice? HeardVoice(EntityUid speaker, string message)
    {
        if (!TryComp<SpeechVoiceComponent>(speaker, out var own) || !own.Voice.Enabled)
            return null;

        var heard = VoiceFor(speaker, LineFor((speaker, FormattedMessage.EscapeText(message)))) ?? own.Voice;
        return heard.Clone();
    }

    /// <summary>
    /// Plays words from someone in another voice to everyone in earshot, for a line that isn't speech and so has no
    /// voice of its own.
    /// </summary>
    public void SayInVoice(EntityUid speaker, string message, LanguagePrototype language, SpeechVoice voice)
    {
        var silence = new SpeechVoiceSilenceEvent();
        RaiseLocalEvent(speaker, ref silence);
        if (silence.Silent)
            return;

        var scrambled = _language.ObfuscateSpeech(message, language);
        _groups.Clear();
        foreach (var session in Filter.Empty().AddInRange(_transform.GetMapCoordinates(speaker), SpeechVoice.VoiceRange).Recipients)
        {
            if (!IsDeaf(session))
                AddTo(_groups, Understands(session, language) ? message : scrambled, session);
        }

        var source = GetNetEntity(speaker);
        var sounds = CompOrNull<SpeechComponent>(speaker)?.SpeechSounds;
        foreach (var (text, filter) in _groups)
        {
            RaiseNetworkEvent(new SpeechVoiceSpokeEvent(source, text, false, voice, sounds), filter);
        }
    }
}