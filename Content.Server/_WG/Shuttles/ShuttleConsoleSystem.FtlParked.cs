using Content.Server._WG.Encounters.Systems;

namespace Content.Server.Shuttles.Systems;

public sealed partial class ShuttleConsoleSystem
{
    [Dependency] private WGPlayerShipSystem _wgPlayerShips = default!;

    /// <summary>Whether a ship is docked to a station, straight on or through other docked ships.</summary>
    private bool WgParkedAtStation(EntityUid ship)
    {
        if (_wgPlayerShips.IsStation(ship))
            return false;

        var docked = new HashSet<EntityUid>();
        _shuttle.GetAllDockedShuttlesIgnoringFTLLock(ship, docked);
        foreach (var grid in docked)
        {
            if (_wgPlayerShips.IsStation(grid))
                return true;
        }

        return false;
    }
}
