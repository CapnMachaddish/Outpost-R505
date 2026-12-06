namespace Content.Server._WG.Voice;

/// <summary>Raised on a speaker once per spoken line, before its voice is sent. Set <see cref="Silent"/> to say it with no voice.</summary>
[ByRefEvent]
public record struct SpeechVoiceSilenceEvent
{
    public bool Silent;
}
