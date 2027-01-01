using Content.Server.GameTicking;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared._WG.Planets;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.Planets;

public sealed partial class WGPlanetWeatherSystem
{
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private SharedLightCycleSystem _lightCycles = default!;
    [Dependency] private MetaDataSystem _metadata = default!;

    /// <summary>How much of the day's light is left in the middle of a night.</summary>
    private const float NightLight = 0.12f;

    /// <summary>Keeps the nights of a planet that has no weather of its own from being pitch black.</summary>
    public void LightNights(EntityUid map)
    {
        if (!TryComp<LightCycleComponent>(map, out var cycle) || cycle.MinLightLevel == NightLight)
            return;

        cycle.MinLightLevel = NightLight;
        Dirty(map, cycle);
    }

    /// <summary>The time a map's light cycle is at, as the client lights it (Content.Client.Light.LightCycleSystem).</summary>
    public TimeSpan CycleTime(EntityUid map, LightCycleComponent cycle)
    {
        return _timing.CurTime + cycle.Offset - _ticker.RoundStartTimeSpan - _metadata.GetPauseTime(map);
    }

    /// <summary>Drives a layer's light cycle from the world's clock.</summary>
    private void SynchronizeDaylight(EntityUid map, WGPlanetWeatherComponent state,
        WGPlanetWeatherPrototype profile, EntityUid? lowerMap = null)
    {
        if (HasComp<WGOrbitLayerComponent>(map))
            return;
        var light = EnsureComp<MapLightComponent>(map);
        var cycle = EnsureComp<LightCycleComponent>(map);
        var duration = TimeSpan.FromSeconds(Math.Max(1, profile.DaySeconds));
        // Express the watch's clock (CurTime - Epoch + InitialHour) in stock lighting's offset terms.
        var offset = _ticker.RoundStartTimeSpan - state.Epoch + _metadata.GetPauseTime(map) +
            TimeSpan.FromSeconds(duration.TotalSeconds * profile.InitialHour / 24);
        var original = cycle.OriginalColor == Color.Transparent ? light.AmbientLightColor : cycle.OriginalColor;
        if (lowerMap is { } lower && TryComp<LightCycleComponent>(lower, out var lowerCycle))
            original = lowerCycle.OriginalColor;
        if (cycle.Duration != duration || cycle.InitialOffset || !cycle.Enabled ||
            cycle.OriginalColor != original || cycle.MinLightLevel != NightLight)
        {
            cycle.Duration = duration;
            cycle.InitialOffset = false;
            cycle.Enabled = true;
            cycle.OriginalColor = original;
            cycle.MinLightLevel = NightLight;
            Dirty(map, cycle);
        }
        if (cycle.Offset != offset)
            _lightCycles.SetOffset((map, cycle), offset);

        // SetOffset also updates shadow offset, but their duration must be synchronized explicitly.
        if (TryComp<SunShadowCycleComponent>(map, out var shadows) &&
            (shadows.Duration != duration || shadows.Offset != offset))
        {
            shadows.Duration = duration;
            shadows.Offset = offset;
            Dirty(map, shadows);
        }
    }
}
