using Robust.Shared.Map;

namespace Content.Server._WG.Numob;

/// <summary>
/// Raised on a patrolling mob as it picks its next patrol point, so a module can give the points, best first, such as
/// a crewman's round. With no points the mob does not patrol now. <see cref="Handled"/> tells other handlers a module
/// has answered.
/// </summary>
[ByRefEvent]
public record struct MobPatrolPointsEvent(List<EntityCoordinates> Points, bool Handled = false);

/// <summary>Raised on a mob that set out for a patrol point.</summary>
[ByRefEvent]
public record struct MobPatrolPickedEvent(EntityCoordinates Point, bool Cancelled = false);
