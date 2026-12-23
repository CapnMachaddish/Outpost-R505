using Content.Server._WG.Wolfmed.Life;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Components;
using Content.Server.Temperature.Components;
using Content.Server.Temperature.Systems;
using Content.Shared._WG.Moyo;
using Content.Shared._WG.Wolfmed.Body;
using Content.Shared._WG.Wolfmed.Compat;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Popups;
using Content.Shared.Temperature;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.Moyo;

/// <summary>
/// A fitted vent breathes systemic Radiation out of its body, the full rate healthy, less impaired, nothing failed,
/// and past the exhaust line sheds the body's heat into the air on its tile. In vacuum there is no air to shed into
/// and the vent keeps quiet: the sealed membrane radiates the body's heat there (WGSealedMembraneSystem).
/// </summary>
// Wolfmed clears Poison through the liver and nothing clears Radiation; the vent is the Moyo's answer, and it works
// in any body with a vent organ slot, which only the Moyo torso declares. The purge it grants is WGMoyoPurgeSystem.
public sealed partial class WGMoyoVentSystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _atmosphere = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private TemperatureSystem _temperature = default!;
    [Dependency] private ThirstSystem _thirst = default!;
    [Dependency] private WolfmedBodyTemperatureSystem _bodyTemperature = default!;
    [Dependency] private WolfmedDamageableSystem _damageable = default!;
    [Dependency] private WolfmedRadiationSystem _radiation = default!;

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    /// <summary>Under this many moles the tile is vacuum: no air to shed heat into, so the vent keeps quiet.</summary>
    private const float VacuumMoles = 0.5f;

    /// <summary>Kelvin under the exhaust line the body has to fall for the spell to end and the next to be announced.</summary>
    private const float ExhaustHysteresis = 0.5f;

    /// <summary>Share of the heat that has to get through what covers the back for the exhaust to count as open.</summary>
    private const float OpenShare = 0.5f;

    private TimeSpan _next;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _next)
            return;

        _next = _timing.CurTime + Interval;
        var seconds = (float) Interval.TotalSeconds;

        var query = EntityQueryEnumerator<WGMoyoVentComponent, OrganComponent, WolfmedOrganComponent>();
        while (query.MoveNext(out _, out var vent, out var organ, out var health))
        {
            vent.Spent = 0f;
            if (organ.Body is not { } body || !organ.Enabled || _mobState.IsDead(body))
                continue;

            var factor = Factor(vent, health);
            Clear(body, vent, factor, seconds);
            Exhaust(body, vent, factor, seconds);
        }
    }

    /// <summary>The share of its rates a vent works at: less impaired, nothing failed.</summary>
    private static float Factor(WGMoyoVentComponent vent, WolfmedOrganComponent health) => health.Band switch
    {
        WolfmedOrganBand.Failed => 0f,
        WolfmedOrganBand.Impaired => vent.ImpairedFactor,
        _ => 1f,
    };

    /// <summary>The body's vent and the share of its rates it works at, or null with no working vent.</summary>
    public (WGMoyoVentComponent Vent, float Factor)? GetVent(EntityUid body)
    {
        foreach (var (uid, organ) in _body.GetBodyOrgans(body))
        {
            if (organ.Enabled && TryComp(uid, out WGMoyoVentComponent? vent) &&
                TryComp(uid, out WolfmedOrganComponent? health) && Factor(vent, health) is > 0f and var factor)
                return (vent, factor);
        }

        return null;
    }

    private void Clear(EntityUid body, WGMoyoVentComponent vent, float factor, float seconds)
    {
        var amount = MathF.Min(_radiation.GetRadiation(body), vent.RadiationPerSecond * factor * seconds);
        if (amount < 0.01f)
            return;

        _damageable.ChangeDamage(body,
            new DamageSpecifier { DamageDict = { [WolfmedRadiationSystem.Radiation] = FixedPoint2.New(-amount) } },
            ignoreResistances: true,
            interruptsDoAfters: false);
    }

    /// <summary>
    /// The exhaust. Over the line the vent sheds the skin's heat into the air on the body's tile and pulls an overheated
    /// core down with it, and the air warms by what the body gave up. Whatever covers the back takes its share first, as
    /// it does of the skin's own exchange, so a hardsuit holds the heat in; air as hot as the body takes none. In vacuum
    /// there is no air to warm and the vent does nothing: the sealed membrane radiates the body's heat there on its own.
    /// </summary>
    private void Exhaust(EntityUid body, WGMoyoVentComponent vent, float factor, float seconds)
    {
        if (factor <= 0f || !TryComp(body, out TemperatureComponent? temperature) ||
            !TryComp(body, out ThermalRegulatorComponent? regulator))
        {
            vent.Exhausting = false;
            return;
        }

        var line = regulator.NormalBodyTemperature + vent.ExhaustAbove;
        var surface = temperature.CurrentTemperature;
        var core = _bodyTemperature.GetCore(body) ?? surface;
        var hottest = MathF.Max(surface, core);
        if (hottest <= line)
        {
            if (hottest < line - ExhaustHysteresis)
                vent.Exhausting = false;
            return;
        }

        // Nothing to shed into: out here the membrane radiates the heat, and the vent has nothing to say.
        var air = _atmosphere.GetContainingMixture(body, excite: true);
        if (air == null || air.TotalMoles < VacuumMoles)
        {
            vent.Exhausting = false;
            return;
        }

        // What covers the back takes its share, read off the same event the skin's exchange goes through.
        var probe = new ModifyChangedTemperatureEvent(-1f);
        RaiseLocalEvent(body, probe);
        var share = Math.Clamp(-probe.TemperatureDelta, 0f, 1f);
        var open = air.Temperature < surface;
        var through = share * factor;

        // The heat leaves as steam: a Parched body has little to make it with.
        ThirstComponent? thirst = null;
        var watered = !TryComp(body, out thirst) || thirst.CurrentThirst > thirst.ThirstThresholds[ThirstThreshold.Parched];
        if (!watered)
            through *= vent.ParchedFactor;
        if (!vent.Exhausting)
        {
            vent.Exhausting = true;
            Announce(body, open && through >= OpenShare);
        }

        if (!open || through <= 0f)
            return;

        var bodyCapacity = _temperature.GetHeatCapacity(body, temperature);
        var shed = 0f;
        if (surface > line)
        {
            // Never under the line in one step, and never past the point where the air is as warm as the skin.
            var airCapacity = _atmosphere.GetHeatCapacity(air, true);
            var most = MathF.Min((surface - line) * bodyCapacity,
                (surface - air.Temperature) * airCapacity * bodyCapacity / (airCapacity + bodyCapacity));
            shed = MathF.Min(vent.ExhaustWatts * seconds * through, most);
            if (shed > 0f)
            {
                _temperature.ChangeHeat(body, -shed, ignoreHeatResistance: true, temperature);
                if (watered && thirst != null)
                {
                    vent.Spent = shed / 1000f * vent.ThirstPerKilojoule;
                    _thirst.ModifyThirst(body, thirst, -vent.Spent);
                }
            }
        }

        // The core's excess is Wolfmed's bookkeeping, not joules in the body; the air gets what the body would have
        // held at that temperature, so a Moyo cooling off after a suit warms the room for as long as that takes.
        if (core > line)
        {
            _bodyTemperature.CoolCore(body, seconds * through, vent.CoreExhaustSeconds);
            var after = _bodyTemperature.GetCore(body) ?? core;
            shed += MathF.Max(0f, core - after) * bodyCapacity;
        }

        if (shed > 0f)
            _atmosphere.AddHeat(air, shed);
    }

    private void Announce(EntityUid body, bool open)
    {
        if (!open)
        {
            _popup.PopupEntity(Loc.GetString("wg-moyo-vent-exhaust-blocked"), body, body, PopupType.SmallCaution);
            return;
        }

        _popup.PopupEntity(Loc.GetString("wg-moyo-vent-exhaust-open"), body, body);
        _popup.PopupEntity(
            Loc.GetString("wg-moyo-vent-exhaust-open-others", ("target", Identity.Entity(body, EntityManager))),
            body, Filter.PvsExcept(body), true);
    }
}
