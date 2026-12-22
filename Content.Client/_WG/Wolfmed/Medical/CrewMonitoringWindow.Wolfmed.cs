using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.Medical.SuitSensor;
using Content.Shared._WG.Wolfmed.Life;
using Robust.Client.UserInterface.Controls;
using Content.Client._WG.Wolfmed.Overlays;

namespace Content.Client.Medical.CrewMonitoring;

public sealed partial class CrewMonitoringWindow
{
    private Dictionary<NetEntity, (string Name, WolfmedReading Reading, int Trend)> _samples = new();

    /// <summary>Compare only consecutive vitals transmissions from the same wearer.</summary>
    private void UpdateWolfmedTrends(List<SuitSensorStatus> sensors)
    {
        // The same list again in another order is no new sample.
        if (ReferenceEquals(_shown?.Sensors, sensors))
            return;

        var previous = _samples;
        _samples = new(sensors.Count);
        foreach (var sensor in sensors)
        {
            if (sensor.Reading is not { } reading || _samples.ContainsKey(sensor.SuitSensorUid))
                continue;

            var trend = 0;
            if (previous.TryGetValue(sensor.SuitSensorUid, out var last) && sensor.Name == last.Name)
                trend = Score(reading).CompareTo(Score(last.Reading));

            _samples[sensor.SuitSensorUid] = (sensor.Name, reading, trend);
        }
    }

    private static int Score(WolfmedReading sample) => sample.Condition switch
    {
        WolfmedCondition.Dead => -5,
        WolfmedCondition.Dying => -4,
        WolfmedCondition.Offline or WolfmedCondition.Incapacitated => -3,
        WolfmedCondition.KnockedOut or WolfmedCondition.Rebooting => -2,
        WolfmedCondition.Downed => -1,
        _ => sample.Reserve,
    };

    private void SetWolfmedMeter(AnimatedTextureRect icon, WolfmedReading reading)
    {
        icon.DisplayRect.Texture = _entManager.System<WolfmedMeterSystem>().Meter(reading);
    }

    private static string Details(WolfmedReading reading)
    {
        var reserve = Loc.GetString("wolfmed-reserve", ("value", (int) reading.Reserve));
        var cause = reading switch
        {
            { Condition: WolfmedCondition.Rebooting } => Loc.GetString("wolfmed-monitor-restarting"),
            { Condition: WolfmedCondition.Dying, Mechanical: false } => Loc.GetString("wolfmed-monitor-arrest"),
            { Source: WolfmedCauseSource.Pump } => Loc.GetString("wolfmed-monitor-pump"),
            { Source: WolfmedCauseSource.Fluid } => Loc.GetString("wolfmed-monitor-dry"),
            { Source: WolfmedCauseSource.Power } => Loc.GetString("wolfmed-monitor-power"),
            { Cause: WolfmedCause.Trauma } => Loc.GetString("wolfmed-monitor-trauma"),
            { Cause: WolfmedCause.StructuralFailure } => Loc.GetString("wolfmed-monitor-structural"),
            { Cause: WolfmedCause.None } => null,
            _ => WolfmedVitalsText.CauseName(reading.Cause, reading.Source, reading.Mechanical),
        };
        return cause == null ? reserve : Loc.GetString("wolfmed-monitor-detail", ("reserve", reserve), ("cause", cause));
    }

    private void AddWolfmedStatus(BoxContainer container, SuitSensorStatus sensor)
    {
        if (!_samples.TryGetValue(sensor.SuitSensorUid, out var sample) || sensor.Reading == null)
            return;

        var trend = sample.Trend switch { 1 => "rising", -1 => "falling", _ => "steady" };
        var condition = sample.Reading.Condition;
        container.AddChild(new Label
        {
            Text = Loc.GetString("wolfmed-monitor", ("state", Loc.GetString($"wolfmed-monitor-{condition}")),
                ("trend", Loc.GetString($"wolfmed-monitor-{trend}"))),
            FontColorOverride = condition switch
            {
                WolfmedCondition.Dead => Color.LightGray,
                WolfmedCondition.Dying => Color.Violet,
                WolfmedCondition.Incapacitated or WolfmedCondition.Offline => Color.Salmon,
                WolfmedCondition.KnockedOut or WolfmedCondition.Rebooting => Color.LightBlue,
                WolfmedCondition.Functional => Color.LightGreen,
                _ => Color.Orange,
            },
            ToolTip = Details(sample.Reading),
            MouseFilter = MouseFilterMode.Pass,
            Margin = new Thickness(4, 0),
        });
    }
}
