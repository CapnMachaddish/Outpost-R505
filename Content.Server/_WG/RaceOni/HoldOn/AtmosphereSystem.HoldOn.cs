using Content.Server._WG.RaceOni.HoldOn;
using Content.Server.Atmos;

namespace Content.Server.Atmos.EntitySystems;

public sealed partial class AtmosphereSystem
{
    [Dependency] private WGHoldOnSystem _wgHoldOn = default!;

    /// <summary>Whether a body holds on against this tile's wind. Wind too weak to move anyone asks nothing of them.</summary>
    private bool WGHoldsOn(EntityUid uid, TileAtmosphere tile)
    {
        return WGWindCanMove(tile.PressureDifference) && _wgHoldOn.TryEndure(uid, WGShipJolt.Wind);
    }
}
