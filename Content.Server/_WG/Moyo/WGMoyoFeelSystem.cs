using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.Temperature.Components;
using Content.Server.Temperature.Systems;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.Moyo;
using Content.Shared.ActionBlocker;
using Content.Shared.Atmos;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Popups;
using Content.Shared.Temperature;
using Robust.Shared.Timing;

namespace Content.Server._WG.Moyo;

/// <summary>
/// Reads a Moyo's own body for the Sense action: how long its water lasts here, how close it is to burning and how much
/// deep-blue it has. The times come from the drain and the heat the other systems work with, for what it wears and
/// where it stands. It also speaks up once each time the Moyo puts on a suit that will cook it.
/// </summary>
public sealed partial class WGMoyoFeelSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private AtmosphereSystem _atmosphere = default!;
    [Dependency] private BloodstreamSystem _blood = default!;
    [Dependency] private BodyRigShapeSystem _shape = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private TemperatureSystem _temperature = default!;
    [Dependency] private WGMoyoCoolingFieldSystem _field = default!;
    [Dependency] private WGMoyoExertionSystem _exertion = default!;
    [Dependency] private WGMoyoVentSystem _vent = default!;
    [Dependency] private WGMoyoWaterFeedSystem _waterFeed = default!;
    [Dependency] private WGSealedMembraneSystem _membrane = default!;

    private const string SuitSlot = "outerClothing";

    /// <summary>Under this many moles the vent has no air to shed into.</summary>
    private const float VacuumMoles = 0.5f;

    /// <summary>Seconds ahead the body looks for the line where it burns.</summary>
    public const int Horizon = 900;

    /// <summary>Longer than this and the body only knows it has plenty.</summary>
    private const float LongSeconds = 3600f;

    /// <summary>Each band of thirst by its lower line, and how fast it falls in it: ThirstSystem.UpdateEffects.</summary>
    private static readonly (ThirstThreshold Floor, float Rate)[] ThirstBands =
    {
        (ThirstThreshold.Okay, 1.2f),
        (ThirstThreshold.Thirsty, 1f),
        (ThirstThreshold.Parched, 0.8f),
    };

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGMoyoFeelComponent, DidEquipEvent>(OnEquipped);
        SubscribeLocalEvent<WGMoyoFeelComponent, DidUnequipEvent>(OnUnequipped);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGMoyoFeelComponent>();
        while (query.MoveNext(out var uid, out var feel))
        {
            if (feel.JudgeAt is not { } at || now < at)
                continue;

            feel.JudgeAt = null;
            JudgeSuit((uid, feel));
        }
    }

    private void OnEquipped(Entity<WGMoyoFeelComponent> ent, ref DidEquipEvent args)
    {
        if ((args.SlotFlags & SlotFlags.POCKET) == 0)
            ent.Comp.JudgeAt = _timing.CurTime + ent.Comp.SuitDelay;
    }

    private void OnUnequipped(Entity<WGMoyoFeelComponent> ent, ref DidUnequipEvent args)
    {
        if (args.Equipment == ent.Comp.Warned)
            ent.Comp.Warned = null;
    }

    /// <summary>Speaks up if what the body wears now will cook it, once for each suit put on.</summary>
    private void JudgeSuit(Entity<WGMoyoFeelComponent> ent)
    {
        if (!_mobState.IsAlive(ent) || FindTrap(ent) is not { } suit || suit == ent.Comp.Warned ||
            Forecast(ent) is not { } forecast || forecast.ShareOut >= ent.Comp.TrapShare ||
            forecast.SecondsToBurn(Horizon) is not { } seconds)
            return;

        // Stilled antennae say nothing, and don't bring it up later either.
        ent.Comp.Warned = suit;
        if (TryComp(ent, out WGMoyoSensesComponent? senses) && !senses.Reporting)
            return;

        ent.Comp.Warnings++;
        var message = seconds <= 0f
            ? Loc.GetString("wg-moyo-feel-suit-burning", ("suit", suit))
            : Loc.GetString("wg-moyo-feel-suit", ("suit", suit), ("time", GetTime(seconds)));
        ent.Comp.LastWarning = message;
        _popup.PopupEntity(message, ent, ent, PopupType.LargeCaution);
    }

    /// <summary>The worn piece to blame for held heat: the suit if it holds any in, or else the piece that holds in the most.</summary>
    private EntityUid? FindTrap(Entity<WGMoyoFeelComponent> ent)
    {
        EntityUid? found = null;
        var least = ent.Comp.TrapShare;
        var slots = _inventory.GetSlotEnumerator(ent.Owner, ~SlotFlags.POCKET);
        while (slots.NextItem(out var item, out var slot))
        {
            if (!TryComp(item, out TemperatureProtectionComponent? protection))
                continue;

            var share = protection.CoolingCoefficient;
            if (share >= ent.Comp.TrapShare)
                continue;

            if (slot.Name == SuitSlot)
                return item;

            if (share >= least)
                continue;

            least = share;
            found = item;
        }

        return found;
    }

    /// <summary>What the body feels of itself, a line each for water, heat and deep-blue.</summary>
    public string Describe(EntityUid uid)
    {
        var lines = new List<string>();
        if (DescribeWater(uid) is { } water)
            lines.Add(water);
        if (Forecast(uid) is { } forecast)
            lines.Add(DescribeHeat(forecast));
        if (TryComp(uid, out BloodstreamComponent? blood))
        {
            lines.Add(Loc.GetString("wg-moyo-feel-deep-blue",
                ("percent", (int) MathF.Round(_blood.GetBloodLevelPercentage(uid, blood) * 100f))));
        }

        return string.Join("\n", lines);
    }

    private string? DescribeWater(EntityUid uid)
    {
        if (!TryComp(uid, out ThirstComponent? thirst))
            return null;

        if (_waterFeed.IsCooled(uid))
            return Loc.GetString("wg-moyo-feel-water-suit");

        return GetWaterSeconds(uid, thirst) switch
        {
            <= 0f => Loc.GetString("wg-moyo-feel-water-parched"),
            > LongSeconds => Loc.GetString("wg-moyo-feel-water-long"),
            var seconds => Loc.GetString("wg-moyo-feel-water", ("time", GetTime(seconds))),
        };
    }

    private string DescribeHeat(WGMoyoHeatForecast forecast)
    {
        var skin = ("skin", (int) MathF.Round(forecast.Skin - Atmospherics.T0C));
        var limit = ("limit", (int) MathF.Round(forecast.Limit - Atmospherics.T0C));
        return forecast.SecondsToBurn(Horizon) switch
        {
            null => Loc.GetString("wg-moyo-feel-heat-steady", skin, limit),
            <= 0f => Loc.GetString("wg-moyo-feel-heat-burning", skin, limit),
            { } seconds => Loc.GetString("wg-moyo-feel-heat", skin, limit, ("time", GetTime(seconds))),
        };
    }

    /// <summary>A time in words, rounded to the half minute and never less than one.</summary>
    public string GetTime(float seconds)
    {
        var halves = Math.Max(1, (int) MathF.Round(seconds / 30f));
        if (halves == 1)
            return Loc.GetString("wg-moyo-feel-time-half");

        return Loc.GetString(halves % 2 == 0 ? "wg-moyo-feel-time" : "wg-moyo-feel-time-and-half", ("minutes", halves / 2));
    }

    /// <summary>Seconds until the body is Parched at the rate it spends water now.</summary>
    public float GetWaterSeconds(EntityUid uid, ThirstComponent thirst)
    {
        var level = thirst.CurrentThirst;
        var interval = thirst.UpdateRate;
        var decay = thirst.BaseDecayRate * _shape.Appetite(uid) / MathF.Max((float) interval.TotalSeconds, 0.01f);
        var spent = GetDrain(uid);
        var seconds = 0f;
        foreach (var (floor, rate) in ThirstBands)
        {
            var line = thirst.ThirstThresholds[floor];
            if (level <= line)
                continue;

            var drain = decay * rate + spent;
            if (drain <= 0f)
                return float.PositiveInfinity;

            seconds += (level - line) / drain;
            level = line;
        }

        return seconds;
    }

    /// <summary>Thirst a second the body spends now on top of the usual: its seal, its vent, running, healing and its open core.</summary>
    private float GetDrain(EntityUid uid)
    {
        var drain = 0f;
        if (TryComp(uid, out WGSealedMembraneComponent? membrane) &&
            _atmosphere.GetContainingMixture(uid) is { } air && _membrane.CanSeal((uid, membrane), air.Pressure))
            drain += _membrane.GetDrain((uid, membrane));

        if (_vent.GetVent(uid) is { } vent)
            drain += vent.Vent.Spent;

        if (TryComp(uid, out WGMoyoExertionComponent? exertion) && exertion.Exerting)
            drain += _exertion.GetCost((uid, exertion)).Water;

        if (TryComp(uid, out WGMoyoRegenerationComponent? regeneration))
            drain += regeneration.Spent;

        if (TryComp(uid, out WGMoyoCoreChargeComponent? charge))
            drain += charge.Spent;

        return drain;
    }

    /// <summary>The body's heat as it stands, in what it wears now and the air around it.</summary>
    public WGMoyoHeatForecast? Forecast(EntityUid uid)
    {
        if (!TryComp(uid, out TemperatureComponent? temperature) ||
            !TryComp(uid, out ThermalRegulatorComponent? regulator))
            return null;

        var normal = regulator.NormalBodyTemperature;
        var forecast = new WGMoyoHeatForecast
        {
            Skin = temperature.CurrentTemperature,
            Normal = normal,
            Limit = temperature.ParentHeatDamageThreshold ?? temperature.HeatDamageThreshold,
            Capacity = _temperature.GetHeatCapacity(uid, temperature),
            Metabolism = regulator.MetabolismHeat - regulator.RadiatedHeat,
            Implicit = regulator.ImplicitHeatRegulation,
            Sweat = _blocker.CanSweat(uid) ? regulator.SweatHeatRegulation : 0f,
            Shiver = _blocker.CanShiver(uid) ? regulator.ShiveringHeatRegulation : 0f,
            Band = regulator.ThermalRegulationTemperatureThreshold,
            Air = normal,
            ShareIn = GetClothesIn(uid),
            CoolLine = normal,
        };

        var air = _atmosphere.GetContainingMixture(uid);
        if (air != null)
        {
            var pull = _atmosphere.GetHeatCapacity(air, false);
            forecast.Air = air.Temperature;
            forecast.AirPull = pull * forecast.Capacity / (pull + forecast.Capacity) * temperature.AtmosTemperatureTransferEfficiency;
        }

        // A warming field holds heat in only under normal, so it is left out of what a warm body loses.
        var warming = _field.GetWarmingPass(uid);

        // One joule out, as the vent and running read it.
        var probe = new ModifyChangedTemperatureEvent(-1f);
        RaiseLocalEvent(uid, probe);
        forecast.ShareOutCool = MathF.Max(0f, -probe.TemperatureDelta);
        AddMembrane(uid, air, ref forecast);
        forecast.ShareOut = _waterFeed.GetWarmShare(uid, forecast.ShareOutCool / (warming > 0f ? warming : 1f));

        if (air != null && air.TotalMoles >= VacuumMoles && _vent.GetVent(uid) is { } vent)
        {
            forecast.VentLine = normal + vent.Vent.ExhaustAbove;
            forecast.VentWatts = vent.Vent.ExhaustWatts * vent.Factor * (IsWatered(uid) ? 1f : vent.Vent.ParchedFactor);
        }

        if (TryComp(uid, out WGMoyoExertionComponent? exertion) && exertion.Exerting)
            forecast.Running = _exertion.GetCost((uid, exertion)).Watts;

        AddCooling(uid, ref forecast);
        return forecast;
    }

    /// <summary>
    /// The membrane as it will be: it follows the air once a second, so in a suit just put on it can still be sealed.
    /// </summary>
    private void AddMembrane(EntityUid uid, GasMixture? air, ref WGMoyoHeatForecast forecast)
    {
        if (!TryComp(uid, out WGSealedMembraneComponent? membrane))
            return;

        var now = _membrane.HeatFactor(membrane);
        if (now > 0f)
            forecast.ShareOutCool /= now;

        if (air == null || !_membrane.CanSeal((uid, membrane), air.Pressure))
            return;

        var watered = IsWatered(uid);
        var share = watered ? membrane.SealedHeatFactor : membrane.ParchedHeatFactor;
        forecast.ShareIn *= share;
        forecast.ShareOutCool *= share;
        if (watered)
            forecast.RadiatedWatts = membrane.RadiatedWatts;
    }

    /// <summary>A suit's water and a cooling field, for as long as they run.</summary>
    private void AddCooling(EntityUid uid, ref WGMoyoHeatForecast forecast)
    {
        if (_waterFeed.IsCooled(uid) && _waterFeed.GetFeed(uid) is { } suit)
        {
            forecast.CoolLine = forecast.Normal + suit.Comp.CoolAbove;
            forecast.WaterWatts = suit.Comp.CoolingWatts;
            forecast.WaterBlocks = !suit.Comp.Insulates;
            if (suit.Comp.Insulates)
                forecast.ShareIn *= suit.Comp.CooledHeatShare;
        }

        if (!TryComp(uid, out WGMoyoCoolingFieldWearerComponent? wearer) ||
            !TryComp(wearer.Field, out WGMoyoCoolingFieldComponent? field) || field.Warms)
            return;

        forecast.CoolLine = forecast.Normal + field.CoolAbove;
        forecast.FieldBlock = field.BlockWatts;
        forecast.FieldPass = field.PassShare;
        forecast.FieldWatts = field.CoolingWatts;
    }

    /// <summary>The share of outside heat the body's clothes let in. Not probed: the cooling pieces would spend on a probe.</summary>
    private float GetClothesIn(EntityUid uid)
    {
        var share = 1f;
        var slots = _inventory.GetSlotEnumerator(uid, ~SlotFlags.POCKET);
        while (slots.NextItem(out var item))
        {
            if (!TryComp(item, out TemperatureProtectionComponent? protection))
                continue;

            var ev = new GetTemperatureProtectionEvent(protection.HeatingCoefficient);
            RaiseLocalEvent(item, ref ev);
            share *= ev.Coefficient;
        }

        return share;
    }

    private bool IsWatered(EntityUid uid)
    {
        return !TryComp(uid, out ThirstComponent? thirst) ||
               thirst.CurrentThirst > thirst.ThirstThresholds[ThirstThreshold.Parched];
    }
}