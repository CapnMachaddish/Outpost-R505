namespace Content.Server._WG.Fire;

/// <summary>Raised each second on a mob that burns, with the weight of its fire, before fire protection.</summary>
[ByRefEvent]
public record struct WGFireDamageEvent(float Weight);
