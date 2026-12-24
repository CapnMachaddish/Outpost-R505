using System.Linq;
using Content.Server._Starlight.Actions.Stasis;
using Content.Server._WG.PlayerAsk;
using Content.Server._WG.Wolfmed.Stasis;
using Content.Server.Carrying;
using Content.Server.Temperature.Components;
using Content.Server.Temperature.Systems;
using Content.Shared._Onyx.Wounds;
using Content.Shared._Starlight.Actions.Stasis;
using Content.Shared._WG.RaceAvali.SharedShell;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Actions.Events;
using Content.Shared.Alert;
using Content.Shared.Bed.Sleep;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.Eye.Blinding.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Events;
using Content.Shared.Polymorph;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceAvali.SharedShell;

/// <summary>
/// An Avali that closes its nanite shell while carrying someone takes them in with it. The shell itself, its time limit
/// and its wait stay with the stasis systems: whatever ends the stasis lets the guest out.
/// </summary>
public sealed partial class WGSharedShellSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private BlurryVisionSystem _blur = default!;
    [Dependency] private CarryingSystem _carrying = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TemperatureSystem _temperature = default!;
    [Dependency] private WGPlayerAskSystem _ask = default!;
    [Dependency] private WolfmedStasisSystem _stasis = default!;

    public const string ContainerId = "wg_shared_shell";

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    /// <summary>A second press this soon after asking is a double click, not a choice to go in alone.</summary>
    private static readonly TimeSpan DoublePress = TimeSpan.FromSeconds(1);

    /// <summary>How much the nanites blur the sight of both inside.</summary>
    private const float Blur = 5f;

    private readonly List<EntityUid> _opened = new();
    private TimeSpan _next;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSharedShellActionComponent, ActionAttemptEvent>(OnActionAttempt);
        SubscribeLocalEvent<WGSharedShellComponent, WGAskAcceptedEvent>(OnAccepted);
        SubscribeLocalEvent<WGSharedShellComponent, EnterStasisActionEvent>(OnEntered, after: [typeof(StasisSystem)]);
        SubscribeLocalEvent<WGSharedShellComponent, ExitStasisActionEvent>(OnExited);
        SubscribeLocalEvent<WGSharedShellComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<WGSharedShellComponent, EntityTerminatingEvent>(OnTerminating);
        SubscribeLocalEvent<WGSharedShellComponent, PolymorphedEvent>(OnPolymorphed);
        SubscribeLocalEvent<WGSharedShellComponent, EntGotInsertedIntoContainerMessage>(OnPackedAway);
        SubscribeLocalEvent<WGSharedShellComponent, ContainerRelayMovementEntityEvent>(OnGuestStep);
        SubscribeLocalEvent<WGSharedShellComponent, EntRemovedFromContainerMessage>(OnGuestRemoved);
        SubscribeLocalEvent<WGSharedShellComponent, GetVerbsEvent<AlternativeVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGSharedShellComponent, WGPullFromShellDoAfterEvent>(OnPulled);
        SubscribeLocalEvent<WGShellHostComponent, BeforeDamageChangedEvent>(OnBeforeDamage);
        SubscribeLocalEvent<WGShellHostComponent, DamageChangedEvent>(OnDamaged);
        SubscribeLocalEvent<WGShellHostComponent, GetBlurEvent>(OnGetHostBlur);
        SubscribeLocalEvent<WGShellGuestComponent, GetBlurEvent>(OnGetGuestBlur);
        SubscribeLocalEvent<WGShellGuestComponent, WGLeaveShellAlertEvent>(OnLeaveClicked);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _next)
            return;

        _next = _timing.CurTime + Interval;
        _opened.Clear();
        var query = EntityQueryEnumerator<WGShellHostComponent>();
        while (query.MoveNext(out var uid, out var host))
        {
            // The exit event lets the guest out. This is for a shell that ends without one.
            if (!TryComp<StasisComponent>(uid, out var stasis) || !stasis.IsInStasis)
                _opened.Add(uid);
            else
                Chill(uid, host.Guest, (float) Interval.TotalSeconds);
        }

        foreach (var uid in _opened)
        {
            LetOut(uid);
        }
    }

    /// <summary>Whoever is carried is asked before the shell closes. Pressing again while they think it over leaves them out.</summary>
    private void OnActionAttempt(Entity<WGSharedShellActionComponent> ent, ref ActionAttemptEvent args)
    {
        var user = args.User;
        if (args.Cancelled)
            return;

        if (HasComp<WGShellGuestComponent>(user))
        {
            args.Cancelled = true;
            _popup.PopupEntity(Loc.GetString("wg-shared-shell-already-in-one"), user, user);
            return;
        }

        if (!TryComp<WGSharedShellComponent>(user, out var shell) || !_actions.TryGetActionData(ent, out var action, false)
            || action.Cooldown is { } wait && wait.End > _timing.CurTime || !_blocker.CanInteract(user, null))
            return;

        var asked = shell.Asked;
        shell.Asked = null;
        shell.Guest = null;
        shell.Agreed = false;
        if (!TryComp<CarryingComponent>(user, out var carrying) || TerminatingOrDeleted(carrying.Carried))
            return;

        var guest = carrying.Carried;
        var rested = IsRested(guest);
        if (rested && !IsAwake(guest))
        {
            shell.Guest = guest;
            return;
        }

        if (asked == guest && _timing.CurTime < shell.AskedUntil)
        {
            if (_timing.CurTime >= shell.AskedUntil - shell.AskTime + DoublePress)
            {
                _ask.TryWithdraw(user, guest, shell.AskAlert);
                return;
            }

            shell.Asked = guest;
            args.Cancelled = true;
            return;
        }

        args.Cancelled = true;
        shell.Asked = guest;
        shell.AskedUntil = _timing.CurTime + shell.AskTime;
        if (!rested)
        {
            _popup.PopupEntity(Loc.GetString("wg-shared-shell-not-rested", ("guest", Identity.Entity(guest, EntityManager))), user, user);
            return;
        }

        if (!_ask.TryAsk(user, guest, shell.AskAlert, shell.AskTime))
        {
            // They have just let a question go, or think about someone else's. The next press still goes in alone.
            _popup.PopupEntity(Loc.GetString("wg-shared-shell-no-answer", ("guest", Identity.Entity(guest, EntityManager))), user, user);
            return;
        }

        _popup.PopupEntity(Loc.GetString("wg-shared-shell-ask-self", ("guest", Identity.Entity(guest, EntityManager))), user, user);
        _popup.PopupEntity(Loc.GetString("wg-shared-shell-ask-guest", ("avali", Identity.Entity(user, EntityManager))), user, guest, PopupType.Medium);
    }

    private void OnAccepted(Entity<WGSharedShellComponent> ent, ref WGAskAcceptedEvent args)
    {
        if (args.Alert != ent.Comp.AskAlert || ent.Comp.Asked != args.Asked)
            return;

        ent.Comp.Asked = null;
        if (!IsCarrying(ent, args.Asked) || !_blocker.CanInteract(ent, null) || HasComp<StasisFrozenComponent>(ent))
        {
            _popup.PopupEntity(Loc.GetString("wg-shared-shell-cannot", ("avali", Identity.Entity(ent, EntityManager))), ent, args.Asked);
            return;
        }

        ent.Comp.Guest = args.Asked;
        ent.Comp.Agreed = true;
        RaiseLocalEvent(ent, new PrepareStasisActionEvent());
    }

    /// <summary>The shell has closed.</summary>
    private void OnEntered(Entity<WGSharedShellComponent> ent, ref EnterStasisActionEvent args)
    {
        var guest = ent.Comp.Guest;
        ent.Comp.Guest = null;
        if (!TryComp<StasisComponent>(ent, out var stasis) || !stasis.IsInStasis)
            return;

        EnsureComp<WGShellRestComponent>(ent).Inside = true;
        if (guest is not { } uid || !IsCarrying(ent, uid) || !IsRested(uid))
            return;

        // Someone who came round as the shell was closing was never asked.
        if (!ent.Comp.Agreed && IsAwake(uid))
        {
            _popup.PopupEntity(Loc.GetString("wg-shared-shell-woke"), uid, uid);
            return;
        }

        TakeIn(ent, uid);
    }

    private bool TakeIn(Entity<WGSharedShellComponent> ent, EntityUid guest)
    {
        _carrying.DropCarried(ent, guest);
        var slot = _containers.EnsureContainer<ContainerSlot>(ent, ContainerId);
        if (!_containers.Insert(guest, slot))
            return false;

        EnsureComp<WGShellHostComponent>(ent).Guest = guest;
        EnsureComp<WGShellRestComponent>(guest).Inside = true;
        var inside = EnsureComp<WGShellGuestComponent>(guest);
        inside.Host = ent;
        inside.StepsOutFrom = _timing.CurTime + DoublePress;

        if (HasComp<WoundHostComponent>(guest))
        {
            EnsureComp<WolfmedBleedHeldComponent>(guest);
            _stasis.RefreshBleeding(guest);
        }

        _blur.UpdateBlurMagnitude(ent.Owner);
        _blur.UpdateBlurMagnitude(guest);
        _alerts.ShowAlert(guest, ent.Comp.InsideAlert);
        _popup.PopupEntity(Loc.GetString("wg-shared-shell-in-guest"), guest, guest, PopupType.Medium);
        return true;
    }

    private void OnExited(Entity<WGSharedShellComponent> ent, ref ExitStasisActionEvent args)
    {
        ent.Comp.Guest = null;
        StartRest(ent, ent.Comp);
        LetOut(ent);
    }

    /// <summary>Counts the wait from when someone leaves a shell.</summary>
    private void StartRest(EntityUid uid, WGSharedShellComponent shell)
    {
        if (!TryComp<WGShellRestComponent>(uid, out var rest) || !rest.Inside)
            return;

        rest.Inside = false;
        rest.Until = _timing.CurTime + shell.RestTime;
    }

    private bool IsRested(EntityUid uid)
    {
        return !TryComp<WGShellRestComponent>(uid, out var rest) || !rest.Inside && _timing.CurTime >= rest.Until;
    }

    private void OnShutdown(Entity<WGSharedShellComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            LetOut(ent);
    }

    /// <summary>The Avali is being deleted: out with the guest before everything inside goes too.</summary>
    private void OnTerminating(Entity<WGSharedShellComponent> ent, ref EntityTerminatingEvent args)
    {
        // With the whole ship or map going there is nowhere left to put anyone.
        if (HasComp<WGShellHostComponent>(ent) && !TerminatingOrDeleted(Transform(ent).ParentUid))
            LetOut(ent);
    }

    /// <summary>The old body has gone to a paused map by now, so the guest is put down by the new one.</summary>
    private void OnPolymorphed(Entity<WGSharedShellComponent> ent, ref PolymorphedEvent args)
    {
        if (!TerminatingOrDeleted(args.NewEntity))
            LetOut(ent, Transform(args.NewEntity).Coordinates);
    }

    /// <summary>Someone has put the shell in a bag or a locker. The guest is left outside.</summary>
    private void OnPackedAway(Entity<WGSharedShellComponent> ent, ref EntGotInsertedIntoContainerMessage args)
    {
        if (HasComp<WGShellHostComponent>(ent))
            LetOut(ent, _transform.GetMoverCoordinates(args.Container.Owner));
    }

    private void OnGuestStep(Entity<WGSharedShellComponent> ent, ref ContainerRelayMovementEntityEvent args)
    {
        if (TryComp<WGShellGuestComponent>(args.Entity, out var guest) && guest.Host == ent.Owner && _timing.CurTime >= guest.StepsOutFrom)
            LetOut(ent);
    }

    private void OnLeaveClicked(Entity<WGShellGuestComponent> ent, ref WGLeaveShellAlertEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        LetOut(ent.Comp.Host);
    }

    /// <summary>Sets a shell's guest down on the floor beside it, or at the given place. The shell stays closed.</summary>
    public void LetOut(EntityUid host, EntityCoordinates? where = null)
    {
        if (!_containers.TryGetContainer(host, ContainerId, out var slot))
            return;

        foreach (var guest in slot.ContainedEntities.ToArray())
        {
            if (!TerminatingOrDeleted(guest))
                _containers.Remove(guest, slot, force: true, destination: where);
        }
    }

    /// <summary>However the guest got out, the shell no longer does anything for them.</summary>
    private void OnGuestRemoved(Entity<WGSharedShellComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID != ContainerId)
            return;

        if (!TerminatingOrDeleted(ent) && RemComp<WGShellHostComponent>(ent))
            _blur.UpdateBlurMagnitude(ent.Owner);

        var guest = args.Entity;
        if (TerminatingOrDeleted(guest))
            return;

        RemComp<WGShellGuestComponent>(guest);
        StartRest(guest, ent.Comp);

        // A medical pod they went straight into holds their bleeding too, and that is the pod's to end.
        var held = _containers.TryGetContainingContainer((guest, null, null), out var now) && HasComp<WolfmedBleedHoldContainerComponent>(now.Owner);
        if (!held && RemComp<WolfmedBleedHeldComponent>(guest))
            _stasis.RefreshBleeding(guest);

        _blur.UpdateBlurMagnitude(guest);
        _alerts.ClearAlert(guest, ent.Comp.InsideAlert);
        _popup.PopupEntity(Loc.GetString("wg-shared-shell-out-guest"), guest, guest);
    }

    /// <summary>Each hit is counted by itself, apart from the limbs one blast reaches in the same tick.</summary>
    private void OnBeforeDamage(Entity<WGShellHostComponent> ent, ref BeforeDamageChangedEvent args)
    {
        var blast = args.OriginFlag == DamageableSystem.DamageOriginFlag.Explosion;
        if (blast && ent.Comp.HitIsBlast && ent.Comp.HitTick == _timing.CurTick)
            return;

        ent.Comp.HitTick = _timing.CurTick;
        ent.Comp.HitIsBlast = blast;
        ent.Comp.HitDamage = FixedPoint2.Zero;
    }

    /// <summary>One hit past the limit breaks a shared shell. The hit itself lands whole.</summary>
    private void OnDamaged(Entity<WGShellHostComponent> ent, ref DamageChangedEvent args)
    {
        if (!args.DamageIncreased || args.DamageDelta is not { } delta || !TryComp<WGSharedShellComponent>(ent, out var shell))
            return;

        // Harm that wasn't announced as a hit doesn't add to an old one.
        if (ent.Comp.HitTick != _timing.CurTick)
        {
            ent.Comp.HitTick = _timing.CurTick;
            ent.Comp.HitIsBlast = false;
            ent.Comp.HitDamage = FixedPoint2.Zero;
        }

        foreach (var amount in delta.DamageDict.Values)
        {
            if (amount > FixedPoint2.Zero)
                ent.Comp.HitDamage += amount;
        }

        if (ent.Comp.HitDamage <= shell.BreakDamage)
            return;

        _popup.PopupEntity(Loc.GetString("wg-shared-shell-broken"), ent, PopupType.MediumCaution);
        RaiseLocalEvent(ent, new ExitStasisActionEvent());
    }

    /// <summary>It is as cold inside as an Avali likes it.</summary>
    private void Chill(Entity<WGSharedShellComponent?> host, EntityUid guest, float seconds)
    {
        if (!Resolve(host, ref host.Comp, false) || HasComp<WGSharedShellComponent>(guest) || _mobs.IsDead(guest)
            || !TryComp<TemperatureComponent>(guest, out var temperature))
            return;

        var hurts = temperature.ParentColdDamageThreshold ?? temperature.ColdDamageThreshold;
        var floor = MathF.Max(host.Comp.ChillFloor, hurts + host.Comp.ChillMargin);
        if (temperature.CurrentTemperature <= floor)
            return;

        var colder = MathF.Max(floor, temperature.CurrentTemperature - host.Comp.ChillPerSecond * seconds);
        _temperature.ForceChangeTemperature(guest, colder, temperature);
    }

    private void OnGetVerbs(Entity<WGSharedShellComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || !args.CanComplexInteract || args.User == ent.Owner
            || !TryComp<WGShellHostComponent>(ent, out var host) || IsAwake(host.Guest))
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("wg-shared-shell-pull-verb"),
            Act = () => StartPull(ent, user),
        });
    }

    /// <summary>Starts pulling an unconscious guest out of the shell.</summary>
    public bool StartPull(Entity<WGSharedShellComponent> ent, EntityUid user)
    {
        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, ent.Comp.PullOutTime,
            new WGPullFromShellDoAfterEvent(), ent, target: ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        });
    }

    private void OnPulled(Entity<WGSharedShellComponent> ent, ref WGPullFromShellDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        if (!TryComp<WGShellHostComponent>(ent, out var host))
            return;

        if (IsAwake(host.Guest))
        {
            _popup.PopupEntity(Loc.GetString("wg-shared-shell-pull-awake"), ent, args.User);
            return;
        }

        LetOut(ent);
    }

    private void OnGetHostBlur(Entity<WGShellHostComponent> ent, ref GetBlurEvent args)
    {
        args.Blur += Blur;
    }

    private void OnGetGuestBlur(Entity<WGShellGuestComponent> ent, ref GetBlurEvent args)
    {
        args.Blur += Blur;
    }

    private bool IsCarrying(EntityUid carrier, EntityUid carried)
    {
        return !TerminatingOrDeleted(carried) && TryComp<BeingCarriedComponent>(carried, out var comp) && comp.Carrier == carrier;
    }

    private bool IsAwake(EntityUid uid) => _mobs.IsAlive(uid) && !HasComp<SleepingComponent>(uid);
}
