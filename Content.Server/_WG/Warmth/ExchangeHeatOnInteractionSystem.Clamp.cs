using Content.Server.Temperature.Components;

namespace Content.Server._Mono.Temperature.Systems;

/// <summary>A hug or pat shares warmth but never burns: neither body is warmed past its own heat-damage threshold.</summary>
public sealed partial class ExchangeHeatOnInteractionSystem
{
    /// <summary>
    /// The temperature a body ends a hug at: the exchange's, but no hotter than its heat-damage threshold, or than it
    /// already was if it was over that before.
    /// </summary>
    public static float WGClamp(TemperatureComponent body, float before, float after)
    {
        return MathF.Min(after, MathF.Max(before, body.HeatDamageThreshold));
    }
}
