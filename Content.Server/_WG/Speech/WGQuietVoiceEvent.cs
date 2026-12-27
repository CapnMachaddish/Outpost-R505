namespace Content.Server._WG.Speech;

/// <summary>Raised on someone who is about to speak aloud. Whoever sets <see cref="Quiet"/> lets the words out only as a whisper.</summary>
[ByRefEvent]
public record struct WGQuietVoiceEvent(bool Quiet = false);
