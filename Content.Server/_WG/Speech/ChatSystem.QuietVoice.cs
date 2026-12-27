using Content.Server._WG.Speech;
using Content.Shared._EinsteinEngines.Language;

namespace Content.Server.Chat.Systems;

public sealed partial class ChatSystem
{
    /// <summary>
    /// Whether the speaker itself, and not the air, only lets a spoken <paramref name="language"/> out as a whisper.
    /// Languages that need no sound, such as sign, are never quiet.
    /// </summary>
    public bool WgVoiceIsQuiet(EntityUid source, LanguagePrototype language)
    {
        if (!language.SpeechOverride.RequireSpeech)
            return false;

        var ev = new WGQuietVoiceEvent();
        RaiseLocalEvent(source, ref ev);
        return ev.Quiet;
    }
}
