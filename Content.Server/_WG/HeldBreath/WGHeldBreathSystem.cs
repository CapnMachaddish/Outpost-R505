using Content.Server._WG.Liquids;
using Content.Server._WG.Warmth;
using Content.Server._WG.Wolfmed.Life;
using Content.Server.Actions;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.Chat.Systems;
using Content.Shared._Shitmed.Body.Organ;
using Content.Shared._WG.HeldBreath;
using Content.Shared._WG.Liquids;
using Content.Shared._WG.Warmth;
using Content.Shared._WG.Wolfmed.Consciousness;
using Content.Shared.Alert;
using Content.Shared.Atmos;
using Content.Shared.Bed.Sleep;
using Content.Shared.Chat;
using Content.Shared.Cuffs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Robust.Shared.Timing;

namespace Content.Server._WG.HeldBreath;

/// <summary>
/// Lets a body go without the air around it for a while: nothing in the air is breathed in, and it doesn't suffocate.
/// It protects from nothing else.
/// </summary>
public sealed partial class WGHeldBreathSystem : EntitySystem
{
    [Dependency] private ActionsSystem _actions = default!;
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private RespiratorSystem _respirator = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private WGLiquidSystem _water = default!;
    [Dependency] private WGWarmthSystem _warmth = default!;
    [Dependency] private WolfmedBreathingSystem _breathing = default!;

    private static readonly TimeSpan TickInterval = TimeSpan.FromSeconds(1);

    /// <summary>The longest gap between two breaths that counts as breathing, in seconds.</summary>
    private const float LongestBreath = 5f;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGHeldBreathComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<WGHeldBreathComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGHeldBreathComponent, WGHoldBreathActionEvent>(OnAction);
        SubscribeLocalEvent<WGHeldBreathComponent, WGLetBreathGoAlertEvent>(OnAlert);
        SubscribeLocalEvent<WGHeldBreathComponent, InhaleLocationEvent>(OnInhale,
            after: new[] { typeof(InternalsSystem), typeof(WGOceanSystem) });
    }

    /// <summary>Whether the body holds its breath right now, so that nothing in the air gets into it.</summary>
    public bool IsHolding(EntityUid uid)
    {
        return TryComp<WGHeldBreathComponent>(uid, out var breath) && breath.Holding;
    }

    /// <summary>How much longer the breath lasts at rest. Zero while it isn't held.</summary>
    public TimeSpan TimeLeft(EntityUid uid)
    {
        return TryComp<WGHeldBreathComponent>(uid, out var breath) && breath.Holding && breath.EmptyAt > _timing.CurTime
            ? breath.EmptyAt - _timing.CurTime
            : TimeSpan.Zero;
    }

    /// <summary>Begins to hold the breath, or says why not.</summary>
    public bool TryHold(Entity<WGHeldBreathComponent> ent)
    {
        if (ent.Comp.Holding)
            return false;

        if (Refusal(ent) is { } refusal)
        {
            _popup.PopupEntity(Loc.GetString(refusal), ent, ent);
            return false;
        }

        var now = _timing.CurTime;
        if (ent.Comp.Refill == WGBreathRefill.Soaking)
            ent.Comp.Store = ent.Comp.Capacity;

        ent.Comp.Holding = true;
        ent.Comp.LastTick = now;
        ent.Comp.EmptyAt = now + TimeSpan.FromSeconds(ent.Comp.Store);
        if (ent.Comp.Wait > TimeSpan.Zero)
        {
            ent.Comp.ReadyAt = now + ent.Comp.Wait;
            _actions.SetCooldown(ent.Comp.ActionEntity, ent.Comp.Wait);
        }

        ShowTime(ent);
        _popup.PopupEntity(Loc.GetString(ent.Comp.Started), ent, ent);
        var ev = new WGBreathHeldEvent();
        RaiseLocalEvent(ent, ref ev);
        return true;
    }

    /// <summary>Breathes again. What is left stays in store, unless it was water.</summary>
    public void Release(Entity<WGHeldBreathComponent> ent)
    {
        if (!ent.Comp.Holding)
            return;

        var now = _timing.CurTime;
        var ranOut = now >= ent.Comp.EmptyAt;
        ent.Comp.Holding = false;
        ent.Comp.LastBreath = now;
        ent.Comp.Store = ranOut || ent.Comp.Refill == WGBreathRefill.Soaking ? 0f : (float) (ent.Comp.EmptyAt - now).TotalSeconds;
        _alerts.ClearAlert(ent, ent.Comp.Alert);
        if (ent.Comp.Refill == WGBreathRefill.Soaking)
            _warmth.DryTo(ent, 0f);

        if (_mobState.IsAlive(ent))
        {
            _popup.PopupEntity(Loc.GetString(ranOut ? ent.Comp.RanOut : ent.Comp.LetGo), ent, ent, ranOut ? PopupType.MediumCaution : PopupType.Small);
            if (ranOut && !ent.Comp.Breathes)
                _chat.TryEmoteWithChat(ent, "Gasp", ChatTransmitRange.HideChat, ignoreActionBlocker: true);
        }

        var ev = new WGBreathReleasedEvent(ranOut);
        RaiseLocalEvent(ent, ref ev);
    }

    /// <summary>Takes some of a breath that is being held, as effort does.</summary>
    public void Spend(Entity<WGHeldBreathComponent> ent, TimeSpan amount)
    {
        if (!ent.Comp.Holding || amount <= TimeSpan.Zero)
            return;

        ent.Comp.EmptyAt -= amount;
        ShowTime(ent);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<WGHeldBreathComponent>();
        while (query.MoveNext(out var uid, out var breath))
        {
            if (!breath.Holding || now < breath.LastTick + TickInterval && now < breath.EmptyAt)
                continue;

            var elapsed = now - breath.LastTick;
            breath.LastTick = now;
            if (breath.RunningDrain > 1f && IsRunning(uid))
                Spend((uid, breath), elapsed * (breath.RunningDrain - 1f));

            if (now >= breath.EmptyAt || !CanHold(uid))
                Release((uid, breath));
            else if (breath.Refill == WGBreathRefill.Soaking)
                _warmth.DryTo(uid, (float) (breath.EmptyAt - now).TotalSeconds / breath.Capacity);
        }
    }

    private void OnMapInit(Entity<WGHeldBreathComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.ActionEntity, ent.Comp.Action);
        ent.Comp.LastBreath = _timing.CurTime;
        if (ent.Comp.Refill == WGBreathRefill.Air)
            ent.Comp.Store = ent.Comp.Capacity;
    }

    private void OnShutdown(Entity<WGHeldBreathComponent> ent, ref ComponentShutdown args)
    {
        _actions.RemoveAction(ent, ent.Comp.ActionEntity);
        if (ent.Comp.Holding)
            _alerts.ClearAlert(ent, ent.Comp.Alert);
    }

    // The action is left unhandled: a handled one would clear the wait set in here.
    private void OnAction(Entity<WGHeldBreathComponent> ent, ref WGHoldBreathActionEvent args)
    {
        if (ent.Comp.Holding)
            Release(ent);
        else
            TryHold(ent);
    }

    private void OnAlert(Entity<WGHeldBreathComponent> ent, ref WGLetBreathGoAlertEvent args)
    {
        if (args.Handled || !ent.Comp.Holding)
            return;

        args.Handled = true;
        Release(ent);
    }

    /// <summary>Every breath of good air fills the store a little. Asking about the air twice in a row adds nothing.</summary>
    private void OnInhale(Entity<WGHeldBreathComponent> ent, ref InhaleLocationEvent args)
    {
        if (ent.Comp.Holding || ent.Comp.Refill != WGBreathRefill.Air)
            return;

        var now = _timing.CurTime;
        var since = MathF.Min(LongestBreath, (float) (now - ent.Comp.LastBreath).TotalSeconds);
        ent.Comp.LastBreath = now;
        if (since <= 0f || ent.Comp.Store >= ent.Comp.Capacity)
            return;

        if ((args.Gas ?? _atmos.GetContainingMixture(ent.Owner)) is { } gas && IsGoodAir(ent, gas))
            ent.Comp.Store = MathF.Min(ent.Comp.Capacity, ent.Comp.Store + since * ent.Comp.RefillRate);
    }

    private bool IsGoodAir(Entity<WGHeldBreathComponent> ent, GasMixture gas)
    {
        if (ent.Comp.IgnoredTraces > 0f)
        {
            var least = gas.TotalMoles * ent.Comp.IgnoredTraces;
            var clean = new GasMixture(gas.Volume) { Temperature = gas.Temperature };
            for (var i = 0; i < Atmospherics.TotalNumberOfGases; i++)
            {
                if (gas.GetMoles(i) >= least)
                    clean.SetMoles(i, gas.GetMoles(i));
            }

            gas = clean;
        }

        return _respirator.CanMetabolizeGas((ent.Owner, null), gas);
    }

    private LocId? Refusal(Entity<WGHeldBreathComponent> ent)
    {
        if (TryComp<CuffableComponent>(ent, out var cuffs) && cuffs.CuffedHandCount > 0)
            return "wg-held-breath-cuffed";

        if (!CanHold(ent) || _standing.IsDown(ent) || HasComp<StunnedComponent>(ent) || HasComp<KnockedDownComponent>(ent)
            || HasComp<WolfmedDownedComponent>(ent))
            return "wg-held-breath-cant";

        if (_timing.CurTime < ent.Comp.ReadyAt)
            return "wg-held-breath-too-soon";

        if (ent.Comp.Refill == WGBreathRefill.Soaking)
        {
            if (_water.HeadUnder(ent, _water.Contact(ent)))
                return "wg-held-breath-under-water";

            if (TryComp<WGWarmthComponent>(ent, out var warmth) && warmth.Soaked)
                return null;

            return ent.Comp.TooLittle;
        }

        if (!ent.Comp.Breathes && TryComp<RespiratorComponent>(ent, out var respirator)
            && (respirator.SuffocationCycles > 0 || respirator.Saturation <= respirator.SuffocationThreshold))
            return "wg-held-breath-no-breath";

        if (ent.Comp.Store < ent.Comp.Capacity * ent.Comp.NeededShare)
            return ent.Comp.TooLittle;

        return null;
    }

    /// <summary>Only a body that is awake, with a beating heart, holds its breath.</summary>
    private bool CanHold(EntityUid uid)
    {
        return _mobState.IsAlive(uid) && !HasComp<SleepingComponent>(uid) && !HasComp<DebrainedComponent>(uid)
               && !_breathing.BreathingSuppressed(uid);
    }

    private bool IsRunning(EntityUid uid)
    {
        return TryComp<InputMoverComponent>(uid, out var mover) && mover.Sprinting
               && (mover.HeldMoveButtons & MoveButtons.AnyDirection) != MoveButtons.None;
    }

    private void ShowTime(Entity<WGHeldBreathComponent> ent)
    {
        _alerts.ShowAlert(ent, ent.Comp.Alert, cooldown: (ent.Comp.EmptyAt - TimeSpan.FromSeconds(ent.Comp.Capacity), ent.Comp.EmptyAt));
    }
}
