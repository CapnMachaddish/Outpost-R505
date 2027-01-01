using Content.Shared._WG.DockingTube;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Shared._Mono.ShipRepair;

public abstract partial class SharedShipRepairSystem
{
    [Dependency] private WGDockingTubeStyleSystem _wgTubeStyles = default!;

    /// <summary>Whether a tile is the floor of an extended docking tube, which a repair snapshot leaves out.</summary>
    private bool WgIsPassageFloor(Tile tile) => _wgTubeStyles.IsFloor(tile);

    /// <summary>Whether a spot on a grid is in an extended docking tube, so that what stands there is left out too.</summary>
    private bool WgIsInPassage(EntityUid gridUid, MapGridComponent grid, EntityCoordinates spot)
    {
        return _map.TryGetTileRef(gridUid, grid, spot, out var tile) && WgIsPassageFloor(tile.Tile);
    }
}
