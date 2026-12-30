using System.Numerics;

namespace Content.Server._WG.Liquids;

/// <summary>Raised when blood gets into deep open water, at its position on the grid of that layer.</summary>
[ByRefEvent]
public readonly record struct WGSeaBloodEvent(EntityUid Grid, Vector2 Position);

/// <summary>Raised on a swimmer about to dive or surface, before the stroke and again at its end. Whoever cancels it says why.</summary>
[ByRefEvent]
public record struct WGSwimCrossAttemptEvent(bool Ascending, bool Cancelled = false);
