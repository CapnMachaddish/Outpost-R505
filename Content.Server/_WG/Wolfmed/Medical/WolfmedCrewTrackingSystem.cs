using Content.Server._WG.Waypoints;
using Content.Server.Medical.CrewMonitoring;
using Content.Shared._WG.Waypoints;
using Content.Shared._WG.Wolfmed.Medical;
using Content.Shared.Medical.SuitSensor;
using Content.Shared.Popups;
using Robust.Shared.Map;

namespace Content.Server._WG.Wolfmed.Medical;

/// <summary>What helps a medic reach somebody on the crew monitor: how far off they are, and a waypoint to them.</summary>
public sealed partial class WolfmedCrewTrackingSystem : EntitySystem
{
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGWaypointSystem _waypoints = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<CrewMonitoringConsoleComponent, WolfmedCrewWaypointMessage>(OnWaypoint);
    }

    /// <summary>Metres from a monitor to every sensor that sends a position on the same map.</summary>
    public Dictionary<NetEntity, float> GetDistances(EntityUid monitor, List<SuitSensorStatus> sensors)
    {
        var distances = new Dictionary<NetEntity, float>();
        var from = _transform.GetMapCoordinates(monitor);
        foreach (var sensor in sensors)
        {
            if (TryLocate(sensor, out var at) && at.MapId == from.MapId)
                distances[sensor.SuitSensorUid] = (at.Position - from.Position).Length();
        }

        return distances;
    }

    private bool TryLocate(SuitSensorStatus sensor, out MapCoordinates at)
    {
        at = MapCoordinates.Nullspace;
        if (GetCoordinates(sensor.Coordinates) is not { } coordinates || !coordinates.IsValid(EntityManager))
            return false;

        at = _transform.ToMapCoordinates(coordinates);
        return at.MapId != MapId.Nullspace;
    }

    private void OnWaypoint(Entity<CrewMonitoringConsoleComponent> ent, ref WolfmedCrewWaypointMessage args)
    {
        foreach (var sensor in ent.Comp.ConnectedSensors.Values)
        {
            if (sensor.SuitSensorUid != args.Sensor)
                continue;

            var line = TryLocate(sensor, out var at) ? Mark(ent, sensor.Name, at) : "wolfmed-crew-waypoint-lost";
            _popup.PopupEntity(Loc.GetString(line, ("name", sensor.Name)), ent, args.Actor);
            return;
        }

        _popup.PopupEntity(Loc.GetString("wolfmed-crew-waypoint-lost"), ent, args.Actor);
    }

    /// <summary>Places the waypoint, or moves the one of the same name. Returns the line to tell the user.</summary>
    private string Mark(EntityUid monitor, string name, MapCoordinates at)
    {
        if (Transform(monitor).GridUid is not { } grid)
            return "wolfmed-crew-waypoint-no-ship";

        int? known = null;
        if (TryComp<WGWaypointsComponent>(grid, out var waypoints))
        {
            var clean = WGWaypointRules.CleanName(name);
            foreach (var waypoint in waypoints.Waypoints)
            {
                if (waypoint.Name == clean)
                    known = waypoint.Id;
            }
        }

        return _waypoints.Place(grid, known, name, at) == null ? "wolfmed-crew-waypoint-full" : "wolfmed-crew-waypoint-set";
    }
}
