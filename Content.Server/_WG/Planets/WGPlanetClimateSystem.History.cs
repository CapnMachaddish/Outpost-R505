using Content.Shared._WG.Planets;
using Content.Shared.Atmos;

namespace Content.Server._WG.Planets;

public sealed partial class WGPlanetClimateSystem
{
    /// <summary>
    /// The outdoor air temperature in kelvin that a map's world has, or had, at a time in clear weather: its season and
    /// the hour, without the storms nobody recorded. For catching up ground that was out of sight. Null off a world.
    /// </summary>
    public float? GetClearTemperatureAt(EntityUid map, TimeSpan at)
    {
        return TryGetState(map, out var state, out var profile) ? GetTarget(state, profile, at, null) : null;
    }

    /// <summary>
    /// The world's base air plus its season, in kelvin, without the hour or the weather: what open water settles at,
    /// as it is too deep to follow the day. Null off a world or before the world's air is read.
    /// </summary>
    public float? GetSeasonalTemperature(EntityUid map)
    {
        if (!TryGetState(map, out var state, out var profile) || float.IsNaN(state.BaseTemperature))
            return null;
        var season = _weather.GetSeason(state, profile, _timing.CurTime);
        return MathF.Max(Atmospherics.TCMB, state.BaseTemperature + (season?.Temperature ?? 0f));
    }
}
