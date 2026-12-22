using System.Numerics;
using Content.Server._WG.Performance;
using Robust.Shared.Map;
using Robust.Shared.Serialization.Markdown.Mapping;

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

    /// <summary>
    /// Loads an arriving point of interest's parsed grid file onto a holding map, and nothing more:
    /// <see cref="WgSetUpArrival"/> makes it a station on a later tick.
    /// </summary>
    public bool WgLoadArrival(MapId holding, PointOfInterestPrototype proto, MappingDataNode data, out EntityUid grid)
    {
        grid = EntityUid.Invalid;
        if (!WGGridFileReader.TryLoad(_map, data, proto.GridPath.ToString(), holding, out var loaded, out _, rotation: _random.NextAngle()))
            return false;

        grid = loaded.Value.Owner;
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
