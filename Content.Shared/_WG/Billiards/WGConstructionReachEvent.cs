using Content.Shared.Construction.Prototypes;
using Robust.Shared.Map;

namespace Content.Shared._WG.Billiards;

/// <summary>
/// Raised before the reach check when a structure is placed. Handlers may move <see cref="Target"/> to the tile of a
/// multi-tile footprint nearest the builder, so a wide structure is in reach from either end.
/// </summary>
[ByRefEvent]
public record struct WGConstructionReachEvent(
    ConstructionPrototype Prototype,
    EntityUid User,
    EntityCoordinates Target,
    Angle Rotation);
