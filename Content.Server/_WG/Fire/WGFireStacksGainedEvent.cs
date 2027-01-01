namespace Content.Server._WG.Fire;

/// <summary>Raised on a mob that is about to catch more fire, for something in the body itself to change how much.</summary>
[ByRefEvent]
public record struct WGFireStacksGainedEvent(float Stacks);
