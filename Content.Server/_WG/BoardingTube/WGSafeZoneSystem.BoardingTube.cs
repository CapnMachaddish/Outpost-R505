using Content.Shared._WG.SafeZones;

namespace Content.Server._WG.SafeZones;

public sealed partial class WGSafeZoneSystem
{
    /// <summary>
    /// Whether a ship is about to cut into another inside a safe zone. It is judged for the attempt like for a shot, and the
    /// caller refuses it.
    /// </summary>
    public bool RefusesBoarding(EntityUid ship, EntityUid target)
    {
        if (_zones.Count == 0 || !_enabled)
            return false;

        var map = Transform(ship).MapUid;
        if ((FindZone(map, Centre(target)) ?? FindZone(map, Centre(ship))) is not { } zone)
            return false;

        Judge(zone, ship, WGSafeZoneOffence.Boarded, target);
        return true;
    }
}
