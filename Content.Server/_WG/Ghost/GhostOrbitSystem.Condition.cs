using Content.Server._WG.ShipCondition;

namespace Content.Server._WG.Ghost;

public sealed partial class GhostOrbitSystem
{
    [Dependency] private WGShipConditionSystem _conditions = default!;

    /// <summary>
    /// How whole a ship is, 0 to 1, or null when it isn't known. The only place the menu asks for it. The first question
    /// about a ship only has it looked at, so its bar comes with the next list.
    /// </summary>
    private float? ShipCondition(EntityUid grid) => _conditions.Ask(grid)?.Overall;
}
