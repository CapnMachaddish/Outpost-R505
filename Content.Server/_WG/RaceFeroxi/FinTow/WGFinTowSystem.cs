using Content.Server._WG.HeldBreath;
using Content.Server._WG.Liquids;
using Content.Server._WG.PlayerAsk;
using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Shared._Shitmed.Body.Components;
using Content.Shared._WG.Liquids;
using Content.Shared._WG.RaceFeroxi;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Alert;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Body.Components;
using Content.Shared.Cuffs.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Events;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceFeroxi.FinTow;

/// <summary>
/// Towing someone through deep water by the fin. They have to say yes and can let go at any time. It is a pull that also
/// holds them up at the surface, and that never takes them down without air of their own.
/// </summary>
public sealed partial class WGFinTowSystem : EntitySystem
{
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InternalsSystem _internals = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MovementSpeedModifierSystem _movement = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private RespiratorSystem _respirator = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private WGFeroxiBodySystem _body = default!;
    [Dependency] private WGHeldBreathSystem _heldBreath = default!;
    [Dependency] private WGLiquidSystem _water = default!;
    [Dependency] private WGPlayerAskSystem _ask = default!;

    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(0.5);

    /// <summary>How long a change of level may keep the two apart.</summary>
    private static readonly TimeSpan CrossingTime = TimeSpan.FromSeconds(1);

    /// <summary>A held breath has to last at least this long to count as air of their own.</summary>
    private static readonly TimeSpan EnoughBreath = TimeSpan.FromSeconds(30);

    private static readonly SpriteSpecifier VerbIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/anchor.svg.192dpi.png"));

    private readonly List<EntityUid> _checking = new();
    private TimeSpan _nextCheck;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGFinTowComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGFinTowComponent, WGAskAcceptedEvent>(OnAccepted);
        SubscribeLocalEvent<WGFinTowComponent, WGLetGoFinAlertEvent>(OnTowerLetGo);
        SubscribeLocalEvent<WGFinTowComponent, WolfmedBodyHitEvent>(OnTowerHit);
        SubscribeLocalEvent<WGFinTowComponent, PullStoppedMessage>(OnPullStopped);
        SubscribeLocalEvent<WGFinTowComponent, WGSwimCrossAttemptEvent>(OnCross);
        SubscribeLocalEvent<WGFinTowComponent, ComponentShutdown>(OnTowerShutdown);
        SubscribeLocalEvent<WGFinPassengerComponent, WGLetGoFinAlertEvent>(OnPassengerLetGo);
        SubscribeLocalEvent<WGFinPassengerComponent, WolfmedBodyHitEvent>(OnPassengerHit);
        SubscribeLocalEvent<WGFinPassengerComponent, PlayerAttachedEvent>(OnPassengerAttached);
        SubscribeLocalEvent<WGFinPassengerComponent, PlayerDetachedEvent>(OnPassengerDetached);
        SubscribeLocalEvent<WGFinPassengerComponent, ComponentShutdown>(OnPassengerShutdown);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextCheck)
            return;

        _nextCheck = _timing.CurTime + CheckInterval;
        _checking.Clear();
        var query = EntityQueryEnumerator<WGFinPassengerComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            _checking.Add(uid);
        }

        foreach (var uid in _checking)
        {
            if (TryComp<WGFinPassengerComponent>(uid, out var passenger) && TryComp<WGFinTowComponent>(passenger.Tower, out var tower))
                Check((passenger.Tower, tower), (uid, passenger));
        }
    }

    /// <summary>Ends a tow that has nothing to hold it any more, and warns of failing air.</summary>
    private void Check(Entity<WGFinTowComponent> tower, Entity<WGFinPassengerComponent> passenger)
    {
        if (_timing.CurTime < tower.Comp.CrossingUntil)
            return;

        if (!TryComp<PullableComponent>(passenger, out var pulled) || pulled.Puller != tower.Owner || _mobState.IsDead(passenger))
        {
            End(tower, "wg-fin-tow-lost");
            return;
        }

        var helpless = IsHelplessBelow(passenger);
        if (!helpless && (IsCuffed(passenger) || _body.Refusal(tower) != null))
        {
            End(tower, "wg-fin-tow-lost");
            return;
        }

        if (!helpless && (!_body.InDeepWater(tower) || !_body.InDeepWater(passenger)))
        {
            End(tower, "wg-fin-tow-shore");
            return;
        }

        if (!_water.OpenSea(Transform(passenger)) || HasAir(passenger))
        {
            passenger.Comp.Warned = false;
            return;
        }

        if (passenger.Comp.Warned)
            return;

        passenger.Comp.Warned = true;
        _popup.PopupEntity(Loc.GetString("wg-fin-tow-air-low", ("passenger", Identity.Entity(passenger, EntityManager))), passenger, tower, PopupType.LargeCaution);
        _popup.PopupEntity(Loc.GetString("wg-fin-tow-air-low-self"), passenger, passenger, PopupType.LargeCaution);
    }

    private void OnGetVerbs(Entity<WGFinTowComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || args.Target == args.User)
            return;

        var target = args.Target;
        if (ent.Comp.Passenger == target)
        {
            args.Verbs.Add(new InnateVerb
            {
                Text = Loc.GetString("wg-fin-tow-verb-end"),
                Icon = VerbIcon,
                Act = () => LetGo(ent),
            });
            return;
        }

        // Shown for everyone who swims, played or not, so that it tells nobody which is which.
        if (ent.Comp.Passenger != null || !HasComp<HumanoidAppearanceComponent>(target) || !_body.InDeepWater(ent) || !_body.InDeepWater(target))
            return;

        args.Verbs.Add(new InnateVerb
        {
            Text = Loc.GetString("wg-fin-tow-verb"),
            Message = Loc.GetString("wg-fin-tow-verb-message"),
            Icon = VerbIcon,
            Act = () => TryOffer(ent, target),
        });
    }

    /// <summary>Asks a swimmer whether they want to take hold, or says why not.</summary>
    public bool TryOffer(Entity<WGFinTowComponent> ent, EntityUid target)
    {
        if (Refusal(ent, target) is { } refusal)
        {
            _body.Tell(ent, refusal);
            return false;
        }

        if (!_ask.TryAsk(ent, target, ent.Comp.OfferAlert, ent.Comp.OfferTime))
        {
            _body.Tell(ent, "wg-fin-tow-asked");
            return false;
        }

        _popup.PopupEntity(Loc.GetString("wg-fin-tow-offer-self", ("target", Identity.Entity(target, EntityManager))), target, ent);
        _popup.PopupEntity(Loc.GetString("wg-fin-tow-offer", ("user", Identity.Entity(ent, EntityManager))), ent, target, PopupType.Medium);
        return true;
    }

    private void OnAccepted(Entity<WGFinTowComponent> ent, ref WGAskAcceptedEvent args)
    {
        if (args.Alert != ent.Comp.OfferAlert)
            return;

        var passenger = args.Asked;
        if (Refusal(ent, passenger) != null || !_pulling.TryStartPull(ent, passenger))
        {
            _body.Tell(passenger, "wg-fin-tow-gone");
            return;
        }

        ent.Comp.Passenger = passenger;
        ent.Comp.CrossingUntil = TimeSpan.Zero;
        var hold = EnsureComp<WGFinPassengerComponent>(passenger);
        hold.Tower = ent;
        hold.User = CompOrNull<ActorComponent>(passenger)?.PlayerSession.UserId;

        var load = EnsureComp<WGSwimTowComponent>(ent);
        load.Speed = ent.Comp.Speed;
        load.Effort = ent.Comp.Effort;
        Dirty(ent, load);
        var support = EnsureComp<WGSwimTowComponent>(passenger);
        support.HeldUp = true;
        Dirty(passenger, support);

        _movement.RefreshMovementSpeedModifiers(ent);
        _alerts.ShowAlert(ent, ent.Comp.HoldAlert);
        _alerts.ShowAlert(passenger, ent.Comp.HoldAlert);
        _popup.PopupEntity(Loc.GetString("wg-fin-tow-start", ("passenger", Identity.Entity(passenger, EntityManager))), passenger, ent);
        _body.Tell(passenger, "wg-fin-tow-start-self");
    }

    /// <summary>What keeps the two from a tow, as the swimmer is told it.</summary>
    private LocId? Refusal(Entity<WGFinTowComponent> ent, EntityUid target)
    {
        if (_body.Refusal(ent) is { } refusal)
            return refusal;

        if (!_body.InDeepWater(ent))
            return "wg-fin-tow-no-water";

        if (HasComp<WGSwimTowComponent>(ent))
            return "wg-fin-tow-busy";

        if (!_hands.TryGetEmptyHand(ent, out _))
            return "wg-fin-tow-no-hand";

        if (target == ent.Owner || TerminatingOrDeleted(target) || HasComp<WGSwimTowComponent>(target) || !_body.InDeepWater(target)
            || _body.Refusal(target) != null || Transform(target).ParentUid != Transform(ent).ParentUid || _pulling.IsPulled(target)
            || !_interaction.InRangeUnobstructed(ent.Owner, target, ent.Comp.Range))
            return "wg-fin-tow-cant-hold";

        return null;
    }

    private void OnTowerLetGo(Entity<WGFinTowComponent> ent, ref WGLetGoFinAlertEvent args)
    {
        if (args.Handled || ent.Comp.Passenger == null)
            return;

        args.Handled = true;
        LetGo(ent);
    }

    /// <summary>Lets go of the passenger, unless that leaves them helpless below the surface.</summary>
    private void LetGo(Entity<WGFinTowComponent> ent)
    {
        if (ent.Comp.Passenger is { } passenger && IsHelplessBelow(passenger))
            _body.Tell(ent, "wg-fin-tow-helpless", PopupType.MediumCaution);
        else
            End(ent, "wg-fin-tow-let-go");
    }

    private void OnPassengerLetGo(Entity<WGFinPassengerComponent> ent, ref WGLetGoFinAlertEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        EndFor(ent, "wg-fin-tow-let-go");
    }

    private void OnTowerHit(Entity<WGFinTowComponent> ent, ref WolfmedBodyHitEvent args)
    {
        if (ent.Comp.Passenger is { } passenger && !IsHelplessBelow(passenger))
            End(ent, "wg-fin-tow-hit");
    }

    private void OnPassengerHit(Entity<WGFinPassengerComponent> ent, ref WolfmedBodyHitEvent args)
    {
        if (!IsHelplessBelow(ent))
            EndFor(ent, "wg-fin-tow-hit");
    }

    /// <summary>Someone else in the body hasn't agreed to be towed.</summary>
    private void OnPassengerAttached(Entity<WGFinPassengerComponent> ent, ref PlayerAttachedEvent args)
    {
        ent.Comp.Away = false;
        if (args.Player.UserId != ent.Comp.User)
            EndFor(ent, "wg-fin-tow-let-go");
    }

    private void OnPassengerDetached(Entity<WGFinPassengerComponent> ent, ref PlayerDetachedEvent args)
    {
        ent.Comp.Away = true;
    }

    /// <summary>The passenger moves or is pulled off. A change of level ends every pull too, and the tow outlasts that.</summary>
    private void OnPullStopped(Entity<WGFinTowComponent> ent, ref PullStoppedMessage args)
    {
        if (args.PulledUid != ent.Comp.Passenger)
            return;

        var crossing = _timing.CurTime < ent.Comp.CrossingUntil && Transform(ent).MapUid != Transform(args.PulledUid).MapUid;
        if (!crossing)
            End(ent, "wg-fin-tow-let-go");
    }

    /// <summary>Up is always fine. Down needs a passenger who has air there, and who could still let go.</summary>
    private void OnCross(Entity<WGFinTowComponent> ent, ref WGSwimCrossAttemptEvent args)
    {
        if (args.Cancelled || ent.Comp.Passenger is not { } passenger)
            return;

        if (!args.Ascending && (!TryComp<WGFinPassengerComponent>(passenger, out var hold) || hold.Away || _body.Refusal(passenger) != null || !HasAir(passenger)))
        {
            args.Cancelled = true;
            _popup.PopupEntity(Loc.GetString("wg-fin-tow-no-air", ("passenger", Identity.Entity(passenger, EntityManager))), passenger, ent, PopupType.MediumCaution);
            return;
        }

        ent.Comp.CrossingUntil = _timing.CurTime + CrossingTime;
    }

    private void OnTowerShutdown(Entity<WGFinTowComponent> ent, ref ComponentShutdown args)
    {
        End(ent, "wg-fin-tow-lost");
    }

    private void OnPassengerShutdown(Entity<WGFinPassengerComponent> ent, ref ComponentShutdown args)
    {
        EndFor(ent, "wg-fin-tow-lost");
    }

    private void EndFor(Entity<WGFinPassengerComponent> passenger, LocId reason)
    {
        if (TryComp<WGFinTowComponent>(passenger.Comp.Tower, out var tower) && tower.Passenger == passenger.Owner)
            End((passenger.Comp.Tower, tower), reason);
    }

    /// <summary>Ends the tow and the pull with it, and tells both why.</summary>
    public void End(Entity<WGFinTowComponent> ent, LocId reason)
    {
        if (ent.Comp.Passenger is not { } passenger)
            return;

        // First, since what follows ends the pull, and that ends the tow.
        ent.Comp.Passenger = null;
        if (TryComp<PullableComponent>(passenger, out var pulled) && pulled.Puller == ent.Owner)
            _pulling.TryStopPull(passenger, pulled);

        foreach (var uid in new[] { ent.Owner, passenger })
        {
            if (TerminatingOrDeleted(uid))
                continue;

            RemComp<WGSwimTowComponent>(uid);
            RemComp<WGFinPassengerComponent>(uid);
            _movement.RefreshMovementSpeedModifiers(uid);
            _alerts.ClearAlert(uid, ent.Comp.HoldAlert);
            _body.Tell(uid, reason);
        }
    }

    /// <summary>Whether someone can breathe below the surface for more than a moment: gills, a tank, a long breath, or no need to.</summary>
    public bool HasAir(EntityUid uid)
    {
        if (!HasComp<RespiratorComponent>(uid) || HasComp<BreathingImmunityComponent>(uid) || _heldBreath.TimeLeft(uid) >= EnoughBreath)
            return true;

        if (TryComp<InternalsComponent>(uid, out var internals) && _internals.AreInternalsWorking(internals))
            return TryComp<GasTankComponent>(internals.GasTankEntity, out var tank) && !tank.IsLowPressure && CanBreatheFrom(uid, tank);

        var water = new GasMixture(Atmospherics.BreathVolume) { Temperature = Atmospherics.T20C };
        water.SetMoles(Gas.WaterVapor, 0.021f);
        return _respirator.CanMetabolizeGas((uid, null), water);
    }

    /// <summary>Whether one breath from the tank, as its valve is set, is good for this body's lungs. It takes nothing out of the tank.</summary>
    private bool CanBreatheFrom(EntityUid uid, GasTankComponent tank)
    {
        var moles = tank.OutputPressure * Atmospherics.BreathVolume / (Atmospherics.R * tank.Air.Temperature);
        var breath = new GasMixture(tank.Air).Remove(moles);
        breath.Volume = Atmospherics.BreathVolume;
        return _respirator.CanMetabolizeGas((uid, null), breath);
    }

    /// <summary>
    /// Whether someone in the open water below can't act, and so can't get up by themselves. The tow holds until they are at
    /// the surface.
    /// </summary>
    private bool IsHelplessBelow(EntityUid uid)
    {
        return !TerminatingOrDeleted(uid) && !_mobState.IsDead(uid) && _water.OpenSea(Transform(uid)) && _body.Refusal(uid) != null;
    }

    private bool IsCuffed(EntityUid uid)
    {
        return TryComp<CuffableComponent>(uid, out var cuffs) && cuffs.CuffedHandCount > 0;
    }
}
