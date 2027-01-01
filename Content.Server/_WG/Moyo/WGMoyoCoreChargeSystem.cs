using Content.Server.Body.Components;
using Content.Server.Power.EntitySystems;
using Content.Server.Temperature.Components;
using Content.Server.Temperature.Systems;
using Content.Shared._WG.Moyo;
using Content.Shared.Actions;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Popups;
using Content.Shared.Power.Components;
using Robust.Shared.Timing;

namespace Content.Server._WG.Moyo;

/// <summary>
/// Charges what a Moyo holds from its deep-core while the action is on. The flow follows the body's temperature, the
/// heat of it goes into the body and the water out of it, and the core banks itself when there is nothing to charge,
/// no water left or nobody awake to hold it open.
/// </summary>
public sealed partial class WGMoyoCoreChargeSystem : EntitySystem
{
    [Dependency] private BatterySystem _battery = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private TemperatureSystem _temperature = default!;
    [Dependency] private ThirstSystem _thirst = default!;

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    private TimeSpan _next;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGMoyoCoreChargeComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<WGMoyoCoreChargeComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGMoyoCoreChargeComponent, WGMoyoChargeActionEvent>(OnToggle);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _next)
            return;

        _next = _timing.CurTime + Interval;
        var seconds = (float) Interval.TotalSeconds;
        var query = EntityQueryEnumerator<WGMoyoCoreChargeComponent>();
        while (query.MoveNext(out var uid, out var charge))
        {
            if (charge.Charging)
                Charge((uid, charge), seconds);
        }
    }

    private void OnStartup(Entity<WGMoyoCoreChargeComponent> ent, ref ComponentStartup args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
    }

    private void OnShutdown(Entity<WGMoyoCoreChargeComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent))
            return;

        // Deleted server-side, as the purge's action is.
        if (ent.Comp.ActionEntity is { } action)
        {
            _actions.RemoveAction(ent, action);
            QueueDel(action);
        }

        ent.Comp.ActionEntity = null;
    }

    private void OnToggle(Entity<WGMoyoCoreChargeComponent> ent, ref WGMoyoChargeActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (ent.Comp.Charging)
        {
            Stop(ent, "wg-moyo-charge-stop");
            return;
        }

        if (GetRefusal(ent, out _, out _) is { } refusal)
        {
            _popup.PopupEntity(Loc.GetString(refusal), ent, ent);
            return;
        }

        ent.Comp.Charging = true;
        _actions.SetToggled(ent.Comp.ActionEntity, true);
        _popup.PopupEntity(Loc.GetString("wg-moyo-charge-start"), ent, ent);
    }

    /// <summary>Why the core cannot charge anything now, or null with the battery it would charge.</summary>
    private string? GetRefusal(EntityUid uid, out EntityUid battery, out BatteryComponent? component)
    {
        battery = default;
        component = null;
        if (!_mobState.IsAlive(uid))
            return "wg-moyo-charge-stop";

        if (_hands.GetActiveItem(uid) is not { } held ||
            !_battery.TryGetBatteryComponent(held, out component, out var found))
            return "wg-moyo-charge-nothing";

        battery = found.Value;
        if (_battery.IsFull(battery, component))
            return "wg-moyo-charge-full";

        if (TryComp(uid, out ThirstComponent? thirst) && thirst.CurrentThirst <= thirst.ThirstThresholds[ThirstThreshold.Parched])
            return "wg-moyo-charge-parched";

        return null;
    }

    private void Stop(Entity<WGMoyoCoreChargeComponent> ent, string reason)
    {
        ent.Comp.Charging = false;
        ent.Comp.Spent = 0f;
        _actions.SetToggled(ent.Comp.ActionEntity, false);
        _popup.PopupEntity(Loc.GetString(reason), ent, ent);
    }

    /// <summary>How far the core opens, 0 to 1: wide at the throttle's start or under, shut at the throttle span over it.</summary>
    public float GetThrottle(Entity<WGMoyoCoreChargeComponent> ent)
    {
        if (!TryComp(ent, out TemperatureComponent? temperature) || !TryComp(ent, out ThermalRegulatorComponent? regulator))
            return 0f;

        var over = temperature.CurrentTemperature - regulator.NormalBodyTemperature - ent.Comp.ThrottleStart;
        if (ent.Comp.ThrottleSpan <= 0f)
            return over <= 0f ? 1f : 0f;
        return Math.Clamp(1f - over / ent.Comp.ThrottleSpan, 0f, 1f);
    }

    /// <summary>Runs the open core for this many seconds.</summary>
    public void Charge(Entity<WGMoyoCoreChargeComponent> ent, float seconds)
    {
        ent.Comp.Spent = 0f;
        if (GetRefusal(ent, out var battery, out var component) is { } refusal)
        {
            Stop(ent, refusal);
            return;
        }

        var wanted = MathF.Min(ent.Comp.MaxChargePerSecond * GetThrottle(ent) * seconds, component!.MaxCharge - component.CurrentCharge);
        if (wanted <= 0f)
            return;

        var given = _battery.ChangeCharge(battery, wanted, component);
        if (given <= 0f)
            return;

        _temperature.ChangeHeat(ent, given * ent.Comp.HeatPerCharge, ignoreHeatResistance: true);
        ent.Comp.Spent = given * ent.Comp.ThirstPerCharge;
        if (TryComp(ent, out ThirstComponent? thirst))
            _thirst.ModifyThirst(ent, thirst, -ent.Comp.Spent);
    }
}
