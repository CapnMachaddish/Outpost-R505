using Content.Server.Body.Components;
using Content.Server.Temperature.Components;

namespace Content.Server._Mono.Temperature.Systems;

/// <summary>A hug or pat shares warmth but never overheats: neither body is warmed enough to show the heat alert.</summary>
public sealed partial class ExchangeHeatOnInteractionSystem
{
    /// <summary>
    /// How far from its normal temperature to its heat-damage threshold a hug can warm a body. TemperatureSystem shows
    /// the first heat alert at 0.34.
    /// </summary>
    private const float WGHugWarmth = 0.3f;

    /// <summary>
    /// The temperature a body ends a hug at: the exchange's, but too cool for a heat alert, or no hotter than it
    /// already was if it was over that before.
    /// </summary>
    public static float WGClamp(TemperatureComponent body, float? normal, float before, float after)
    {
        var hot = body.HeatDamageThreshold;
        var ideal = normal is { } own && own > body.ColdDamageThreshold && own < hot
            ? own
            : (body.ColdDamageThreshold + hot) / 2f;
        return MathF.Min(after, MathF.Max(before, ideal + (hot - ideal) * WGHugWarmth));
    }

    private float? WGNormalTemperature(EntityUid uid)
    {
        return CompOrNull<ThermalRegulatorComponent>(uid)?.NormalBodyTemperature;
    }
}
