using System.Numerics;
using Robust.Shared.Map;

namespace Content.Server._NF.GameRule;

public sealed partial class PointOfInterestSystem
{
    /// <summary>
    /// Sets up a point of interest as a station on a holding map and picks where in the sector it goes, clear of the
    /// stations placed so far.
    /// </summary>
    public bool WgSpawnArrival(MapId holding, PointOfInterestPrototype proto, out EntityUid grid, out Vector2 destination)
    {
        grid = EntityUid.Invalid;
        destination = WgArrivalSpot(proto);

        if (!TrySpawnPoiGrid(holding, proto, Vector2.Zero, out var spawned) || spawned is not { Valid: true } uid)
            return false;

        grid = uid;
        AddStationCoordsToSet(destination);
        return true;
    }


    /// <summary>Sets a loaded arrival up as its station and picks where in the sector it goes.</summary>
    public Vector2 WgSetUpArrival(EntityUid grid, PointOfInterestPrototype proto)
    {
        var destination = WgArrivalSpot(proto);
        WgSetUpPoiGrid(grid, proto);
        AddStationCoordsToSet(destination);
        return destination;
    }

    private Vector2 WgArrivalSpot(PointOfInterestPrototype proto)
    {
        var offset = GetRandomPOICoord(proto.MinimumDistance, proto.MaximumDistance);
        return new Vector2(offset.X + proto.PositionX, offset.Y + proto.PositionY);
    }
}
