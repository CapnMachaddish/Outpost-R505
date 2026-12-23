using Content.Server._WG.Wolfmed.Life;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.Temperature.Components;
using Content.Server.Temperature.Systems;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Body.Components;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Popups;
using Content.Shared.Temperature;
using Robust.Shared.Timing;

namespace Content.Server._WG.Moyo;

/// <summary>
/// Runs a suit's life support (<see cref="WGMoyoWaterFeedComponent"/>): it keeps the cold out for anyone, and waters
/// and cools a Moyo from the tank of water vapour its internals draw on.
/// </summary>
public sealed partial class WGMoyoWaterFeedSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InternalsSystem _internals = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private TemperatureSystem _temperature = default!;
    [Dependency] private ThirstSystem _thirst = default!;
    [Dependency] private WolfmedBodyTemperatureSystem _bodyTemperature = default!;

    /// <summary>With less vapour than this the tank counts as empty.</summary>
    private const float EmptyMoles = 0.0001f;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGMoyoWaterFeedComponent, InventoryRelayedEvent<ModifyChangedTemperatureEvent>>(OnModifyTemperature);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGMoyoWaterFeedComponent>();
        while (query.MoveNext(out var uid, out var feed))
        {
            if (now < feed.NextFeed)
                continue;

            feed.NextFeed = now + feed.Interval;
            Feed((uid, feed));
        }
    }

    /// <summary>Whether a suit's water is cooling this body now.</summary>
    public bool IsCooled(EntityUid wearer)
    {
        return GetFeed(wearer) != null && TryGetWater(wearer, out _);
    }

    /// <summary>The suit whose feed runs for this body: of those worn in their own slots, the highest priority.</summary>
    public Entity<WGMoyoWaterFeedComponent>? GetFeed(EntityUid wearer)
    {
        Entity<WGMoyoWaterFeedComponent>? found = null;
        var slots = _inventory.GetSlotEnumerator(wearer);
        while (slots.NextItem(out var item, out var slot))
        {
            if (TryComp(item, out WGMoyoWaterFeedComponent? feed) && feed.Slot == slot.Name &&
                (found == null || feed.Priority > found.Value.Comp.Priority))
                found = (item, feed);
        }

        return found;
    }

    /// <summary>
    /// An insulating suit: heat coming in stops at the water while it flows, and heat going out is only what the body
    /// has over normal, so the suit neither cooks a Moyo nor lets space freeze it: it holds pressure, so the membrane
    /// inside stays open. A suit that doesn't insulate lets heat out freely and takes heat coming in into its water,
    /// from what is left of the feed's cooling, so the air's heat never reaches the skin in one lump.
    /// </summary>
    private void OnModifyTemperature(Entity<WGMoyoWaterFeedComponent> suit,
        ref InventoryRelayedEvent<ModifyChangedTemperatureEvent> args)
    {
        var wearer = Transform(suit).ParentUid;
        var change = args.Args;
        if (!suit.Comp.Insulates)
        {
            // Flowing is a feed tick old, so a suit just put on over this one has to outrank it now.
            if (change.TemperatureDelta > 0f && suit.Comp.Flowing && suit.Comp.Budget > 0f &&
                GetFeed(wearer)?.Owner == suit.Owner && TryGetWater(wearer, out var tank))
            {
                var taken = MathF.Min(MathF.Min(change.TemperatureDelta, suit.Comp.Budget), MostJoules(suit, tank));
                tank.Comp.Air.AdjustMoles(Gas.WaterVapor, -taken / 1000f * suit.Comp.MolesPerKilojoule);
                suit.Comp.Budget -= taken;
                change.TemperatureDelta -= taken;
            }

            return;
        }

        if (change.TemperatureDelta > 0f)
        {
            if (TryGetWater(wearer, out _))
                change.TemperatureDelta *= suit.Comp.CooledHeatShare;

            return;
        }

        if (GetSpare(wearer) is not { } spare)
            return;

        var wanted = -change.TemperatureDelta;
        var free = Math.Clamp(spare, 0f, wanted);
        change.TemperatureDelta = -(free + (wanted - free) * suit.Comp.ColdLeakShare);
    }

    /// <summary>The joules a body has over its normal temperature, which an insulating suit lets out.</summary>
    private float? GetSpare(EntityUid wearer)
    {
        if (!TryComp(wearer, out TemperatureComponent? temperature) ||
            !TryComp(wearer, out ThermalRegulatorComponent? regulator))
            return null;

        var normal = regulator.NormalBodyTemperature;
        var spare = (temperature.CurrentTemperature - normal) * _temperature.GetHeatCapacity(wearer, temperature);
        // The vent reads its way out with a joule, and an overheated core needs it when the skin is already cool.
        return _bodyTemperature.GetCore(wearer) is { } core && core > normal ? MathF.Max(spare, 1f) : spare;
    }

    /// <summary>
    /// The share of its heat the wearer gets rid of once it is over normal, from the share a one-joule probe just read.
    /// An insulating suit answers a body no warmer than normal with its leak, which is not what it does with a warm one.
    /// </summary>
    public float GetWarmShare(EntityUid wearer, float probed)
    {
        if (GetFeed(wearer) is not { } suit || !suit.Comp.Insulates || suit.Comp.ColdLeakShare <= 0f ||
            GetSpare(wearer) is >= 1f)
            return probed;

        return MathF.Min(1f, probed / suit.Comp.ColdLeakShare);
    }

    private void Feed(Entity<WGMoyoWaterFeedComponent> suit)
    {
        var wearer = Transform(suit).ParentUid;
        var worn = _inventory.TryGetSlotEntity(wearer, suit.Comp.Slot, out var item) && item == suit.Owner;

        // Another suit's feed runs for this body: this one stands down without a word.
        if (worn && GetFeed(wearer)?.Owner != suit.Owner)
        {
            suit.Comp.Flowing = false;
            return;
        }

        Entity<GasTankComponent> tank = default;
        var flowing = worn && TryGetWater(wearer, out tank);
        if (flowing != suit.Comp.Flowing)
        {
            suit.Comp.Flowing = flowing;
            if (worn && !_mobState.IsDead(wearer))
            {
                var message = flowing ? "wg-moyo-suit-water-on" : "wg-moyo-suit-water-off";
                _popup.PopupEntity(Loc.GetString(message), wearer, wearer, flowing ? PopupType.Medium : PopupType.MediumCaution);
            }
        }

        if (!flowing)
            return;

        var seconds = (float) suit.Comp.Interval.TotalSeconds;
        suit.Comp.Budget = suit.Comp.CoolingWatts * seconds;
        Water(suit, wearer, tank, seconds);
        Cool(suit, wearer, tank, seconds);
    }

    /// <summary>Tops the wearer's thirst up to the Okay line.</summary>
    private void Water(Entity<WGMoyoWaterFeedComponent> suit, EntityUid wearer, Entity<GasTankComponent> tank, float seconds)
    {
        if (!TryComp(wearer, out ThirstComponent? thirst))
            return;

        var need = MathF.Min(thirst.ThirstThresholds[ThirstThreshold.Okay] - thirst.CurrentThirst,
            suit.Comp.ThirstPerSecond * seconds);
        var drawn = MathF.Min(need / suit.Comp.ThirstPerMole, tank.Comp.Air.GetMoles(Gas.WaterVapor));
        if (drawn <= 0f)
            return;

        tank.Comp.Air.AdjustMoles(Gas.WaterVapor, -drawn);
        _thirst.ModifyThirst(wearer, thirst, drawn * suit.Comp.ThirstPerMole);
    }

    /// <summary>Takes out the heat the wearer has over the cooling line, and pulls an overheated core down after it.</summary>
    private void Cool(Entity<WGMoyoWaterFeedComponent> suit, EntityUid wearer, Entity<GasTankComponent> tank, float seconds)
    {
        if (!TryComp(wearer, out TemperatureComponent? temperature) ||
            !TryComp(wearer, out ThermalRegulatorComponent? regulator))
            return;

        var line = regulator.NormalBodyTemperature + suit.Comp.CoolAbove;
        var excess = (temperature.CurrentTemperature - line) * _temperature.GetHeatCapacity(wearer, temperature);
        var shed = MathF.Min(MathF.Min(excess, suit.Comp.Budget), MostJoules(suit, tank));
        if (shed > 0f)
        {
            tank.Comp.Air.AdjustMoles(Gas.WaterVapor, -shed / 1000f * suit.Comp.MolesPerKilojoule);
            suit.Comp.Budget -= shed;
            _temperature.ChangeHeat(wearer, -shed, ignoreHeatResistance: true, temperature);
        }

        if (_bodyTemperature.GetCore(wearer) is { } core && core > line)
            _bodyTemperature.CoolCore(wearer, seconds, suit.Comp.CoreCoolSeconds);
    }

    /// <summary>The most heat, in joules, the vapour left in the tank can carry off.</summary>
    private static float MostJoules(Entity<WGMoyoWaterFeedComponent> suit, Entity<GasTankComponent> tank)
    {
        return tank.Comp.Air.GetMoles(Gas.WaterVapor) / suit.Comp.MolesPerKilojoule * 1000f;
    }

    /// <summary>The tank of water vapour a living Moyo's internals draw on.</summary>
    private bool TryGetWater(EntityUid wearer, out Entity<GasTankComponent> tank)
    {
        tank = default;
        if (!HasComp<WGSealedMembraneComponent>(wearer)
            || _mobState.IsDead(wearer)
            || !TryComp(wearer, out InternalsComponent? internals)
            || !_internals.AreInternalsWorking(wearer, internals)
            || !TryComp(internals.GasTankEntity, out GasTankComponent? gas)
            || gas.Air.GetMoles(Gas.WaterVapor) < EmptyMoles)
        {
            return false;
        }

        tank = (internals.GasTankEntity.Value, gas);
        return true;
    }
}
