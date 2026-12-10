using System.Numerics;

namespace Content.Server._WG.Billiards;

/// <summary>
/// Raised when a grid is jolted by a ship impact, with the world velocity loose things on it are thrown at. Lets
/// anchored furniture with loose parts, such as billiards tables, react the way thrown items do.
/// </summary>
[ByRefEvent]
public readonly record struct WGGridJoltEvent(EntityUid Grid, Vector2 Velocity);
