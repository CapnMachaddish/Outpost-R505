using Content.Server._Starlight.Shadekin;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.GameTicking;
using Content.Server.Radiation.Components;
using Content.Server.Temperature.Components;
using Content.Shared._Starlight.Shadekin;
using Content.Shared._WG.BloodChemistry;
using Content.Shared._WG.PlanetCities;
using Content.Shared.Bed.Sleep;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Buckle.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Standing;
using Robust.Shared.Containers;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Server._WG.BloodChemistry;

public sealed partial class WGBloodChemistrySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private MetaDataSystem _metadata = default!;
    [Dependency] private HungerSystem _hunger = default!;
    [Dependency] private ThirstSystem _thirst = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private ShadekinSystem _shadekin = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedRoofSystem _roof = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedContainerSystem _containers = default!;

    /// <summary>The light cycle level, from its 0.12 night floor to its 1.25 clip, at or above which open ground counts as daylit.</summary>
    private const double DaylightLevel = 0.5;

    /// <summary>The brightest channel a map's own light colour must reach for its day to count; a black sky never lights anything.</summary>
    private const float DaylightColour = 0.25f;

    /// <summary>Whether a route's condition holds for a body now. A species requirement's condition is tested the same way.</summary>
    private bool Holds(EntityUid uid, BloodstreamComponent bloodstream, WGBloodRoute route)
    {
        return route switch
        {
            WGBloodRouteFed fed => TryComp(uid, out HungerComponent? hunger)
                                   && _hunger.GetHungerThreshold(hunger) >= fed.Threshold,
            WGBloodRouteHydrated hydrated => TryComp(uid, out ThirstComponent? thirst)
                                             && thirst.CurrentThirstThreshold >= hydrated.Threshold,
            WGBloodRouteDiet diet => DietTotal(uid, bloodstream, diet) >= diet.Min,
            WGBloodRouteLight light => Lit(uid, light.Min),
            WGBloodRouteDark dark => Dark(uid, dark.Max),
            WGBloodRouteTemperature temperature => TryComp(uid, out TemperatureComponent? body)
                                                   && (temperature.Min is not { } min || body.CurrentTemperature >= min)
                                                   && (temperature.Max is not { } max || body.CurrentTemperature <= max),
            // A blocking container can leave a dose under the radiation system's own cutoff; any that arrives counts.
            WGBloodRouteRadiation radiation => TryComp(uid, out RadiationReceiverComponent? receiver)
                                               && radiation.Holds(receiver.CurrentRadiation),
            WGBloodRouteSleep => HasComp<SleepingComponent>(uid),
            WGBloodRouteRest => (TryComp(uid, out BuckleComponent? buckle) && buckle.Buckled) || _standing.IsDown(uid),
            _ => false,
        };
    }

    /// <summary>
    /// Adds a holding route's blood, scaled by the regeneration factor, and spends the hunger or thirst a fed or
    /// hydrated route costs when blood was added.
    /// </summary>
    private void AddAndSpend(EntityUid uid, BloodstreamComponent bloodstream, WGBloodRoute route, float factor)
    {
        var amount = route.Amount * factor;
        if (amount <= FixedPoint2.Zero
            || !_solutions.TryGetSolution(uid, bloodstream.BloodSolutionName, out _, out var blood))
            return;

        // The volume decides the cost: adding nothing reports success, and a nearly full body takes part and reports failure.
        var before = blood.Volume;
        _bloodstream.TryModifyBloodLevel(uid, amount, bloodstream);
        if (blood.Volume <= before)
            return;

        switch (route)
        {
            case WGBloodRouteFed fed when fed.Cost > 0 && TryComp(uid, out HungerComponent? hunger):
                _hunger.ModifyHunger(uid, -fed.Cost, hunger);
                break;
            case WGBloodRouteHydrated hydrated when hydrated.Cost > 0 && TryComp(uid, out ThirstComponent? thirst):
                _thirst.ModifyThirst(uid, thirst, -hydrated.Cost);
                break;
        }
    }

    /// <summary>The total of a diet's reagents in the body's chemicals and still in its stomachs.</summary>
    private FixedPoint2 DietTotal(EntityUid uid, BloodstreamComponent bloodstream, WGBloodRouteDiet diet)
    {
        var total = FixedPoint2.Zero;
        if (_solutions.TryGetSolution(uid, bloodstream.ChemicalSolutionName, out _, out var chemicals))
        {
            foreach (var reagent in diet.Reagents)
                total += chemicals.GetTotalPrototypeQuantity(reagent.Id);
        }

        if (total >= diet.Min || !TryComp(uid, out BodyComponent? body)
            || !_body.TryGetBodyOrganEntityComps<StomachComponent>((uid, body), out var stomachs))
            return total;

        foreach (var stomach in stomachs)
        {
            if (!_solutions.TryGetSolution(stomach.Owner, StomachSystem.DefaultSolutionName, out _, out var contents))
                continue;

            foreach (var reagent in diet.Reagents)
                total += contents.GetTotalPrototypeQuantity(reagent.Id);
        }

        return total;
    }

    /// <summary>Under a daylit open sky, or with light exposure at or above the minimum.</summary>
    private bool Lit(EntityUid uid, float min)
    {
        if (Daylit(uid))
            return true;

        if (TryComp(uid, out ShadekinComponent? shadekin))
            return Band(shadekin).Lower >= min;

        return _shadekin.GetLightExposure(uid) >= min;
    }

    /// <summary>Not under a daylit open sky, and light exposure below the maximum.</summary>
    private bool Dark(EntityUid uid, float max)
    {
        if (Daylit(uid))
            return false;

        if (TryComp(uid, out ShadekinComponent? shadekin))
            return Band(shadekin).Upper <= max;

        return _shadekin.GetLightExposure(uid) < max;
    }

    /// <summary>The exposure range of a shadekin's current light state, read from its own thresholds.</summary>
    private static (float Lower, float Upper) Band(ShadekinComponent shadekin)
    {
        var lower = 0f;
        var upper = float.PositiveInfinity;
        var found = shadekin.CurrentState == ShadekinState.Dark;
        foreach (var (threshold, state) in shadekin.Thresholds)
        {
            if (found)
            {
                upper = threshold.Float();
                break;
            }

            if (state != shadekin.CurrentState)
                continue;

            lower = threshold.Float();
            found = true;
        }

        return (lower, upper);
    }

    /// <summary>
    /// Whether a body stands on the open, unroofed ground of a map whose day cycle is in its day. Point-light exposure
    /// misses daylight, which lights the whole map.
    /// </summary>
    private bool Daylit(EntityUid uid)
    {
        var xform = Transform(uid);
        if (xform.MapUid is not { } map
            || xform.GridUid is not { } grid
            || !TryComp(map, out LightCycleComponent? cycle)
            || !cycle.Enabled
            || !HasComp<MapLightComponent>(map))
            return false;

        // A vessel on the ground is roofed all over; only the ground itself and a city's level see the sky.
        if (grid != map && !HasComp<WGPlanetCityGridComponent>(grid))
            return false;

        var colour = cycle.OriginalColor;
        if (MathF.Max(colour.R, MathF.Max(colour.G, colour.B)) < DaylightColour)
            return false;

        if (_containers.IsEntityInContainer(uid))
            return false;

        if (TryComp(grid, out MapGridComponent? gridComp)
            && TryComp(grid, out RoofComponent? roof)
            && _roof.IsRooved((grid, gridComp, roof), _maps.CoordinatesToTile(grid, gridComp, xform.Coordinates)))
            return false;

        // The time the client's light cycle reads (Content.Client.Light.LightCycleSystem).
        var time = (float) (_timing.CurTime + cycle.Offset - _ticker.RoundStartTimeSpan - _metadata.GetPauseTime(map)).TotalSeconds;
        return SharedLightCycleSystem.CalculateLightLevel(cycle, time) >= DaylightLevel;
    }
}
