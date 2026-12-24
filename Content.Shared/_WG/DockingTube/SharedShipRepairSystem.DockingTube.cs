using Content.Shared._WG.DockingTube;
using Robust.Shared.Map;

namespace Content.Shared._Mono.ShipRepair;

public abstract partial class SharedShipRepairSystem
{
    [Dependency] private WGDockingTubeStyleSystem _wgTubeStyles = default!;

    /// <summary>Whether a tile is the floor of an extended docking tube, which a repair snapshot leaves out.</summary>
    private bool WgIsPassageFloor(Tile tile) => _wgTubeStyles.IsFloor(tile);
}
