using Content.Shared._EinsteinEngines.Language;

namespace Content.Server.Chat.Systems;

public sealed partial class ChatSystem
{
    /// <summary>The language of the line whose speaker is being checked. A prefix can make it another than the one selected.</summary>
    public LanguagePrototype? WgLineLanguage { get; private set; }

    /// <summary>Whether they can say a line in this language, for checks that depend on it (<see cref="WgLineLanguage"/>).</summary>
    private bool WgCanSpeak(EntityUid source, LanguagePrototype language)
    {
        WgLineLanguage = language;
        try
        {
            return _actionBlocker.CanSpeak(source);
        }
        finally
        {
            WgLineLanguage = null;
        }
    }
}