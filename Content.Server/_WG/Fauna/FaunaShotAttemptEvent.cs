using Robust.Shared.Map;

namespace Content.Server._WG.Fauna;

/// <summary>
/// Raised on a <see cref="FaunaAbilitiesComponent"/> mob before it fires a projectile ability at a target. Set
/// <see cref="Cancelled"/> to hold the shot.
/// </summary>
[ByRefEvent]
public record struct FaunaShotAttemptEvent(EntityUid Target, MapCoordinates From, MapCoordinates To, bool Cancelled = false);
