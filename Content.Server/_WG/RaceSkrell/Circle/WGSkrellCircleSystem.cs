using System.Linq;
using Content.Server._WG.PlayerAsk;
using Content.Server._WG.RaceSkrell.Depth;
using Content.Server._WG.RaceSkrell.HoldMind;
using Content.Server._WG.RaceSkrell.Mind;
using Content.Shared._Starlight.CollectiveMind;
using Content.Shared._WG.PlayerAsk;
using Content.Shared._WG.RaceSkrell.Circle;
using Content.Shared._WG.RaceSkrell.HoldMind;
using Content.Shared.ActionBlocker;
using Content.Shared.Administration;
using Content.Shared.Alert;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Popups;
using Content.Shared.Speech.Muting;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceSkrell.Circle;

/// <summary>
/// The Quiet Circle: a Skrell joins up to three minds to its own, and all of them can speak without a sound. The words go
/// straight to those players, so nothing in the world overhears, records or repeats them.
/// </summary>
public sealed partial class WGSkrellCircleSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private CollectiveMindUpdateSystem _collective = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGPlayerAskSystem _ask = default!;
    [Dependency] private WGSkrellDepthSystem _depth = default!;
    [Dependency] private WGSkrellMindSystem _minds = default!;
    [Dependency] private WGSkrellStaggerSystem _stagger = default!;

    /// <summary>The channel the words are typed in. Who hears them is decided here, never by who has the channel.</summary>
    public static readonly ProtoId<CollectiveMindPrototype> Channel = "WGQuietCircle";

    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(1);

    private readonly List<Entity<WGSkrellCircleComponent>> _open = new();
    private TimeSpan _nextLook;

    /// <summary>Who is being asked whether they may speak with their mind right now, which takes no breath.</summary>
    public EntityUid? Thinking { get; private set; }

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSkrellCircleComponent, WGSkrellCircleActionEvent>(OnAction);
        SubscribeLocalEvent<WGSkrellCircleComponent, WGAskAcceptedEvent>(OnAccepted);
        SubscribeLocalEvent<WGSkrellCircleComponent, ComponentShutdown>(OnHubShutdown);
        SubscribeLocalEvent<WGSkrellLinkedComponent, ComponentShutdown>(OnLinkedShutdown);
        SubscribeLocalEvent<WGSkrellLinkedComponent, WGLeaveCircleAlertEvent>(OnLeave);
    }

    #region Joining and leaving

    private void OnAction(Entity<WGSkrellCircleComponent> ent, ref WGSkrellCircleActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (args.Target == ent.Owner)
        {
            if (ent.Comp.Members.Count > 0)
                End(ent, "wg-quiet-circle-end-self");
            else
                _popup.PopupEntity(Loc.GetString("wg-quiet-circle-empty"), ent, ent);

            return;
        }

        if (ent.Comp.Members.Contains(args.Target))
        {
            _popup.PopupEntity(Loc.GetString("wg-quiet-circle-let-go", ("member", Identity.Entity(args.Target, EntityManager))), ent, ent);
            Unlink(args.Target, "wg-quiet-circle-end");
            return;
        }

        TryInvite(ent, args.Target);
    }

    /// <summary>Touches someone's forehead and asks them to join the circle.</summary>
    public bool TryInvite(Entity<WGSkrellCircleComponent> ent, EntityUid target)
    {
        var reason = Refusal(ent, target);
        if (reason == null && !_ask.TryAsk(ent, target, ent.Comp.AskAlert, ent.Comp.AskTime))
            reason = Loc.GetString("wg-quiet-circle-asked", ("member", Identity.Entity(target, EntityManager)));

        if (reason != null)
        {
            _popup.PopupEntity(reason, ent, ent);
            return false;
        }

        _popup.PopupEntity(Loc.GetString("wg-quiet-circle-ask-self", ("member", Identity.Entity(target, EntityManager))), ent, ent);
        _popup.PopupEntity(Loc.GetString("wg-quiet-circle-ask-member", ("skrell", Identity.Entity(ent, EntityManager))), ent, target);
        return true;
    }

    /// <summary>Why the Skrell can't ask, as far as the Skrell may know. What is wrong with the other mind is not in it.</summary>
    private string? Refusal(Entity<WGSkrellCircleComponent> ent, EntityUid target)
    {
        if (!_minds.CanUse(ent.Owner, WGSkrellPower.QuietCircle, out var numbers, out var reason))
            return reason;

        if (TryComp<WGSkrellLinkedComponent>(ent, out var linked) && linked.Hub != ent.Owner)
            return Loc.GetString("wg-quiet-circle-in-another");

        if (ent.Comp.Members.Count >= numbers.People)
            return Loc.GetString("wg-quiet-circle-full", ("count", numbers.People));

        if (_minds.CannotTouch(ent, target, numbers) is { } far)
            return far;

        // A crew member's own body and head. No animal, machine core or thing in between. Someone who is dead or has no
        // player is asked like anyone else, and doesn't answer.
        return HasComp<HumanoidAppearanceComponent>(target) ? null : Loc.GetString("wg-quiet-circle-no-mind");
    }

    private void OnAccepted(Entity<WGSkrellCircleComponent> ent, ref WGAskAcceptedEvent args)
    {
        if (args.Alert != ent.Comp.AskAlert)
            return;

        var target = args.Asked;
        if (Refusal(ent, target) is { } reason)
        {
            _popup.PopupEntity(reason, ent, ent);
            _popup.PopupEntity(Loc.GetString("wg-quiet-circle-failed"), target, target);
            return;
        }

        // What closes their mind is theirs to know: the Skrell only sees that nothing happened.
        if (HasComp<WGSkrellLinkedComponent>(target) || _minds.GetCut(target) != null)
        {
            _popup.PopupEntity(Loc.GetString(HasComp<WGSkrellLinkedComponent>(target) ? "wg-quiet-circle-member-taken" : "wg-quiet-circle-member-closed"),
                target, target);
            return;
        }

        Link(ent, target);
    }

    private void Link(Entity<WGSkrellCircleComponent> ent, EntityUid target)
    {
        if (_minds.GetNumbers(ent.Owner, WGSkrellPower.QuietCircle) is not { } numbers)
            return;

        _minds.Pay(ent, numbers.Water);
        Join(ent, ent);
        Join(target, ent);
        ent.Comp.Members.Add(target);

        foreach (var member in Everyone(ent))
        {
            _popup.PopupEntity(member == target
                    ? Loc.GetString("wg-quiet-circle-joined-member", ("skrell", Identity.Entity(ent, EntityManager)))
                    : Loc.GetString("wg-quiet-circle-joined", ("member", Identity.Entity(target, EntityManager))),
                member, member);
        }

        _depth.Gain(ent, WGSkrellInsight.Circle);
        if (ent.Comp.Members.Count >= 3)
            _depth.Gain(ent, WGSkrellInsight.FullCircle);
    }

    private void Join(EntityUid uid, EntityUid hub)
    {
        var linked = EnsureComp<WGSkrellLinkedComponent>(uid);
        linked.Hub = hub;
        linked.Player = CompOrNull<ActorComponent>(uid)?.PlayerSession.UserId;
        _alerts.ShowAlert(uid, linked.Alert);
        RefreshVoice(uid);
    }

    private void OnLeave(Entity<WGSkrellLinkedComponent> ent, ref WGLeaveCircleAlertEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (TryComp<WGSkrellCircleComponent>(ent, out var circle) && ent.Comp.Hub == ent.Owner)
            End((ent, circle), "wg-quiet-circle-end-self");
        else
            Unlink(ent, "wg-quiet-circle-left");
    }

    /// <summary>Takes one person out of their circle and tells them.</summary>
    private void Unlink(EntityUid uid, string line)
    {
        if (RemComp<WGSkrellLinkedComponent>(uid))
            _popup.PopupEntity(Loc.GetString(line), uid, uid);
    }

    /// <summary>Lets everyone go. The Skrell sees its own line for why.</summary>
    private void End(Entity<WGSkrellCircleComponent> ent, string line)
    {
        foreach (var member in ent.Comp.Members)
        {
            if (!TerminatingOrDeleted(member))
                _popup.PopupEntity(Loc.GetString("wg-quiet-circle-end"), member, member);
        }

        Unlink(ent, line);
    }

    private void OnHubShutdown(Entity<WGSkrellCircleComponent> ent, ref ComponentShutdown args)
    {
        if (TryComp<WGSkrellLinkedComponent>(ent, out var linked) && linked.Hub == ent.Owner)
            RemComp(ent, linked);
    }

    // However a link ends, both ends of it are cleaned up here.
    private void OnLinkedShutdown(Entity<WGSkrellLinkedComponent> ent, ref ComponentShutdown args)
    {
        _alerts.ClearAlert(ent, ent.Comp.Alert);
        RefreshVoice(ent);
        if (!TryComp<WGSkrellCircleComponent>(ent.Comp.Hub, out var circle))
            return;

        if (ent.Comp.Hub != ent.Owner)
        {
            // The Skrell alone is no circle. If it is the Skrell who ends it, its own link is on its way out already.
            circle.Members.Remove(ent);
            if (circle.Members.Count == 0 && TryComp<WGSkrellLinkedComponent>(ent.Comp.Hub, out var hub)
                && hub.LifeStage <= ComponentLifeStage.Running)
                RemComp(ent.Comp.Hub, hub);

            return;
        }

        var members = circle.Members.ToArray();
        circle.Members.Clear();
        foreach (var member in members)
        {
            RemComp<WGSkrellLinkedComponent>(member);
        }
    }

    private static IEnumerable<EntityUid> Everyone(Entity<WGSkrellCircleComponent> ent)
    {
        return ent.Comp.Members.Prepend(ent.Owner);
    }

    #endregion

    #region Holding it open

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now < _nextLook)
            return;

        _nextLook = now + LookEvery;
        _open.Clear();
        var query = EntityQueryEnumerator<WGSkrellCircleComponent>();
        while (query.MoveNext(out var uid, out var circle))
        {
            if (circle.Members.Count > 0)
                _open.Add((uid, circle));
        }

        foreach (var ent in _open)
        {
            Look(ent);
        }
    }

    private void Look(Entity<WGSkrellCircleComponent> ent)
    {
        foreach (var uid in Everyone(ent).ToArray())
        {
            if (!TryComp<WGSkrellLinkedComponent>(uid, out var linked))
                continue;

            var cut = _minds.GetCut(uid);
            if (cut == WGMindCut.Out)
            {
                foreach (var other in Everyone(ent).ToArray())
                {
                    _stagger.Stagger(other, ent.Comp.StaggerSpeed, ent.Comp.StaggerTime);
                    if (other != uid)
                        _popup.PopupEntity(Loc.GetString("wg-quiet-circle-stagger"), other, other, PopupType.MediumCaution);
                }
            }

            // Another player in the same body never agreed to this.
            if (cut == null && (!TryComp<ActorComponent>(uid, out var actor) || actor.PlayerSession.UserId == linked.Player))
                continue;

            if (uid == ent.Owner)
            {
                End(ent, "wg-quiet-circle-cut");
                return;
            }

            Unlink(uid, "wg-quiet-circle-cut");
        }

        if (ent.Comp.Members.Count > 0 && !_minds.PayToHold(ent.Owner, WGSkrellPower.QuietCircle, LookEvery, ent.Comp.Members.Count))
            End(ent, "wg-quiet-circle-dry");
    }

    #endregion

    #region Speaking

    /// <summary>
    /// Whether they may put words into a circle now. Whatever stops someone from speaking stops this too, except for a
    /// breath they hold. Someone whose mind is held can answer out cold, but no mute is lifted.
    /// </summary>
    public bool CanSpeak(EntityUid uid)
    {
        if (HasComp<WGSkrellHeldMindComponent>(uid))
            return !HasComp<MutedComponent>(uid) && CompOrNull<AdminFrozenComponent>(uid)?.Muted != true;

        Thinking = uid;
        try
        {
            return _minds.GetCut(uid) == null && _blocker.CanSpeak(uid);
        }
        finally
        {
            Thinking = null;
        }
    }

    /// <summary>
    /// Everyone who hears what this person says with their mind, themselves included. Only players in their own living body
    /// and near enough to the Skrell, and nobody through a second circle. A Skrell and the person whose mind it holds hear
    /// each other as well.
    /// </summary>
    public HashSet<ICommonSession> GetListeners(EntityUid source)
    {
        var listeners = new HashSet<ICommonSession>();
        if (CompOrNull<WGSkrellHoldingMindComponent>(source)?.Patient is { } patient && HasComp<WGSkrellHeldMindComponent>(patient))
            AddPair(listeners, source, patient);

        if (CompOrNull<WGSkrellHeldMindComponent>(source)?.Holder is { } holder)
            AddPair(listeners, source, holder);

        if (!TryComp<WGSkrellLinkedComponent>(source, out var linked)
            || !TryComp<WGSkrellCircleComponent>(linked.Hub, out var circle)
            || !InReach(linked.Hub, source) || _minds.GetCut(source) != null)
            return listeners;

        foreach (var uid in Everyone((linked.Hub, circle)))
        {
            if (TryComp<ActorComponent>(uid, out var actor)
                && CompOrNull<WGSkrellLinkedComponent>(uid)?.Player == actor.PlayerSession.UserId
                && InReach(linked.Hub, uid) && _minds.GetCut(uid) == null)
                listeners.Add(actor.PlayerSession);
        }

        return listeners;
    }

    private void AddPair(HashSet<ICommonSession> listeners, EntityUid source, EntityUid other)
    {
        foreach (var uid in new[] { source, other })
        {
            if (TryComp<ActorComponent>(uid, out var actor))
                listeners.Add(actor.PlayerSession);
        }
    }

    /// <summary>
    /// Tells someone that no mind is near enough to hear them. A Skrell with its hand on someone isn't told, since that would
    /// say whether anyone is in there.
    /// </summary>
    public void TellNobodyHears(EntityUid uid)
    {
        if (HasComp<WGSkrellHoldingMindComponent>(uid))
            return;

        _popup.PopupEntity(Loc.GetString("wg-quiet-circle-nobody"), uid, uid);
    }

    /// <summary>Whether someone is near enough to the Skrell, on the same ship or the same ground.</summary>
    private bool InReach(EntityUid hub, EntityUid uid)
    {
        if (hub == uid)
            return true;

        return _minds.GetNumbers(hub, WGSkrellPower.QuietCircle) is { } numbers
               && Transform(hub).GridUid is { } grid && Transform(uid).GridUid == grid
               && _transform.InRange(Transform(hub).Coordinates, Transform(uid).Coordinates, numbers.Reach);
    }

    /// <summary>
    /// Gives someone the channel to type in while they are in a circle or a hold, and takes it away after both. Any other
    /// collective mind they are part of stays as it is.
    /// </summary>
    public void RefreshVoice(EntityUid uid)
    {
        if (TerminatingOrDeleted(uid))
            return;

        if (IsOn<WGSkrellLinkedComponent>(uid) || IsOn<WGSkrellHoldingMindComponent>(uid) || IsOn<WGSkrellHeldMindComponent>(uid))
            GiveVoice(uid);
        else
            TakeVoice(uid);
    }

    /// <summary>Whether someone has a component that isn't just being taken off.</summary>
    private bool IsOn<T>(EntityUid uid) where T : IComponent
    {
        return TryComp<T>(uid, out var comp) && comp.LifeStage <= ComponentLifeStage.Running;
    }

    private void GiveVoice(EntityUid uid)
    {
        if (HasComp<WGSkrellMindVoiceComponent>(uid))
            return;

        var voice = AddComp<WGSkrellMindVoiceComponent>(uid);
        voice.AddedMind = !TryComp<CollectiveMindComponent>(uid, out var mind);
        _collective.AddCollectiveMind((uid, mind), Channel, setDefault: mind?.DefaultChannel == null);
    }

    private void TakeVoice(EntityUid uid)
    {
        if (!TryComp<WGSkrellMindVoiceComponent>(uid, out var voice))
            return;

        if (TryComp<CollectiveMindComponent>(uid, out var mind))
        {
            _collective.RemoveCollectiveMind((uid, mind), Channel);
            if (voice.AddedMind && mind.Channels.Count == 0)
                RemComp(uid, mind);
        }

        RemComp(uid, voice);
    }

    #endregion
}
