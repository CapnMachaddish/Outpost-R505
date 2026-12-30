using System.Diagnostics.CodeAnalysis;
using Content.Server._WG.PlayerAsk;
using Content.Shared._WG.MeleeCombat;
using Content.Shared._WG.RaceOni.Breath;
using Content.Shared._WG.RaceOni.Feats;
using Content.Shared._WG.RaceOni.OpenHands;
using Content.Shared._WG.RaceOni.ThrowMe;
using Content.Shared._WG.RMCCore.Tackle;
using Content.Shared.ActionBlocker;
using Content.Shared.Alert;
using Content.Shared.Damage.Components;
using Content.Shared.DoAfter;
using Content.Shared.Hands;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceOni.ThrowMe;

/// <summary>
/// An Oni lifts a friend who agreed to it, aims for all to see, and lets go. Either can call it off until then, and a
/// shove or a heavy blow does. Where the way leads over open space the friend is asked again, with a word on their suit.
/// </summary>
public sealed partial class WGOniThrowSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedVirtualItemSystem _virtual = default!;
    [Dependency] private WGMoveRulesSystem _rules = default!;
    [Dependency] private WGOniBreathSystem _breath = default!;
    [Dependency] private WGOniFeatSystem _feats = default!;
    [Dependency] private WGOniFlightSystem _flight = default!;
    [Dependency] private WGOniStrengthSystem _strength = default!;
    [Dependency] private WGPlayerAskSystem _ask = default!;

    /// <summary>How far the shown spot can wander before the aim has to settle again, in tiles.</summary>
    private const float Wander = 1.5f;

    /// <summary>How far a friend can be pushed off the hands that hold them before they are put back up, in tiles.</summary>
    private const float Slack = 0.1f;

    private static readonly ProtoId<AlertPrototype> LiftingAlert = "WGOniLifting";
    private static readonly ProtoId<AlertPrototype> LiftedAlert = "WGOniLifted";
    private static readonly SpriteSpecifier VerbIcon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_WG/FontAwesome/Solid/arrow-up.svg.192dpi.png"));

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGOniThrowerComponent, GetVerbsEvent<InnateVerb>>(OnOwnVerbs);
        SubscribeLocalEvent<WGOniThrowerComponent, GetVerbsEvent<Verb>>(OnVerbsFromOthers);
        SubscribeLocalEvent<WGOniThrowerComponent, WGAskAcceptedEvent>(OnFriendAnswered);
        SubscribeLocalEvent<WGOniThrowWishComponent, WGAskAcceptedEvent>(OnThrowerAnswered);
        SubscribeLocalEvent<WGOniThrowerComponent, WGOniLiftDoAfterEvent>(OnLifted);
        SubscribeLocalEvent<WGOniLiftingComponent, WGOniPutDownAlertEvent>(OnPutDown);
        SubscribeLocalEvent<WGOniLiftedComponent, WGOniPutDownAlertEvent>(OnGetDown);
        SubscribeLocalEvent<WGOniLiftingComponent, VirtualItemDeletedEvent>(OnHandFreed);
        SubscribeLocalEvent<WGOniLiftingComponent, CMDisarmEvent>(OnShoved);
        SubscribeLocalEvent<WGOniLiftingComponent, WGMeleeLandedEvent>(OnBlow);
        SubscribeLocalEvent<WGOniLiftingComponent, PlayerDetachedEvent>(OnThrowerDetached);
        SubscribeLocalEvent<WGOniLiftedComponent, PlayerDetachedEvent>(OnFriendDetached);
        SubscribeNetworkEvent<WGOniThrowAimEvent>(OnAim);
        SubscribeNetworkEvent<WGOniThrowReleaseEvent>(OnRelease);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var lifting = EntityQueryEnumerator<WGOniLiftingComponent, WGOniThrowerComponent>();
        while (lifting.MoveNext(out var uid, out var comp, out var thrower))
        {
            if (!CanStay((uid, comp), now))
                PutDown((uid, comp));
            else
                Follow((uid, comp), thrower, now);
        }

        var lifted = EntityQueryEnumerator<WGOniLiftedComponent>();
        while (lifted.MoveNext(out var uid, out var comp))
        {
            if (TerminatingOrDeleted(comp.Thrower) || Paused(comp.Thrower) || CompOrNull<WGOniLiftingComponent>(comp.Thrower)?.Friend != uid)
                SetFree(uid);
        }
    }

    #region Asking

    private void OnOwnVerbs(Entity<WGOniThrowerComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        var friend = args.Target;
        if (!args.CanInteract || !args.CanAccess || friend == ent.Owner || !HasComp<HumanoidAppearanceComponent>(friend))
            return;

        args.Verbs.Add(new InnateVerb
        {
            Act = () => TryOffer(ent, friend),
            Text = Loc.GetString("wg-oni-throw-verb-offer"),
            Message = Loc.GetString("wg-oni-throw-verb-offer-desc"),
            Icon = VerbIcon,
        });
    }

    /// <summary>An Oni who hides who they are isn't given away by it.</summary>
    private void OnVerbsFromOthers(Entity<WGOniThrowerComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        var user = args.User;
        if (!args.CanInteract || !args.CanAccess || user == ent.Owner || !HasComp<HumanoidAppearanceComponent>(user) || !_strength.IsPlain(ent))
            return;

        args.Verbs.Add(new Verb
        {
            Act = () => TryWish(ent, user),
            Text = Loc.GetString("wg-oni-throw-verb-wish"),
            Message = Loc.GetString("wg-oni-throw-verb-wish-desc"),
            Icon = VerbIcon,
        });
    }

    /// <summary>An Oni offers someone beside them a throw.</summary>
    public bool TryOffer(Entity<WGOniThrowerComponent> ent, EntityUid friend)
    {
        if (!CanLift(ent, friend, out var reason))
        {
            _popup.PopupEntity(Loc.GetString(reason, ("target", Identity.Entity(friend, EntityManager))), ent, ent);
            return false;
        }

        if (!_ask.TryAsk(ent, friend, ent.Comp.Offer, ent.Comp.OfferTime))
        {
            _popup.PopupEntity(Loc.GetString("wg-oni-throw-asked", ("target", Identity.Entity(friend, EntityManager))), ent, ent);
            return false;
        }

        _popup.PopupEntity(Loc.GetString("wg-oni-throw-offered", ("user", Identity.Entity(ent, EntityManager)), ("target", Identity.Entity(friend, EntityManager))),
            ent, PopupType.Medium);
        return true;
    }

    /// <summary>Someone asks an Oni beside them to throw them.</summary>
    public bool TryWish(Entity<WGOniThrowerComponent> ent, EntityUid friend)
    {
        // Why the Oni can't is theirs to know. Only what is wrong with the friend is said.
        if (FriendRefusal(ent, friend) is { } reason)
        {
            _popup.PopupEntity(Loc.GetString(reason, ("target", friend)), friend, friend);
            return false;
        }

        if (!_ask.TryAsk(friend, ent, ent.Comp.Wish, ent.Comp.OfferTime))
        {
            _popup.PopupEntity(Loc.GetString("wg-oni-throw-asked", ("target", Identity.Entity(ent, EntityManager))), friend, friend);
            return false;
        }

        EnsureComp<WGOniThrowWishComponent>(friend).Thrower = ent;
        _popup.PopupEntity(Loc.GetString("wg-oni-throw-wished", ("user", Identity.Entity(friend, EntityManager)), ("target", Identity.Entity(ent, EntityManager))),
            friend, PopupType.Medium);
        return true;
    }

    private void OnFriendAnswered(Entity<WGOniThrowerComponent> ent, ref WGAskAcceptedEvent args)
    {
        if (args.Alert == ent.Comp.Offer)
        {
            TryStart(ent, args.Asked);
            return;
        }

        if ((args.Alert == ent.Comp.SpaceSealed || args.Alert == ent.Comp.SpaceBare)
            && TryComp<WGOniLiftingComponent>(ent, out var lifting) && lifting.Friend == args.Asked && lifting.Asking is { } until && _timing.CurTime < until)
            Go((ent.Owner, lifting), ent.Comp, warned: true);
    }

    private void OnThrowerAnswered(Entity<WGOniThrowWishComponent> ent, ref WGAskAcceptedEvent args)
    {
        var thrower = ent.Comp.Thrower;
        if (args.Asked != thrower || !TryComp<WGOniThrowerComponent>(thrower, out var comp) || args.Alert != comp.Wish)
            return;

        RemComp<WGOniThrowWishComponent>(ent);
        TryStart((thrower, comp), ent);
    }

    #endregion

    #region Lifting

    /// <summary>Begins to lift someone who agreed to it.</summary>
    private void TryStart(Entity<WGOniThrowerComponent> ent, EntityUid friend)
    {
        if (!CanLift(ent, friend, out var reason))
        {
            _popup.PopupEntity(Loc.GetString(reason, ("target", Identity.Entity(friend, EntityManager))), ent, ent);
            return;
        }

        var args = new DoAfterArgs(EntityManager, ent, ent.Comp.LiftTime, new WGOniLiftDoAfterEvent(), ent, friend)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
            MultiplyDelay = false,
        };

        if (_doAfter.TryStartDoAfter(args))
            _popup.PopupEntity(Loc.GetString("wg-oni-throw-lifting", ("user", Identity.Entity(ent, EntityManager)), ("target", Identity.Entity(friend, EntityManager))),
                ent, PopupType.Medium);
    }

    private void OnLifted(Entity<WGOniThrowerComponent> ent, ref WGOniLiftDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target is not { } friend)
            return;

        args.Handled = true;
        if (!CanLift(ent, friend, out var reason))
        {
            _popup.PopupEntity(Loc.GetString(reason, ("target", Identity.Entity(friend, EntityManager))), ent, ent);
            return;
        }

        if (!_feats.TryBegin(ent, rooted: true, partner: friend))
            return;

        if (!_feats.TryBegin(friend, rooted: true, partner: ent))
        {
            _feats.End(ent);
            return;
        }

        if (!_virtual.TrySpawnVirtualItemInHand(friend, ent) || !_virtual.TrySpawnVirtualItemInHand(friend, ent))
        {
            _virtual.DeleteInHandsMatching(ent, friend);
            _feats.End(ent);
            _feats.End(friend);
            return;
        }

        // Whoever or whatever they dragged stays behind.
        if (CompOrNull<PullerComponent>(friend)?.Pulling is { } dragged && TryComp<PullableComponent>(dragged, out var pullable))
            _pulling.TryStopPull(dragged, pullable);

        // On the Oni's own spot, which is free for a body to be on.
        _transform.SetCoordinates(friend, Transform(ent).Coordinates);
        AddComp<WGOniLiftedComponent>(friend).Thrower = ent;
        AddComp(ent, new WGOniLiftingComponent { Friend = friend, DownAt = _timing.CurTime + ent.Comp.HoldTime });
        _alerts.ShowAlert(ent, LiftingAlert);
        _alerts.ShowAlert(friend, LiftedAlert);
        _audio.PlayPvs(ent.Comp.LiftSound, ent);
        _popup.PopupEntity(Loc.GetString("wg-oni-throw-lifted", ("user", Identity.Entity(ent, EntityManager)), ("target", Identity.Entity(friend, EntityManager))),
            ent, PopupType.Medium);
    }

    /// <summary>Whether an Oni can lift this person now, and if not, the line that says why.</summary>
    private bool CanLift(Entity<WGOniThrowerComponent> ent, EntityUid friend, [NotNullWhen(false)] out string? reason)
    {
        if (!_strength.CanBegin(ent, 0f, out reason))
            return false;

        if (_breath.Count(ent) < 1 && TryComp<StaminaComponent>(ent, out var stamina) && stamina.StaminaDamage + ent.Comp.Stamina >= stamina.CritThreshold)
            reason = "wg-oni-refuse-tired";
        else if (_strength.IsHeldByOthers(ent))
            reason = "wg-oni-refuse-busy";
        else
            reason = FriendRefusal(ent, friend);

        return reason == null;
    }

    private string? FriendRefusal(EntityUid thrower, EntityUid friend)
    {
        if (!IsWilling(friend) || HasComp<WGOniFeatComponent>(friend) || _strength.IsHeldByOthers(friend)
            || !_interaction.InRangeUnobstructed(thrower, friend, CompOrNull<WGOniThrowerComponent>(thrower)?.Reach ?? 0f))
            return "wg-oni-throw-refuse-friend";

        if (_strength.HasPassenger(friend))
            return "wg-oni-throw-refuse-load";

        if (_flight.IsTired(friend))
            return "wg-oni-throw-refuse-again";

        var heaviest = CompOrNull<WGOpenHandsComponent>(thrower)?.MaxMass ?? 1f;
        if (TryComp<PhysicsComponent>(thrower, out var own) && TryComp<PhysicsComponent>(friend, out var body) && body.Mass > own.Mass * heaviest)
            return "wg-oni-throw-refuse-heavy";

        // Cuffed, asleep, hurt, in someone else's grip, floating or moved just now.
        return _rules.CanMove(thrower, friend) ? null : "wg-oni-throw-refuse-friend";
    }

    /// <summary>Whether someone is awake and free enough to have agreed to anything.</summary>
    private bool IsWilling(EntityUid friend)
    {
        return !TerminatingOrDeleted(friend) && _mobState.IsAlive(friend) && _blocker.CanInteract(friend, null);
    }

    private bool CanStay(Entity<WGOniLiftingComponent> ent, TimeSpan now)
    {
        var friend = ent.Comp.Friend;
        return now < ent.Comp.DownAt && _strength.CanKeep(ent) && !_strength.IsHeldByOthers(ent) && IsWilling(friend) && !_strength.IsHeldByOthers(friend)
               && !_strength.HasPassenger(friend) && _rules.CanMove(ent, friend) && HasComp<WGOniLiftedComponent>(friend) && Transform(friend).MapUid == Transform(ent).MapUid;
    }

    /// <summary>The friend stands where the Oni stands again, and both are free.</summary>
    public void PutDown(Entity<WGOniLiftingComponent> ent, string reason = "wg-oni-throw-put-down")
    {
        var friend = ent.Comp.Friend;
        Free(ent);
        if (TerminatingOrDeleted(ent))
            return;

        _popup.PopupEntity(Loc.GetString(reason, ("user", Identity.Entity(ent, EntityManager)),
            ("target", TerminatingOrDeleted(friend) ? ent.Owner : Identity.Entity(friend, EntityManager))), ent, PopupType.Medium);
    }

    /// <summary>Ends the hold for both, with nothing said.</summary>
    private void Free(Entity<WGOniLiftingComponent> ent)
    {
        var friend = ent.Comp.Friend;
        Withdraw(ent);
        // This goes first, so the empty hands don't come back here.
        RemComp<WGOniLiftingComponent>(ent);
        SetFree(friend);
        if (TerminatingOrDeleted(ent))
            return;

        _feats.End(ent);
        _virtual.DeleteInHandsMatching(ent, friend);
        _alerts.ClearAlert(ent, LiftingAlert);
    }

    private void SetFree(EntityUid friend)
    {
        if (!RemComp<WGOniLiftedComponent>(friend) || TerminatingOrDeleted(friend))
            return;

        _feats.End(friend);
        _alerts.ClearAlert(friend, LiftedAlert);
    }

    private void OnPutDown(Entity<WGOniLiftingComponent> ent, ref WGOniPutDownAlertEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        PutDown(ent);
    }

    private void OnGetDown(Entity<WGOniLiftedComponent> ent, ref WGOniPutDownAlertEvent args)
    {
        if (args.Handled || !TryComp<WGOniLiftingComponent>(ent.Comp.Thrower, out var lifting))
            return;

        args.Handled = true;
        PutDown((ent.Comp.Thrower, lifting));
    }

    private void OnHandFreed(Entity<WGOniLiftingComponent> ent, ref VirtualItemDeletedEvent args)
    {
        if (args.User == ent.Owner && args.BlockingEntity == ent.Comp.Friend)
            PutDown(ent);
    }

    /// <summary>Every shove asks this first, a tackle or not, so one that is only tried counts.</summary>
    private void OnShoved(Entity<WGOniLiftingComponent> ent, ref CMDisarmEvent args)
    {
        PutDown(ent, "wg-oni-throw-dropped");
    }

    private void OnBlow(Entity<WGOniLiftingComponent> ent, ref WGMeleeLandedEvent args)
    {
        if (args.Heavy)
            PutDown(ent, "wg-oni-throw-dropped");
    }

    private void OnThrowerDetached(Entity<WGOniLiftingComponent> ent, ref PlayerDetachedEvent args)
    {
        PutDown(ent);
    }

    private void OnFriendDetached(Entity<WGOniLiftedComponent> ent, ref PlayerDetachedEvent args)
    {
        if (TryComp<WGOniLiftingComponent>(ent.Comp.Thrower, out var lifting))
            PutDown((ent.Comp.Thrower, lifting));
    }

    #endregion

    #region Aiming

    private void OnAim(WGOniThrowAimEvent args, EntitySessionEventArgs session)
    {
        Point(session.SenderSession.AttachedEntity, args.At, false);
    }

    private void OnRelease(WGOniThrowReleaseEvent args, EntitySessionEventArgs session)
    {
        Point(session.SenderSession.AttachedEntity, args.At, true);
    }

    /// <summary>Takes note of where a player points. Everything that follows from it is worked out here, once a tick.</summary>
    private void Point(EntityUid? user, NetCoordinates at, bool release)
    {
        if (user is not { } uid || !TryComp<WGOniLiftingComponent>(uid, out var lifting) || lifting.Asking != null)
            return;

        var coordinates = GetCoordinates(at);
        if (!coordinates.IsValid(EntityManager) || !float.IsFinite(coordinates.X) || !float.IsFinite(coordinates.Y))
            return;

        var aim = _transform.ToMapCoordinates(coordinates);
        if (aim.MapId != _transform.GetMapId(uid))
            return;

        lifting.Aim = _transform.ToCoordinates(Transform(uid).ParentUid, aim);
        lifting.Released = release;
    }

    /// <summary>Keeps the friend up, shows where they would go, and lets go of them once the aim has settled.</summary>
    private void Follow(Entity<WGOniLiftingComponent> ent, WGOniThrowerComponent thrower, TimeSpan now)
    {
        var friend = ent.Comp.Friend;
        var here = _transform.GetMapCoordinates(ent);
        if ((_transform.GetMapCoordinates(friend).Position - here.Position).Length() > Slack)
            _transform.SetCoordinates(friend, Transform(ent).Coordinates);

        if (ent.Comp.Asking is { } until)
        {
            if (now < until)
                return;

            Withdraw(ent);
            ent.Comp.Released = false;
            _popup.PopupEntity(Loc.GetString("wg-oni-throw-space-no"), ent, ent);
        }

        if (ent.Comp.Aim is not { } pointed || !pointed.IsValid(EntityManager))
            return;

        if (!_flight.TryPlan(ent, friend, here, _transform.ToMapCoordinates(pointed), thrower.Range, out var plan))
        {
            Show(ent, null, false);
            if (!ent.Comp.Released)
                return;

            ent.Comp.Released = false;
            _popup.PopupEntity(Loc.GetString("wg-oni-throw-no-room"), ent, ent);
            return;
        }

        var end = plan.Value.End;
        var seen = _transform.ToCoordinates(pointed.EntityId, end).Position;
        if (ent.Comp.Spot == null || (ent.Comp.Settled - seen).Length() > Wander)
        {
            ent.Comp.Settled = seen;
            ent.Comp.ReadyAt = now + thrower.AimTime;
        }

        Show(ent, end, plan.Value.Open);
        if (ent.Comp.Released && now >= ent.Comp.ReadyAt)
            Go(ent, thrower, warned: false);
    }

    private void Show(Entity<WGOniLiftingComponent> ent, MapCoordinates? spot, bool open)
    {
        EntityCoordinates? shown = null;
        if (spot is { } at)
            shown = _transform.ToCoordinates(_map.TryFindGridAt(at, out var grid, out _) ? grid : _map.GetMap(at.MapId), at);

        var still = shown == null && ent.Comp.Spot == null
                    || shown is { } next && ent.Comp.Spot is { } last && next.EntityId == last.EntityId && (next.Position - last.Position).Length() < 0.05f;
        if (still && open == ent.Comp.Open)
            return;

        ent.Comp.Spot = shown;
        ent.Comp.Open = open;
        Dirty(ent);
    }

    /// <summary>Lets go of the friend, or first asks them about open space.</summary>
    private void Go(Entity<WGOniLiftingComponent> ent, WGOniThrowerComponent thrower, bool warned)
    {
        var friend = ent.Comp.Friend;
        var here = _transform.GetMapCoordinates(ent);
        if (ent.Comp.Aim is not { } pointed || !pointed.IsValid(EntityManager)
            || !_flight.TryPlan(ent, friend, here, _transform.ToMapCoordinates(pointed), thrower.Range, out var plan))
        {
            Withdraw(ent);
            ent.Comp.Released = false;
            _popup.PopupEntity(Loc.GetString("wg-oni-throw-no-room"), ent, ent);
            return;
        }

        if (plan.Value.Open && !warned)
        {
            Warn(ent, thrower);
            return;
        }

        if (!_breath.TrySpend(ent) && !_strength.Strain(ent, thrower.Stamina))
        {
            PutDown(ent, "wg-oni-throw-spent");
            return;
        }

        Free(ent);
        _audio.PlayPvs(thrower.ThrowSound, ent);
        _popup.PopupEntity(Loc.GetString("wg-oni-throw-thrown", ("user", Identity.Entity(ent, EntityManager)), ("target", Identity.Entity(friend, EntityManager))),
            ent, PopupType.Large);
        _flight.Launch(ent, friend, plan.Value, thrower);
    }

    /// <summary>Asks the friend whether they really want to go out there, and says how they are dressed for it.</summary>
    private void Warn(Entity<WGOniLiftingComponent> ent, WGOniThrowerComponent thrower)
    {
        var dressed = _flight.IsSealed(ent.Comp.Friend);
        if (!_ask.TryAsk(ent, ent.Comp.Friend, dressed ? thrower.SpaceSealed : thrower.SpaceBare, thrower.WarnTime))
        {
            // They let the same question run out a moment ago.
            ent.Comp.Released = false;
            _popup.PopupEntity(Loc.GetString("wg-oni-throw-space-no"), ent, ent);
            return;
        }

        ent.Comp.Asking = _timing.CurTime + thrower.WarnTime;
        ent.Comp.DownAt = _timing.CurTime + thrower.HoldTime;
        _popup.PopupEntity(Loc.GetString("wg-oni-throw-space-asked"), ent, ent);
        _popup.PopupEntity(Loc.GetString(dressed ? "wg-oni-throw-space-sealed" : "wg-oni-throw-space-bare"), ent.Comp.Friend, ent.Comp.Friend, PopupType.LargeCaution);
    }

    private void Withdraw(Entity<WGOniLiftingComponent> ent)
    {
        if (ent.Comp.Asking == null || !TryComp<WGOniThrowerComponent>(ent, out var thrower))
            return;

        ent.Comp.Asking = null;
        if (TerminatingOrDeleted(ent.Comp.Friend))
            return;

        _ask.TryWithdraw(ent, ent.Comp.Friend, thrower.SpaceSealed);
        _ask.TryWithdraw(ent, ent.Comp.Friend, thrower.SpaceBare);
    }

    #endregion
}
