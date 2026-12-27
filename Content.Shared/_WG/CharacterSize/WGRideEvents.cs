namespace Content.Shared._WG.CharacterSize;

/// <summary>
/// Raised on a rider, before and all through a ride, to ask what it wants of a carrier. The carrier has to be
/// <paramref name="Height"/> times as tall and <paramref name="Mass"/> times as heavy.
/// </summary>
[ByRefEvent]
public record struct WGRideSupportEvent(EntityUid Carrier, float Height, float Mass, bool Refused = false);

/// <summary>Raised on a rider whose ride ended because it or its carrier was knocked down, stunned or put out.</summary>
[ByRefEvent]
public readonly record struct WGRideFellEvent(EntityUid Carrier);
