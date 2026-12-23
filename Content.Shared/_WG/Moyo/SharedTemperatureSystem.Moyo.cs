using Content.Shared.Temperature.Components;

namespace Content.Shared.Temperature.Systems;

public sealed partial class SharedTemperatureSystem
{
    /// <summary>Gives a body other temperatures at which the cold slows it. The next change of its temperature applies them.</summary>
    public void WGSetThresholds(EntityUid uid, Dictionary<float, float> thresholds)
    {
        if (TryComp(uid, out TemperatureSpeedComponent? speed))
            speed.Thresholds = new Dictionary<float, float>(thresholds);
    }
}