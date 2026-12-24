using System.Linq;
using Content.Server._WG.PlayerAsk;
using Content.Server.Instruments;
using Content.Shared._Onyx.Wounds;
using Content.Shared._WG.RaceHarpy.Lullaby;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared.Alert;
using Content.Shared.Bed.Sleep;
using Content.Shared.Buckle.Components;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.RaceHarpy.Lullaby;

/// <summary>
/// A song for one person who lies down beside the singer and has said yes. It dulls their pain while it lasts, and after a
/// while they can let it send them to sleep. It ends as soon as either moves or is hit.
/// </summary>
public sealed partial class WGLullabySystem : EntitySystem
{
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private PainSystem _pain = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SleepingSystem _sleeping = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private WGHarpyBodySystem _body = default!;
    [Dependency] private WGPlayerAskSystem _ask = default!;

    private const string ReliefId = "WGLullaby";

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(0.5);

    private static readonly SpriteSpecifier Icon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/_DV/Interface/Actions/harpy_sing.png"));

    private TimeSpan _next;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGLullabySingerComponent, GetVerbsEvent<InnateVerb>>(OnGetVerbs);
        SubscribeLocalEvent<WGLullabySingerComponent, WGAskAcceptedEvent>(OnAccepted);
        SubscribeLocalEvent<WGLullabySingerComponent, WolfmedBodyHitEvent>(OnSingerHit);
        SubscribeLocalEvent<WGLullabySingerComponent, PlayerDetachedEvent>(OnSingerDetached);
        SubscribeLocalEvent<WGLullabySingerComponent, ComponentShutdown>(OnSingerShutdown);

        SubscribeLocalEvent<WGLulledComponent, WolfmedBodyHitEvent>(OnListenerHit);
        SubscribeLocalEvent<WGLulledComponent, WGLullabySleepAlertEvent>(OnSleepAlert);
        SubscribeLocalEvent<WGLulledComponent, PlayerDetachedEvent>(OnListenerDetached);
        SubscribeLocalEvent<WGLulledComponent, ComponentShutdown>(OnListenerShutdown);

        SubscribeLocalEvent<WGLullabySleeperComponent, WolfmedBodyHitEvent>(OnSleeperHit);
        SubscribeLocalEvent<WGLullabySleeperComponent, SleepStateChangedEvent>(OnSleepChanged);
    }

    #region Asking

    private void OnGetVerbs(Entity<WGLullabySingerComponent> ent, ref GetVerbsEvent<InnateVerb> args)
    {
        var target = args.Target;
        if (!args.CanInteract || target == args.User || ent.Comp.Listener != null
            || !HasComp<HumanoidAppearanceComponent>(target) || !HasComp<MobStateComponent>(target) || !HasComp<PainComponent>(target)
            || !_transform.InRange(ent.Owner, target, ent.Comp.Range))
            return;

        args.Verbs.Add(new InnateVerb
        {
            Text = Loc.GetString("wg-harpy-lullaby-verb"),
            Message = Loc.GetString("wg-harpy-lullaby-verb-message"),
            Icon = Icon,
            Act = () => TryOffer(ent, target),
        });
    }

    /// <summary>Asks someone lying down whether they want a lullaby, or says why not.</summary>
    public bool TryOffer(Entity<WGLullabySingerComponent> ent, EntityUid listener)
    {
        if (!_body.CanAct(ent))
            return false;

        var refusal = Refusal(ent, listener);
        if (refusal == null && !_ask.TryAsk(ent, listener, ent.Comp.AskAlert, ent.Comp.AskTime))
            refusal = "wg-harpy-lullaby-asked";
        if (refusal is { } text)
        {
            _body.Tell(ent, text);
            return false;
        }

        _popup.PopupEntity(Loc.GetString("wg-harpy-lullaby-ask", ("user", Identity.Entity(ent, EntityManager))), ent, listener, PopupType.Medium);
        _popup.PopupEntity(Loc.GetString("wg-harpy-lullaby-ask-self", ("target", Identity.Entity(listener, EntityManager))), ent, ent);
        return true;
    }

    private LocId? Refusal(Entity<WGLullabySingerComponent> ent, EntityUid listener)
    {
        if (listener == ent.Owner || ent.Comp.Listener != null || HasComp<WGLulledComponent>(listener))
            return "wg-harpy-lullaby-taken";

        if (!IsSinging(ent))
            return "wg-harpy-lullaby-silent";

        if (!HasFreeHands(ent))
            return "wg-harpy-lullaby-hands";

        if (!IsInReach(ent, listener))
            return "wg-harpy-refuse-far";

        if (!IsLying(listener))
            return "wg-harpy-lullaby-standing";

        return null;
    }

    private void OnAccepted(Entity<WGLullabySingerComponent> ent, ref WGAskAcceptedEvent args)
    {
        if (args.Alert != ent.Comp.AskAlert)
            return;

        if (!_body.CanAct(ent, popup: false) || Refusal(ent, args.Asked) != null)
        {
            _body.Tell(ent, "wg-harpy-lullaby-late");
            _body.Tell(args.Asked, "wg-harpy-lullaby-late");
            return;
        }

        Start(ent, args.Asked);
    }

    #endregion

    #region The song

    private void Start(Entity<WGLullabySingerComponent> ent, EntityUid listener)
    {
        ent.Comp.Listener = listener;
        ent.Comp.SingerAt = Transform(ent).Coordinates;
        ent.Comp.ListenerAt = Transform(listener).Coordinates;
        ent.Comp.SleepAt = _timing.CurTime + ent.Comp.SleepAfter;
        var lulled = EnsureComp<WGLulledComponent>(listener);
        lulled.Singer = ent;
        lulled.SleepAlert = ent.Comp.SleepAlert;
        Soothe(ent, listener);
        _popup.PopupEntity(Loc.GetString("wg-harpy-lullaby-start", ("user", Identity.Entity(ent, EntityManager)),
            ("target", Identity.Entity(listener, EntityManager))), ent);
    }

    /// <summary>Takes the edge off the pain there is now. It is set and never added up, and heals nothing.</summary>
    private void Soothe(Entity<WGLullabySingerComponent> ent, EntityUid listener)
    {
        _pain.WgHoldRelief(listener, ReliefId, _pain.GetRawPain(listener) * ent.Comp.Relief);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _next)
            return;

        _next = _timing.CurTime + Interval;
        // Paused ones too: a body someone was changed out of is set aside, and must let go of its listener.
        var query = AllEntityQuery<WGLullabySingerComponent>();
        while (query.MoveNext(out var uid, out var singer))
        {
            if (singer.Listener is not { } listener)
                continue;

            Entity<WGLullabySingerComponent> ent = (uid, singer);
            if (!GoesOn(ent, listener))
            {
                End(ent);
                continue;
            }

            Soothe(ent, listener);
            OfferSleep(ent, listener);
        }
    }

    private bool GoesOn(Entity<WGLullabySingerComponent> ent, EntityUid listener)
    {
        return !TerminatingOrDeleted(listener) && _body.CanAct(ent, popup: false) && IsSinging(ent) && HasFreeHands(ent)
               && IsInReach(ent, listener) && IsLying(listener)
               && _transform.InRange(Transform(ent).Coordinates, ent.Comp.SingerAt, ent.Comp.Slack)
               && _transform.InRange(Transform(listener).Coordinates, ent.Comp.ListenerAt, ent.Comp.Slack);
    }

    /// <summary>Ends the song, and gives the listener their pain back. Whoever is asleep sleeps on.</summary>
    public void End(Entity<WGLullabySingerComponent> ent)
    {
        if (ent.Comp.Listener is not { } listener)
            return;

        ent.Comp.Listener = null;
        if (!TerminatingOrDeleted(ent))
            _body.Tell(ent, "wg-harpy-lullaby-end");

        if (TerminatingOrDeleted(listener))
            return;

        _body.Tell(listener, "wg-harpy-lullaby-end");
        if (TryComp<WGLulledComponent>(listener, out var lulled) && lulled.LifeStage <= ComponentLifeStage.Running)
            RemComp(listener, lulled);
    }

    /// <summary>Whether its own voice carries a song now.</summary>
    private bool IsSinging(EntityUid uid)
    {
        return TryComp<InstrumentComponent>(uid, out var voice) && voice.Playing;
    }

    /// <summary>Nothing in its hands, and nothing it is busy with.</summary>
    private bool HasFreeHands(EntityUid uid)
    {
        return !_hands.EnumerateHeld(uid).Any() && !HasComp<ActiveDoAfterComponent>(uid);
    }

    private bool IsInReach(Entity<WGLullabySingerComponent> ent, EntityUid listener)
    {
        return _transform.InRange(ent.Owner, listener, ent.Comp.Range)
               && !_containers.IsEntityOrParentInContainer(ent) && !_containers.IsEntityOrParentInContainer(listener)
               && _interaction.InRangeUnobstructed(ent.Owner, listener, ent.Comp.Range);
    }

    /// <summary>Whether someone who isn't dead lies on the floor or in a bed.</summary>
    private bool IsLying(EntityUid uid)
    {
        if (_mobState.IsDead(uid))
            return false;

        return _standing.IsDown(uid)
               || TryComp<BuckleComponent>(uid, out var buckle) && TryComp<StrapComponent>(buckle.BuckledTo, out var strap)
               && strap.Position == StrapPosition.Down;
    }

    private void OnSingerHit(Entity<WGLullabySingerComponent> ent, ref WolfmedBodyHitEvent args)
    {
        End(ent);
    }

    /// <summary>The player left, or went into another body.</summary>
    private void OnSingerDetached(Entity<WGLullabySingerComponent> ent, ref PlayerDetachedEvent args)
    {
        End(ent);
    }

    private void OnSingerShutdown(Entity<WGLullabySingerComponent> ent, ref ComponentShutdown args)
    {
        End(ent);
    }

    private void OnListenerHit(Entity<WGLulledComponent> ent, ref WolfmedBodyHitEvent args)
    {
        EndFor(ent);
    }

    private void OnListenerDetached(Entity<WGLulledComponent> ent, ref PlayerDetachedEvent args)
    {
        EndFor(ent);
    }

    private void EndFor(Entity<WGLulledComponent> ent)
    {
        if (TryComp<WGLullabySingerComponent>(ent.Comp.Singer, out var singer))
            End((ent.Comp.Singer, singer));
    }

    private void OnListenerShutdown(Entity<WGLulledComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent))
            return;

        _pain.WgHoldRelief(ent.Owner, ReliefId, FixedPoint2.Zero);
        if (ent.Comp.SleepAlert is { } alert)
            _alerts.ClearAlert(ent, alert);
    }

    #endregion

    #region Sleep

    private void OfferSleep(Entity<WGLullabySingerComponent> ent, EntityUid listener)
    {
        if (_timing.CurTime < ent.Comp.SleepAt || !TryComp<WGLulledComponent>(listener, out var lulled) || lulled.Drowsy
            || HasComp<SleepingComponent>(listener))
            return;

        lulled.Drowsy = true;
        _alerts.ShowAlert(listener, ent.Comp.SleepAlert);
        _body.Tell(listener, "wg-harpy-lullaby-drowsy");
    }

    private void OnSleepAlert(Entity<WGLulledComponent> ent, ref WGLullabySleepAlertEvent args)
    {
        if (!args.Handled)
            args.Handled = TrySleep(ent);
    }

    /// <summary>Lets the song send the listener to sleep, once it was offered.</summary>
    public bool TrySleep(Entity<WGLulledComponent> ent)
    {
        if (!ent.Comp.Drowsy || HasComp<SleepingComponent>(ent) || !TryComp<WGLullabySingerComponent>(ent.Comp.Singer, out var singer))
            return false;

        // The song may have stopped since the last check.
        Entity<WGLullabySingerComponent> song = (ent.Comp.Singer, singer);
        if (!GoesOn(song, ent))
        {
            End(song);
            return false;
        }

        if (!_sleeping.TrySleeping(ent.Owner))
            return false;

        EnsureComp<WGLullabySleeperComponent>(ent);
        if (ent.Comp.SleepAlert is { } alert)
            _alerts.ClearAlert(ent, alert);

        return true;
    }

    private void OnSleeperHit(Entity<WGLullabySleeperComponent> ent, ref WolfmedBodyHitEvent args)
    {
        _sleeping.TryWaking(ent.Owner);
    }

    private void OnSleepChanged(Entity<WGLullabySleeperComponent> ent, ref SleepStateChangedEvent args)
    {
        if (!args.FellAsleep)
            RemComp<WGLullabySleeperComponent>(ent);
    }

    #endregion
}