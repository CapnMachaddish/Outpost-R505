using Content.Server._WG.Wolfmed.Life;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Components;
using Content.Server.Temperature.Components;
using Content.Server.Temperature.Systems;
using Content.Shared._WG.Moyo;
using Content.Shared._WG.Wolfmed.Body;
using Content.Shared.Alert;
using Content.Shared.Atmos;
using Content.Shared.Body.Systems;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Popups;
using Content.Shared.Temperature;
using Robust.Shared.Timing;

namespace Content.Server._WG.Moyo;

/// <summary>
/// The sealed membrane: under low felt pressure a Moyo firms up and spends water in place of heat, and freezes only
/// once it is Parched. The macrochondria holds the seal: impaired, it doubles the water cost; failed or missing, the
/// membrane stays open and the body freezes like anyone else's. While the seal holds, the membrane also radiates
/// whatever heat the body has over its normal temperature into the void, so the void never overheats a Moyo.
/// </summary>
// Space is a 2.7 K sink that drains a bare body in seconds, so the seal scales the heat exchanged with the
// surroundings (ModifyChangedTemperatureEvent carries joules) rather than the body's own heat. Metabolic heat
// bypasses that event, so the regulator keeps working underneath. Felt pressure follows BarotraumaSystem: a suit
// that holds pressure keeps the membrane open, and a Moyo in a hardsuit loses no water.
public sealed partial class WGSealedMembraneSystem : EntitySystem
{
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private TemperatureSystem _temperature = default!;
    [Dependency] private ThirstSystem _thirst = default!;
    [Dependency] private WolfmedBodyTemperatureSystem _bodyTemperature = default!;

    /// <summary>The atmosphere reports once a second; a seal with no reading for this long is opened.</summary>
    private static readonly TimeSpan StaleAfter = TimeSpan.FromSeconds(3);

    public override void Initialize()
    {
        base.Initialize();
        // Before TemperatureSystem's handler of the same event, so this second's exchange runs against this second's seal.
        SubscribeLocalEvent<WGSealedMembraneComponent, AtmosExposedUpdateEvent>(OnAtmosExposed,
            before: new[] { typeof(TemperatureSystem) });
        SubscribeLocalEvent<WGSealedMembraneComponent, ModifyChangedTemperatureEvent>(OnModifyChangedTemperature);
        SubscribeLocalEvent<WGSealedMembraneComponent, EntityUnpausedEvent>(OnUnpaused);
        SubscribeLocalEvent<WGSealedMembraneComponent, ComponentShutdown>(OnShutdown);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGSealedMembraneComponent>();
        while (query.MoveNext(out var uid, out var membrane))
        {
            if (membrane.Sealed && now - membrane.LastExposed > StaleAfter)
                Open((uid, membrane));
        }
    }

    private void OnAtmosExposed(Entity<WGSealedMembraneComponent> ent, ref AtmosExposedUpdateEvent args)
    {
        ent.Comp.LastExposed = _timing.CurTime;

        // Nullspace has no cold to seal against; TemperatureSystem skips it too.
        if (args.Transform.MapUid == null || !CanSeal(ent, args.GasMixture.Pressure) ||
            !TryComp(ent, out ThirstComponent? thirst))
        {
            Open(ent);
            return;
        }

        // The exchange this reacts to runs once a second with no dt of its own; so does the water.
        var parched = thirst.ThirstThresholds[ThirstThreshold.Parched];
        if (thirst.CurrentThirst > parched)
            _thirst.ModifyThirst(ent, thirst, -GetDrain(ent));

        Seal(ent, thirst.CurrentThirst > parched);
        if (thirst.CurrentThirst > parched)
            Radiate(ent);
    }

    /// <summary>Whether the membrane seals at this pressure, in what the body wears now.</summary>
    public bool CanSeal(Entity<WGSealedMembraneComponent> ent, float pressure)
    {
        return !_mobState.IsDead(ent) &&
               GetMacrochondriaBand(ent) is not (null or WolfmedOrganBand.Failed) &&
               GetFeltPressure(ent, pressure) < ent.Comp.SealPressure;
    }

    /// <summary>Thirst a second the body spends to hold the seal, in the state its macrochondria is in.</summary>
    public float GetDrain(Entity<WGSealedMembraneComponent> ent)
    {
        return GetMacrochondriaBand(ent) == WolfmedOrganBand.Impaired
            ? ent.Comp.ThirstPerSecond * ent.Comp.ImpairedMacrochondriaFactor
            : ent.Comp.ThirstPerSecond;
    }

    /// <summary>
    /// A sealed, hydrated membrane radiates the body's own surplus into the void: whatever the skin holds over the
    /// body's normal temperature leaves, up to the radiated watts a second, and an overheated core is pulled down
    /// after it. So the regulator's surplus never builds up out here, and a suit's heat brought outside is gone
    /// within half a minute. Runs once a second, with the exposure that calls it.
    /// </summary>
    private void Radiate(Entity<WGSealedMembraneComponent> ent)
    {
        if (!TryComp(ent, out TemperatureComponent? temperature) ||
            !TryComp(ent, out ThermalRegulatorComponent? regulator))
            return;

        var normal = regulator.NormalBodyTemperature;
        var excess = (temperature.CurrentTemperature - normal) * _temperature.GetHeatCapacity(ent, temperature);
        if (excess > 0f)
            _temperature.ChangeHeat(ent, -MathF.Min(excess, ent.Comp.RadiatedWatts), ignoreHeatResistance: true, temperature);

        if (_bodyTemperature.GetCore(ent) is { } core && core > normal)
            _bodyTemperature.CoolCore(ent, 1f, ent.Comp.CoreRadiateSeconds);
    }

    private void OnModifyChangedTemperature(Entity<WGSealedMembraneComponent> ent, ref ModifyChangedTemperatureEvent args)
    {
        args.TemperatureDelta *= HeatFactor(ent.Comp);
    }

    /// <summary>The share of the heat exchanged with the surroundings the membrane lets through right now: all of it while open.</summary>
    public float HeatFactor(WGSealedMembraneComponent membrane) =>
        !membrane.Sealed ? 1f : membrane.Hydrated ? membrane.SealedHeatFactor : membrane.ParchedHeatFactor;

    private void OnUnpaused(Entity<WGSealedMembraneComponent> ent, ref EntityUnpausedEvent args)
    {
        // No readings arrive while paused; shift the last one so the seal does not flap open on return.
        ent.Comp.LastExposed += args.PausedTime;
    }

    private void OnShutdown(Entity<WGSealedMembraneComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.Sealed && !TerminatingOrDeleted(ent))
            _alerts.ClearAlert(ent, ent.Comp.Alert);
    }

    /// <summary>The pressure the body feels through what it wears, as BarotraumaSystem reads it; immunity is not a suit.</summary>
    private float GetFeltPressure(EntityUid uid, float pressure)
    {
        pressure = MathF.Max(pressure, 1f);
        if (!TryComp(uid, out BarotraumaComponent? barotrauma))
            return pressure;

        var felt = (pressure + barotrauma.LowPressureModifier) * barotrauma.LowPressureMultiplier;
        return MathF.Min(felt, Atmospherics.OneAtmosphere);
    }

    /// <summary>The fitted macrochondria's band, or null when the body has none.</summary>
    private WolfmedOrganBand? GetMacrochondriaBand(EntityUid body)
    {
        foreach (var (organ, _) in _body.GetBodyOrgans(body))
        {
            if (!HasComp<WGMoyoMacrochondriaComponent>(organ))
                continue;

            return TryComp(organ, out WolfmedOrganComponent? health) ? health.Band : WolfmedOrganBand.Ok;
        }

        return null;
    }

    private void Seal(Entity<WGSealedMembraneComponent> ent, bool hydrated)
    {
        var membrane = ent.Comp;
        if (!membrane.Sealed)
            _popup.PopupEntity(Loc.GetString("wg-moyo-membrane-sealed"), ent, ent, PopupType.Medium);
        else if (membrane.Hydrated && !hydrated)
            _popup.PopupEntity(Loc.GetString("wg-moyo-membrane-parched"), ent, ent, PopupType.MediumCaution);

        if (!membrane.Sealed || membrane.Hydrated != hydrated)
            _alerts.ShowAlert(ent, membrane.Alert, (short) (hydrated ? 0 : 1));

        membrane.Sealed = true;
        membrane.Hydrated = hydrated;
    }

    private void Open(Entity<WGSealedMembraneComponent> ent)
    {
        var membrane = ent.Comp;
        if (!membrane.Sealed)
            return;

        membrane.Sealed = false;
        membrane.Hydrated = true;
        _alerts.ClearAlert(ent, membrane.Alert);
        if (!_mobState.IsDead(ent))
            _popup.PopupEntity(Loc.GetString("wg-moyo-membrane-opened"), ent, ent);
    }
}
