using Content.Server._WG.Liquids;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Components;
using Content.Server.Temperature.Components;
using Content.Server.Temperature.Systems;
using Content.Shared._WG.ArmorSpecialization;
using Content.Shared._WG.Liquids;
using Content.Shared.Atmos;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Popups;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.Moyo;

/// <summary>
/// Just add water: a splash, a spray or a shower on a Moyo's membrane waters and cools it. The water is gone from
/// whatever it came out of. Rain, seas, pools, smoke and foam don't water a Moyo.
/// </summary>
public sealed partial class WGMoyoDouseSystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _atmosphere = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private TemperatureSystem _temperature = default!;
    [Dependency] private ThirstSystem _thirst = default!;
    [Dependency] private WGCivilianSpecializationSystem _specs = default!;
    [Dependency] private WGSeaSpillSystem _sea = default!;
    [Dependency] private WolfmedBodyTemperatureSystem _bodyTemperature = default!;

    /// <summary>Under this many moles the body stands in vacuum, and water boils off before it soaks in.</summary>
    private const float VacuumMoles = 0.5f;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSurfaceTouchEvent>(OnTouch);
    }

    /// <summary>
    /// A dose of liquid lands on somebody. Smoke and foam raise no such event, and a sample of the water a body stands in
    /// is not a dose: neither is used up by touching.
    /// </summary>
    private void OnTouch(ref WGSurfaceTouchEvent args)
    {
        if (_sea.Sampling || !TryComp(args.Target, out WGMoyoDouseComponent? douse) ||
            _specs.BlocksTouch(args.Target, _proto.Index(douse.Reagent)))
            return;

        var units = args.Mixture.GetTotalPrototypeQuantity(douse.Reagent.Id).Float();
        Douse((args.Target, douse), units, args.Mixture.Temperature);
    }

    /// <summary>Pours this many units of water at this temperature over the body. Returns whether any did it good.</summary>
    public bool Douse(Entity<WGMoyoDouseComponent> ent, float units, float kelvin = Atmospherics.T20C)
    {
        if (units <= 0f || _mobState.IsDead(ent))
            return false;

        if (_atmosphere.GetContainingMixture(ent.Owner) is not { } air || air.TotalMoles < VacuumMoles)
        {
            Tell(ent, "wg-moyo-douse-vacuum");
            return false;
        }

        if (IsSealed(ent))
        {
            Tell(ent, "wg-moyo-douse-sealed");
            return false;
        }

        units = MathF.Min(units, GetRoom(ent));
        if (units <= 0f)
            return false;

        var watered = Water(ent, units);
        var cooled = Cool(ent, units, kelvin);
        if (!watered && !cooled)
            return false;

        ent.Comp.Soaked += units;
        Tell(ent, cooled ? "wg-moyo-douse-cooled" : "wg-moyo-douse-watered");
        return true;
    }

    /// <summary>How many units the membrane can take in now.</summary>
    private float GetRoom(Entity<WGMoyoDouseComponent> ent)
    {
        var now = _timing.CurTime;
        var rested = (float) (now - ent.Comp.LastSoak).TotalSeconds * ent.Comp.UnitsPerSecond;
        ent.Comp.Soaked = MathF.Max(0f, ent.Comp.Soaked - rested);
        ent.Comp.LastSoak = now;
        return ent.Comp.MostUnits - ent.Comp.Soaked;
    }

    /// <summary>Tops thirst up, to the Okay line and no further.</summary>
    private bool Water(Entity<WGMoyoDouseComponent> ent, float units)
    {
        if (!TryComp(ent, out ThirstComponent? thirst))
            return false;

        var gain = MathF.Min(units * ent.Comp.ThirstPerUnit, thirst.ThirstThresholds[ThirstThreshold.Okay] - thirst.CurrentThirst);
        if (gain <= 0f)
            return false;

        _thirst.ModifyThirst(ent, thirst, gain);
        return true;
    }

    /// <summary>Takes heat out of the skin and the core, down to the cooling line and no further.</summary>
    private bool Cool(Entity<WGMoyoDouseComponent> ent, float units, float kelvin)
    {
        if (!TryComp(ent, out TemperatureComponent? temperature) ||
            !TryComp(ent, out ThermalRegulatorComponent? regulator))
            return false;

        var normal = regulator.NormalBodyTemperature;
        var line = normal + ent.Comp.CoolAbove;
        if (kelvin >= line)
            return false;

        var cooled = false;
        var excess = (temperature.CurrentTemperature - line) * _temperature.GetHeatCapacity(ent, temperature);
        if (excess > 0f)
        {
            _temperature.ChangeHeat(ent, -MathF.Min(excess, units * ent.Comp.JoulesPerUnit), ignoreHeatResistance: true, temperature);
            cooled = true;
        }

        if (_bodyTemperature.GetCore(ent) is not { } core || core <= line || ent.Comp.CoreUnits <= 0f)
            return cooled;

        // CoolCore heads for the skin or normal, whichever is warmer, so stop it short if that is under the line.
        var target = MathF.Max(temperature.CurrentTemperature, normal);
        if (core <= target)
            return cooled;

        var share = 1f - MathF.Exp(-units / ent.Comp.CoreUnits);
        if (target < line)
            share = MathF.Min(share, (core - line) / (core - target));
        _bodyTemperature.CoolCore(ent, -MathF.Log(1f - share), 1f);
        return true;
    }

    /// <summary>A suit and a helmet that both hold pressure leave no membrane bare.</summary>
    private bool IsSealed(EntityUid uid)
    {
        return _inventory.TryGetSlotEntity(uid, "outerClothing", out var suit) && HasComp<PressureProtectionComponent>(suit) &&
               _inventory.TryGetSlotEntity(uid, "head", out var helmet) && HasComp<PressureProtectionComponent>(helmet);
    }

    private void Tell(Entity<WGMoyoDouseComponent> ent, string message)
    {
        var now = _timing.CurTime;
        if (now < ent.Comp.NextPopup)
            return;

        ent.Comp.NextPopup = now + ent.Comp.PopupDelay;
        _popup.PopupEntity(Loc.GetString(message), ent, ent, PopupType.Medium);
    }
}