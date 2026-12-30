using Content.Server._WG.Cooking;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Components;
using Content.Server.Nutrition;
using Content.Server.Nutrition.EntitySystems;
using Content.Server.Temperature.Components;
using Content.Server.Temperature.Systems;
using Content.Shared._WG.Cooking;
using Content.Shared.Atmos;
using Content.Shared.Examine;
using Content.Shared.Maps;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceAvali.ServedCold;

/// <summary>
/// Dishes served chilled. A diner's normal body temperature is turned down for as long as the meal lasts, so its own
/// regulation doesn't warm it again. The meal takes the one meal slot, and any other meal ends it.
/// </summary>
public sealed partial class WGServedColdSystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _atmosphere = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private TemperatureSystem _temperature = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private WGMealSystem _meals = default!;

    private static readonly TimeSpan DishInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan DinerInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan BrainFreeze = TimeSpan.FromSeconds(3);
    private const float BrainFreezeSpeed = 0.5f;

    /// <summary>Air thinner than this, in kilopascals, carries no heat off a dish.</summary>
    private const float ThinAir = 20f;

    private readonly List<EntityUid> _ended = new();
    private TimeSpan _nextDishes;
    private TimeSpan _nextDiners;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGServedColdComponent, ConsumeDoAfterEvent>(OnBite, before: [typeof(FoodSystem)]);
        SubscribeLocalEvent<WGServedColdComponent, AfterFullyEatenEvent>(OnEaten);
        SubscribeLocalEvent<WGServedColdComponent, FoodSlicedEvent>(OnSliced);
        SubscribeLocalEvent<WGServedColdComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGChilledComponent, ComponentShutdown>(OnChilledShutdown);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_timing.CurTime >= _nextDishes)
        {
            _nextDishes = _timing.CurTime + DishInterval;
            var dishes = EntityQueryEnumerator<WGServedColdComponent, TransformComponent>();
            while (dishes.MoveNext(out var uid, out var dish, out var xform))
            {
                Pass((uid, dish), (float) DishInterval.TotalSeconds, IsInCold(uid, xform));
            }
        }

        if (_timing.CurTime < _nextDiners)
            return;

        _nextDiners = _timing.CurTime + DinerInterval;
        _ended.Clear();
        var diners = EntityQueryEnumerator<WGChilledComponent>();
        while (diners.MoveNext(out var uid, out _))
        {
            if (_meals.TraitStrength(uid, WGMealTrait.Chilled) <= 0f)
                _ended.Add(uid);
            else if (!_mobs.IsDead(uid))
                Cool(uid, (float) DinerInterval.TotalSeconds);
        }

        foreach (var uid in _ended)
        {
            RemComp<WGChilledComponent>(uid);
        }
    }

    /// <summary>Whether the dish has its chill now.</summary>
    public bool IsChilled(Entity<WGServedColdComponent> dish) => dish.Comp.ChillLeft > 0f;

    /// <summary>Lets time pass for a dish in or out of the cold.</summary>
    public void Pass(Entity<WGServedColdComponent> dish, float seconds, bool inCold)
    {
        if (!inCold)
        {
            dish.Comp.InCold = 0f;
            dish.Comp.ChillLeft = MathF.Max(0f, dish.Comp.ChillLeft - seconds);
            return;
        }

        dish.Comp.InCold = MathF.Min(dish.Comp.ChillSeconds, dish.Comp.InCold + seconds);
        if (dish.Comp.InCold >= dish.Comp.ChillSeconds)
            dish.Comp.ChillLeft = dish.Comp.KeepSeconds;
    }

    /// <summary>In a fridge or freezer, or lying on snow or ice or in freezing air.</summary>
    public bool IsInCold(EntityUid uid, TransformComponent xform)
    {
        if (_meals.InFridge(uid))
            return true;

        if (xform.GridUid is not { } grid || xform.ParentUid != grid)
            return false;

        // Tiles have no mark for snow, so it goes by their names. The capital keeps office carpets out.
        if (_turf.TryGetTileRef(xform.Coordinates, out var tile))
        {
            var id = _turf.GetContentTileDefinition(tile.Value).ID;
            if (id.Contains("Snow", StringComparison.Ordinal) || id.Contains("Ice", StringComparison.Ordinal))
                return true;
        }

        return _atmosphere.GetContainingMixture((uid, xform)) is { } air
               && air.Pressure >= ThinAir && air.Temperature <= Atmospherics.T0C;
    }

    private void OnBite(Entity<WGServedColdComponent> ent, ref ConsumeDoAfterEvent args)
    {
        if (!args.Cancelled && args.Target is { } eater)
            ent.Comp.Eater = eater;
    }

    /// <summary>Slices of a chilled dish stay as cold as what they were cut from.</summary>
    private void OnSliced(Entity<WGServedColdComponent> ent, ref FoodSlicedEvent args)
    {
        if (TryComp<WGServedColdComponent>(args.Slice, out var slice))
            slice.ChillLeft = ent.Comp.ChillLeft;
    }

    private void OnEaten(Entity<WGServedColdComponent> ent, ref AfterFullyEatenEvent args)
    {
        if (!IsChilled(ent))
            return;

        var eater = ent.Comp.Eater ?? args.User;
        if (TryComp<WGColdDinerComponent>(eater, out var diner))
        {
            Chill((eater, diner));
            return;
        }

        // Slowdowns multiply, so a second dish within the three seconds adds none.
        if (!HasComp<SlowedDownComponent>(eater))
            _stun.TrySlowdown(eater, BrainFreeze, true, BrainFreezeSpeed, BrainFreezeSpeed);

        _popup.PopupEntity(Loc.GetString("wg-served-cold-brain-freeze"), eater, eater, PopupType.SmallCaution);
    }

    private void Chill(Entity<WGColdDinerComponent> ent)
    {
        _meals.Give(ent, new List<WGMealTrait> { WGMealTrait.Chilled }, 1f, ent.Comp.Minutes, popup: true);
        if (_meals.TraitStrength(ent, WGMealTrait.Chilled) <= 0f || HasComp<WGChilledComponent>(ent)
            || !TryComp<ThermalRegulatorComponent>(ent, out var regulator))
            return;

        AddComp<WGChilledComponent>(ent).NormalTemperature = regulator.NormalBodyTemperature;
        regulator.NormalBodyTemperature = ent.Comp.BodyTemperature;
    }

    private void Cool(EntityUid uid, float seconds)
    {
        if (!TryComp<WGColdDinerComponent>(uid, out var diner) || !TryComp<TemperatureComponent>(uid, out var temperature)
            || temperature.CurrentTemperature <= diner.BodyTemperature || temperature.CurrentTemperature >= diner.GiveUpAbove)
            return;

        var cooler = MathF.Max(diner.BodyTemperature, temperature.CurrentTemperature - diner.CoolPerSecond * seconds);
        _temperature.ForceChangeTemperature(uid, cooler, temperature);
    }

    private void OnChilledShutdown(Entity<WGChilledComponent> ent, ref ComponentShutdown args)
    {
        if (TryComp<ThermalRegulatorComponent>(ent, out var regulator))
            regulator.NormalBodyTemperature = ent.Comp.NormalTemperature;
    }

    private void OnExamined(Entity<WGServedColdComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString(IsChilled(ent) ? "wg-served-cold-chilled"
            : ent.Comp.InCold > 0f ? "wg-served-cold-chilling" : "wg-served-cold-warm"));
    }
}
