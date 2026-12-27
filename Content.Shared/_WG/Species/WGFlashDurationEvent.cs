namespace Content.Shared._WG.Species;

/// <summary>Raised on someone about to be blinded by a flash, for eyes that take longer to get over one.</summary>
[ByRefEvent]
public record struct WGFlashDurationEvent(TimeSpan Duration);
