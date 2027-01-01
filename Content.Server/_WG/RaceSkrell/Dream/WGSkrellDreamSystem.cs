using System.Linq;
using System.Numerics;
using Content.Server._WG.RaceSkrell.Depth;
using Content.Server._WG.RaceSkrell.Mind;
using Content.Server.Actions;
using Content.Server.Administration.Logs;
using Content.Server.Carrying;
using Content.Server.Ghost;
using Content.Server.Mind;
using Content.Shared._WG.RaceSkrell.Dream;
using Content.Shared.Alert;
using Content.Shared.Bed.Sleep;
using Content.Shared.Cuffs.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Database;
using Content.Shared.Examine;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Events;
using Content.Shared.Popups;
using Content.Shared.Rejuvenate;
using Content.Shared.SSDIndicator;
using Content.Shared.Stunnable;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.RaceSkrell.Dream;

/// <summary>
/// The Shared Dream: a sleeping Skrell opens a garden, and those who sleep near can walk it with them. The player only visits
/// a figure there. Their body stays where it is, as easy to hurt as any sleeper's, and whatever happens to it takes them back.
/// </summary>
public sealed partial class WGSkrellDreamSystem : EntitySystem
{
    [Dependency] private ActionsSystem _actions = default!;
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IAdminLogManager _log = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MindSystem _mind = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedHumanoidAppearanceSystem _humanoid = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SleepingSystem _sleep = default!;
    [Dependency] private StaminaSystem _stamina = default!;
    [Dependency] private WGSkrellDepthSystem _depth = default!;
    [Dependency] private WGSkrellMindSystem _minds = default!;

    private const string Self = "WGSkrellDreamSelf";
    private const string Motes = "WGSkrellDreamMotes";
    private const string Clothes = "ClothingUniformJumpsuitColorWhite";
    private const string WakeAction = "WGActionDreamWake";
    private const string BloomAction = "WGActionDreamBloom";

    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(1);

    /// <summary>How far a sleeping body can shift by itself, in tiles.</summary>
    private const float Shift = 0.5f;

    private readonly HashSet<Entity<SleepingComponent>> _near = new();

    /// <summary>Figures whose player went away since the last tick.</summary>
    private readonly List<EntityUid> _left = new();
    private TimeSpan _nextLook;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGSkrellDreamHostComponent, WGSkrellDreamActionEvent>(OnAction);
        SubscribeLocalEvent<WGSkrellDreamHostComponent, ComponentShutdown>(OnHostShutdown);
        SubscribeLocalEvent<WGSkrellDreamInvitedComponent, WGStepIntoDreamAlertEvent>(OnStepIn);
        SubscribeLocalEvent<WGSkrellDreamInvitedComponent, ComponentShutdown>(OnInviteShutdown);

        // Whatever happens to the body ends the dream for its player.
        SubscribeLocalEvent<WGSkrellDreamerComponent, SleepStateChangedEvent>(OnSleepChanged);
        SubscribeLocalEvent<WGSkrellDreamerComponent, DamageChangedEvent>(OnDamaged);
        SubscribeLocalEvent<WGSkrellDreamerComponent, MobStateChangedEvent>(OnMobState);
        SubscribeLocalEvent<WGSkrellDreamerComponent, CuffedStateChangeEvent>(OnCuffed);
        SubscribeLocalEvent<WGSkrellDreamerComponent, PullStartedMessage>(OnPulled);
        SubscribeLocalEvent<WGSkrellDreamerComponent, StunnedEvent>(OnStunned);
        SubscribeLocalEvent<WGSkrellDreamerComponent, InteractHandEvent>(OnTouched);
        SubscribeLocalEvent<WGSkrellDreamerComponent, EntParentChangedMessage>(OnParentChanged);
        SubscribeLocalEvent<WGSkrellDreamerComponent, EntGotInsertedIntoContainerMessage>(OnInserted);
        SubscribeLocalEvent<WGSkrellDreamerComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<WGSkrellDreamerComponent, ComponentShutdown>(OnDreamerShutdown);
        // Ahead of the mind system, which would hand the player to the figure for good if the body goes first. Both of these
        // events have to name the same order.
        SubscribeLocalEvent<WGSkrellDreamerComponent, EntityTerminatingEvent>(OnBodyTerminating, before: new[] { typeof(MindSystem) });
        SubscribeLocalEvent<WGSkrellDreamSelfComponent, EntityTerminatingEvent>(OnSelfTerminating, before: new[] { typeof(MindSystem) });

        SubscribeLocalEvent<WGSkrellDreamSelfComponent, PlayerDetachedEvent>(OnSelfDetached);
        SubscribeLocalEvent<WGSkrellDreamSelfComponent, WGDreamWakeActionEvent>(OnWake);
        SubscribeLocalEvent<WGSkrellDreamSelfComponent, WGDreamBloomActionEvent>(OnBloom);
        SubscribeLocalEvent<WGSkrellRestedComponent, RejuvenateEvent>(OnRejuvenate);
        SubscribeLocalEvent<GhostAttemptHandleEvent>(OnGhostAttempt);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
    }

    #region Opening it

    private void OnAction(Entity<WGSkrellDreamHostComponent> ent, ref WGSkrellDreamActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        TryOpen(ent);
    }

    /// <summary>Puts the Skrell to sleep and opens its dream, or tells it why not.</summary>
    public bool TryOpen(Entity<WGSkrellDreamHostComponent> ent)
    {
        string? reason = null;
        if (!_minds.CanUse(ent.Owner, WGSkrellPower.SharedDream, out var numbers, out var refused))
            reason = refused;
        else if (_depth.IsInCoda(ent))
            reason = Loc.GetString("wg-shared-dream-coda");
        else if (ent.Comp.Map != null || HasComp<WGSkrellDreamerComponent>(ent) || IsHeld(ent) || !_sleep.TrySleeping(ent.Owner))
            reason = Loc.GetString("wg-shared-dream-cannot");

        if (reason != null)
        {
            _popup.PopupEntity(reason, ent, ent);
            return false;
        }

        _popup.PopupEntity(Loc.GetString("wg-shared-dream-open-others", ("skrell", Identity.Entity(ent, EntityManager))), ent,
            Filter.PvsExcept(ent), true);
        MakeGarden(ent);
        if (!Enter(ent, ent))
        {
            Close(ent);
            return false;
        }

        _minds.Pay(ent, numbers!.Water);
        _log.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(ent):player} opened a shared dream");
        return true;
    }

    /// <summary>Asks everyone who sleeps near and isn't in a dream. Each is asked once for a dream.</summary>
    private void Invite(Entity<WGSkrellDreamHostComponent> ent, WGSkrellPowerNumbers numbers)
    {
        _near.Clear();
        _lookup.GetEntitiesInRange(Transform(ent).Coordinates, numbers.Reach, _near);
        foreach (var sleeper in _near)
        {
            if (sleeper.Owner == ent.Owner || !HasComp<ActorComponent>(sleeper) || !HasComp<HumanoidAppearanceComponent>(sleeper)
                || !CanDream(sleeper) || HasComp<WGSkrellDreamInvitedComponent>(sleeper) || !ent.Comp.Asked.Add(sleeper))
                continue;

            AddComp<WGSkrellDreamInvitedComponent>(sleeper).Host = ent;
            _alerts.ShowAlert(sleeper, ent.Comp.InviteAlert);
            _popup.PopupEntity(Loc.GetString("wg-shared-dream-invite"), sleeper, sleeper, PopupType.Large);
        }
    }

    private void OnStepIn(Entity<WGSkrellDreamInvitedComponent> ent, ref WGStepIntoDreamAlertEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        TryJoin(ent);
    }

    /// <summary>Takes someone who was asked, and still sleeps near, into the dream.</summary>
    public bool TryJoin(Entity<WGSkrellDreamInvitedComponent> ent)
    {
        var host = ent.Comp.Host;
        RemComp<WGSkrellDreamInvitedComponent>(ent);
        if (!TryComp<WGSkrellDreamHostComponent>(host, out var dream) || dream.Ground is not { } ground
            || _minds.GetNumbers(host, WGSkrellPower.SharedDream) is not { } numbers || !IsAsleepNear(ent, host, numbers))
        {
            _popup.PopupEntity(Loc.GetString("wg-shared-dream-gone"), ent, ent);
            return false;
        }

        if (!CanDream(ent) || _depth.IsInCoda(ent) || _depth.IsInCoda(host))
        {
            _popup.PopupEntity(Loc.GetString(_depth.IsInCoda(ent) || _depth.IsInCoda(host) ? "wg-shared-dream-coda" : "wg-shared-dream-held"), ent, ent);
            return false;
        }

        if (Guests(host).Count() >= numbers.People)
        {
            _popup.PopupEntity(Loc.GetString("wg-shared-dream-full"), ent, ent);
            return false;
        }

        var user = CompOrNull<ActorComponent>(ent)?.PlayerSession.UserId;
        if (!Enter(ent, (host, dream)))
            return false;

        if (user is { } player && dream.Came.Add(player))
        {
            LeaveGift((host, dream), ground);
            Tell((host, dream), "wg-shared-dream-gift");
        }

        _depth.Gain(host, WGSkrellInsight.DreamGuest);
        if (Guests(host).Count() >= 3)
            _depth.Gain(host, WGSkrellInsight.FullDream);

        return true;
    }

    /// <summary>Gives a sleeper a figure of their own in the garden and moves the player over to it.</summary>
    private bool Enter(EntityUid body, Entity<WGSkrellDreamHostComponent> host)
    {
        if (host.Comp.Ground is not { } ground || !_mind.TryGetMind(body, out var mindId, out var mind)
            || mind.VisitingEntity != null || !HasComp<ActorComponent>(body))
            return false;

        // By the seats, south of the tree.
        var self = SpawnAttachedTo(Self, new EntityCoordinates(ground, new Vector2(_random.NextFloat(-2.5f, 2.5f), -3.5f)));
        _humanoid.CloneAppearance(body, self);
        _meta.SetEntityName(self, Name(body));
        _inventory.SpawnItemInSlot(self, "jumpsuit", Clothes, silent: true, force: true);
        AddComp<WGSkrellDreamSelfComponent>(self).Body = body;

        var dreamer = EnsureComp<WGSkrellDreamerComponent>(body);
        dreamer.Host = host;
        dreamer.Self = self;
        dreamer.Since = _timing.CurTime;
        dreamer.Lies = Place(body);
        dreamer.Motes = SpawnAttachedTo(Motes, new EntityCoordinates(body, Vector2.Zero));

        _mind.Visit(mindId, self, mind);
        if (mind.VisitingEntity != self)
        {
            RemComp<WGSkrellDreamerComponent>(body);
            return false;
        }

        // They haven't left the game, and nobody should treat the body as if they had.
        if (TryComp<SSDIndicatorComponent>(body, out var ssd))
        {
            ssd.IsSSD = false;
            Dirty(body, ssd);
        }

        _actions.AddAction(self, WakeAction);
        _actions.AddAction(self, BloomAction);
        _popup.PopupEntity(Loc.GetString("wg-shared-dream-enter"), self, self, PopupType.Large);
        return true;
    }

    private IEnumerable<EntityUid> Guests(EntityUid host)
    {
        var query = EntityQueryEnumerator<WGSkrellDreamerComponent>();
        while (query.MoveNext(out var uid, out var dreamer))
        {
            if (dreamer.Host == host && uid != host)
                yield return uid;
        }
    }

    /// <summary>Whether a sleeper is free to dream: nobody holds them, and no drug keeps them under.</summary>
    private bool CanDream(EntityUid body)
    {
        return HasComp<SleepingComponent>(body) && !HasComp<ForcedSleepingComponent>(body) && _mobState.IsAlive(body) && !IsHeld(body);
    }

    /// <summary>Whether someone is cuffed, dragged, carried or shut in.</summary>
    private bool IsHeld(EntityUid body)
    {
        return TryComp<CuffableComponent>(body, out var cuffs) && cuffs.CuffedHandCount > 0
               || TryComp<PullableComponent>(body, out var pullable) && pullable.BeingPulled
               || HasComp<BeingCarriedComponent>(body) || _containers.IsEntityInContainer(body);
    }

    private bool IsAsleepNear(EntityUid body, EntityUid host, WGSkrellPowerNumbers numbers)
    {
        return HasComp<SleepingComponent>(body) && _mobState.IsAlive(body)
               && _transform.InRange(Transform(body).Coordinates, Transform(host).Coordinates, numbers.Reach);
    }

    #endregion

    #region Ending it

    /// <summary>Takes a player out of the dream and back into their body, with a line for why. Their body may sleep on.</summary>
    private void Leave(EntityUid body, string line)
    {
        if (!TryComp<WGSkrellDreamerComponent>(body, out var dreamer) || dreamer.LifeStage > ComponentLifeStage.Running)
            return;

        Rest(body, dreamer);
        RemComp(body, dreamer);
        if (!TerminatingOrDeleted(body))
            _popup.PopupEntity(Loc.GetString(line), body, body, PopupType.Large);
    }

    // However it ends, the player goes back first and the figure and the light go after.
    private void OnDreamerShutdown(Entity<WGSkrellDreamerComponent> ent, ref ComponentShutdown args)
    {
        var self = ent.Comp.Self;
        if (_mind.TryGetMind(ent, out var mindId, out var mind) && mind.VisitingEntity == self)
            _mind.UnVisit(mindId, mind);

        if (!TerminatingOrDeleted(self))
            QueueDel(self);

        if (!TerminatingOrDeleted(ent.Comp.Motes))
            QueueDel(ent.Comp.Motes);

        // A player who lost their connection in the dream is away from the body as well.
        if (!TerminatingOrDeleted(ent) && TryComp<SSDIndicatorComponent>(ent, out var ssd))
        {
            ssd.IsSSD = !HasComp<ActorComponent>(ent);
            Dirty(ent, ssd);
        }

        if (TryComp<WGSkrellDreamHostComponent>(ent, out var host) && ent.Comp.Host == ent.Owner)
            Close((ent, host));
    }

    /// <summary>Ends a dream for everyone and deletes the garden.</summary>
    private void Close(Entity<WGSkrellDreamHostComponent> ent)
    {
        if (ent.Comp.Map is not { } map)
            return;

        ent.Comp.Map = null;
        ent.Comp.Ground = null;
        ent.Comp.Asked.Clear();
        foreach (var guest in Guests(ent).ToArray())
        {
            Leave(guest, "wg-shared-dream-ended");
        }

        Leave(ent, "wg-shared-dream-ended");
        var invited = EntityQueryEnumerator<WGSkrellDreamInvitedComponent>();
        while (invited.MoveNext(out var uid, out var invite))
        {
            if (invite.Host == ent.Owner)
                RemCompDeferred<WGSkrellDreamInvitedComponent>(uid);
        }

        QueueDel(map);
    }

    private void OnHostShutdown(Entity<WGSkrellDreamHostComponent> ent, ref ComponentShutdown args)
    {
        Close(ent);
    }

    private void OnInviteShutdown(Entity<WGSkrellDreamInvitedComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent) && TryComp<WGSkrellDreamHostComponent>(ent.Comp.Host, out var host))
            _alerts.ClearAlert(ent, host.InviteAlert);
        else
            _alerts.ClearAlert(ent, "WGSharedDreamInvite");
    }

    private void OnSleepChanged(Entity<WGSkrellDreamerComponent> ent, ref SleepStateChangedEvent args)
    {
        if (!args.FellAsleep)
            Leave(ent, "wg-shared-dream-woke");
    }

    private void OnDamaged(Entity<WGSkrellDreamerComponent> ent, ref DamageChangedEvent args)
    {
        if (args.DamageIncreased && args.DamageDelta != null && args.DamageDelta.GetTotal() > 0)
            Disturb(ent, "wg-shared-dream-hurt");
    }

    private void OnMobState(Entity<WGSkrellDreamerComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Alive)
            Leave(ent, "wg-shared-dream-hurt");
    }

    private void OnCuffed(Entity<WGSkrellDreamerComponent> ent, ref CuffedStateChangeEvent args)
    {
        Disturb(ent, "wg-shared-dream-touched");
    }

    private void OnPulled(Entity<WGSkrellDreamerComponent> ent, ref PullStartedMessage args)
    {
        if (args.PulledUid == ent.Owner)
            Disturb(ent, "wg-shared-dream-touched");
    }

    private void OnStunned(Entity<WGSkrellDreamerComponent> ent, ref StunnedEvent args)
    {
        Disturb(ent, "wg-shared-dream-hurt");
    }

    private void OnInserted(Entity<WGSkrellDreamerComponent> ent, ref EntGotInsertedIntoContainerMessage args)
    {
        Leave(ent, "wg-shared-dream-touched");
    }

    // Picked up, laid on something or lifted off it. Whatever they lie on being moved is looked at each second.
    private void OnParentChanged(Entity<WGSkrellDreamerComponent> ent, ref EntParentChangedMessage args)
    {
        if (!TerminatingOrDeleted(ent))
            Disturb(ent, "wg-shared-dream-touched");
    }

    // A hand on the shoulder always brings the player back, even if a drug keeps the body asleep.
    private void OnTouched(Entity<WGSkrellDreamerComponent> ent, ref InteractHandEvent args)
    {
        if (args.User != ent.Owner)
            Leave(ent, "wg-shared-dream-touched");
    }

    /// <summary>Where a body lies, on its own ship or ground.</summary>
    private EntityCoordinates Place(EntityUid body)
    {
        return _transform.GetMoverCoordinates(body);
    }

    /// <summary>Takes a dreamer back to their body and wakes it, for something outside that they can't sleep through.</summary>
    public void Wake(EntityUid body, string line)
    {
        Disturb(body, line);
    }

    /// <summary>
    /// Ends the dream of whoever walks it in this figure, before their mind goes anywhere else. The figure goes to where the
    /// body lies, for whatever is about to be put in its place. False if it is no such figure.
    /// </summary>
    public bool EndFor(EntityUid? figure)
    {
        if (!TryComp<WGSkrellDreamSelfComponent>(figure, out var self))
            return false;

        var body = self.Body;
        Leave(body, "wg-shared-dream-ended");
        if (!TerminatingOrDeleted(figure) && !TerminatingOrDeleted(body))
            _transform.SetCoordinates(figure.Value, Place(body));

        return true;
    }

    /// <summary>Takes someone out of the dream and wakes them too, unless a drug keeps them under.</summary>
    private void Disturb(EntityUid body, string line)
    {
        Leave(body, line);
        _sleep.TryWaking(body);
    }

    private void OnBodyTerminating(Entity<WGSkrellDreamerComponent> ent, ref EntityTerminatingEvent args)
    {
        Leave(ent, "wg-shared-dream-ended");
    }

    private void OnSelfTerminating(Entity<WGSkrellDreamSelfComponent> ent, ref EntityTerminatingEvent args)
    {
        Leave(ent.Comp.Body, "wg-shared-dream-ended");
    }

    // The player lost their connection or was moved somewhere else. Going back to the body from in here would attach them in the
    // middle of being detached, so it waits for the next tick.
    private void OnSelfDetached(Entity<WGSkrellDreamSelfComponent> ent, ref PlayerDetachedEvent args)
    {
        _left.Add(ent);
    }

    private void EndForTheLeft()
    {
        foreach (var figure in _left)
        {
            if (TryComp<WGSkrellDreamSelfComponent>(figure, out var self) && CompOrNull<WGSkrellDreamerComponent>(self.Body)?.Self == figure)
                Leave(self.Body, "wg-shared-dream-ended");
        }

        _left.Clear();
    }

    private void OnWake(Entity<WGSkrellDreamSelfComponent> ent, ref WGDreamWakeActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        Disturb(ent.Comp.Body, "wg-shared-dream-woke");
    }

    // A player who asks to ghost wakes, and can ask again from their own body by the usual rules. Anything else that turns
    // them into a ghost, such as an admin who takes over the body, ends the dream and goes on.
    private void OnGhostAttempt(GhostAttemptHandleEvent args)
    {
        var figure = args.Mind.VisitingEntity;
        if (args.Handled || !TryComp<WGSkrellDreamSelfComponent>(figure, out var self))
            return;

        if (!args.CanReturnGlobal)
        {
            EndFor(figure);
            return;
        }

        args.Handled = true;
        args.Result = false;
        Disturb(self.Body, "wg-shared-dream-woke");
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        var query = EntityQueryEnumerator<WGSkrellDreamHostComponent>();
        var open = new List<Entity<WGSkrellDreamHostComponent>>();
        while (query.MoveNext(out var uid, out var host))
        {
            open.Add((uid, host));
        }

        foreach (var ent in open)
        {
            Close(ent);
        }

        _left.Clear();
    }

    #endregion

    #region While it lasts

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        EndForTheLeft();
        var now = _timing.CurTime;
        if (now < _nextLook)
            return;

        _nextLook = now + LookEvery;
        Recover(now);

        var open = new List<Entity<WGSkrellDreamHostComponent>>();
        var hosts = EntityQueryEnumerator<WGSkrellDreamHostComponent>();
        while (hosts.MoveNext(out var uid, out var host))
        {
            if (host.Map != null)
                open.Add((uid, host));
        }

        foreach (var ent in open)
        {
            Look(ent);
        }
    }

    private void Look(Entity<WGSkrellDreamHostComponent> ent)
    {
        // Put away in cold storage or taken off the map: the body is gone from here, and so is the dream.
        if (_minds.GetNumbers(ent.Owner, WGSkrellPower.SharedDream) is not { } numbers || !HasComp<WGSkrellDreamerComponent>(ent)
            || !IsAsleepNear(ent, ent, numbers) || Gone(ent) || TerminatingOrDeleted(ent.Comp.Map))
        {
            Close(ent);
            return;
        }

        // The bed was wheeled off, or the ship is in the Coda, where nobody hides in a dream.
        foreach (var body in Guests(ent).Append(ent).ToArray())
        {
            if (Moved(body))
                Disturb(body, "wg-shared-dream-touched");
            else if (_depth.IsInCoda(body))
                Disturb(body, "wg-shared-dream-coda");
        }

        if (ent.Comp.Map == null)
            return;

        foreach (var guest in Guests(ent).ToArray())
        {
            if (Gone(guest) || !IsAsleepNear(guest, ent, numbers))
                Leave(guest, "wg-shared-dream-ended");
        }

        // Whoever woke isn't asked any more, and can be asked again once they sleep.
        ent.Comp.Asked.RemoveWhere(uid => !HasComp<SleepingComponent>(uid));
        var invited = EntityQueryEnumerator<WGSkrellDreamInvitedComponent>();
        while (invited.MoveNext(out var uid, out var invite))
        {
            if (invite.Host == ent.Owner && (!IsAsleepNear(uid, ent, numbers) || !CanDream(uid)))
                RemCompDeferred<WGSkrellDreamInvitedComponent>(uid);
        }

        Invite(ent, numbers);
    }

    /// <summary>Whether a body lies somewhere else than when its player left it. A ship that flies takes the place along.</summary>
    private bool Moved(EntityUid body)
    {
        return TryComp<WGSkrellDreamerComponent>(body, out var dreamer) && !_transform.InRange(dreamer.Lies, Place(body), Shift);
    }

    private bool Gone(EntityUid uid)
    {
        return Paused(uid) || Transform(uid).MapID == MapId.Nullspace;
    }

    private void OnBloom(Entity<WGSkrellDreamSelfComponent> ent, ref WGDreamBloomActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        SpawnAttachedTo(Bloom, Transform(ent).Coordinates);
        _popup.PopupEntity(Loc.GetString("wg-shared-dream-bloom", ("dreamer", ent.Owner)), ent);
    }

    private void OnExamined(Entity<WGSkrellDreamerComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("wg-shared-dream-examine", ("sleeper", Identity.Entity(ent, EntityManager))));
    }

    private void Tell(Entity<WGSkrellDreamHostComponent> ent, string line)
    {
        foreach (var body in Guests(ent).Append(ent))
        {
            if (TryComp<WGSkrellDreamerComponent>(body, out var dreamer) && !TerminatingOrDeleted(dreamer.Self))
                _popup.PopupEntity(Loc.GetString(line), dreamer.Self, dreamer.Self);
        }
    }

    /// <summary>Lets someone who dreamed long enough wake rested, once in a while.</summary>
    private void Rest(EntityUid body, WGSkrellDreamerComponent dreamer)
    {
        var now = _timing.CurTime;
        if (TerminatingOrDeleted(body) || !TryComp<WGSkrellDreamHostComponent>(dreamer.Host, out var host)
            || now - dreamer.Since < host.RestAfter || TryComp<WGSkrellRestedComponent>(body, out var rested) && now < rested.Again)
            return;

        rested = EnsureComp<WGSkrellRestedComponent>(body);
        rested.Until = now + host.RestedFor;
        rested.Again = now + host.RestedEvery;
        _popup.PopupEntity(Loc.GetString("wg-shared-dream-rested"), body, body);
    }

    private void Recover(TimeSpan now)
    {
        var query = EntityQueryEnumerator<WGSkrellRestedComponent, StaminaComponent>();
        while (query.MoveNext(out var uid, out var rested, out var stamina))
        {
            // Only while it comes back by itself, as it does after a moment without strain.
            if (now < rested.Until && !stamina.Critical && stamina.StaminaDamage > 0f && stamina.NextUpdate <= now + LookEvery)
                _stamina.TakeStaminaDamage(uid, -stamina.Decay * rested.Bonus * (float) LookEvery.TotalSeconds, stamina, visual: false);
        }
    }

    private void OnRejuvenate(Entity<WGSkrellRestedComponent> ent, ref RejuvenateEvent args)
    {
        ent.Comp.Again = TimeSpan.Zero;
    }

    #endregion
}
