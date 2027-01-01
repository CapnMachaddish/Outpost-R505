using System.Linq;
using Content.Shared.Medical.SuitSensor;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Map;

namespace Content.Client.Medical.CrewMonitoring;

/// <summary>The crew monitor's sorting, distances and waypoint buttons.</summary>
public sealed partial class CrewMonitoringWindow
{
    private enum CrewSort
    {
        Department,
        Distance,
        Condition,
    }

    /// <summary>Raised with a sensor to mark its position on the ship's radars.</summary>
    public event Action<NetEntity>? OnWaypoint;

    /// <summary>Metres to each sensor on the monitor's map, from the server.</summary>
    public Dictionary<NetEntity, float> Distances = new();

    private CrewSort _sort;
    private (List<SuitSensorStatus> Sensors, EntityUid Monitor, EntityCoordinates? Coordinates)? _shown;

    private void InitTracking()
    {
        var select = new OptionButton { HorizontalExpand = true };
        select.AddItem(Loc.GetString("wolfmed-crew-sort-department"), (int) CrewSort.Department);
        select.AddItem(Loc.GetString("wolfmed-crew-sort-distance"), (int) CrewSort.Distance);
        select.AddItem(Loc.GetString("wolfmed-crew-sort-condition"), (int) CrewSort.Condition);
        select.OnItemSelected += args =>
        {
            select.SelectId(args.Id);
            _sort = (CrewSort) args.Id;
            if (_shown is { } shown)
                ShowSensors(shown.Sensors, shown.Monitor, shown.Coordinates);
        };

        SearchLineEdit.Parent!.AddChild(select);
        select.SetPositionInParent(SearchLineEdit.GetPositionInParent() + 1);
    }

    /// <summary>The sensors as one list in the picked order, or null to keep the departments.</summary>
    private List<SuitSensorStatus>? SortSensors(List<SuitSensorStatus> sensors) => _sort switch
    {
        CrewSort.Distance => sensors.OrderBy(sensor => Distances.GetValueOrDefault(sensor.SuitSensorUid, float.MaxValue))
            .ThenBy(sensor => sensor.Name).ToList(),
        CrewSort.Condition => sensors.OrderBy(Condition)
            .ThenBy(sensor => Distances.GetValueOrDefault(sensor.SuitSensorUid, float.MaxValue))
            .ThenBy(sensor => sensor.Name).ToList(),
        _ => null,
    };

    /// <summary>
    /// Worst lowest: the dead, the dying, then the reserve left. A sensor that only says alive counts as unhurt.
    /// </summary>
    private static float Condition(SuitSensorStatus sensor)
    {
        if (sensor.Reading is { } reading)
            return Score(reading);
        if (!sensor.IsAlive)
            return -5f;

        return sensor.DamagePercentage is { } damage ? 100f * (1f - damage) : 100f;
    }

    private void AddTracking(BoxContainer container, SuitSensorStatus sensor)
    {
        if (Distances.TryGetValue(sensor.SuitSensorUid, out var distance))
        {
            container.AddChild(new Label
            {
                Text = Loc.GetString("wolfmed-crew-distance", ("distance", (int) MathF.Round(distance))),
                Margin = new Thickness(4, 0),
            });
        }

        if (sensor.Coordinates == null)
            return;

        var waypoint = new Button
        {
            Text = Loc.GetString("wolfmed-crew-waypoint"),
            ToolTip = Loc.GetString("wolfmed-crew-waypoint-tooltip"),
            VerticalAlignment = VAlignment.Center,
        };
        waypoint.OnPressed += _ => OnWaypoint?.Invoke(sensor.SuitSensorUid);
        container.AddChild(waypoint);
    }
}
