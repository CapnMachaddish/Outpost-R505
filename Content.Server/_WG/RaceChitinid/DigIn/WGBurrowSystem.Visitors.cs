using System.Linq;
using Content.Server._WG.PlayerAsk;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._WG.RaceChitinid;
using Content.Shared.DoAfter;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Events;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Containers;
using Robust.Shared.Player;

namespace Content.Server._WG.RaceChitinid.DigIn;

/// <summary>Who gets into a burrow, what they can do in there, and how they get out.</summary>
public sealed partial class WGBurrowSystem
{
    private void InitializeVisitors()
    {
        SubscribeLocalEvent<WGBurrowComponent, InteractHandEvent>(OnTouched);
        SubscribeLocalEvent<WGBurrowComponent, WGClimbInBurrowDoAfterEvent>(OnClimbedIn);
        SubscribeLocalEvent<WGBurrowComponent, ContainerIsInsertingAttemptEvent>(OnInsertAttempt);
        SubscribeLocalEvent<WGBurrowComponent, ContainerRelayMovementEntityEvent>(OnMove);
        SubscribeLocalEvent<WGBurrowComponent, EntRemovedFromContainerMessage>(OnSomeoneLeft);
        SubscribeLocalEvent<WGBurrowVisitorComponent, WGAskAcceptedEvent>(OnLetIn);

        SubscribeLocalEvent<WGInBurrowComponent, WGClimbOutBurrowDoAfterEvent>(OnClimbedOut);
        SubscribeLocalEvent<WGInBurrowComponent, EntGotRemovedFromContainerMessage>(OnOut);
        SubscribeLocalEvent<WGInBurrowComponent, AtmosExposedGetAirEvent>(OnGetAir);
        SubscribeLocalEvent<WGInBurrowComponent, InteractionAttemptEvent>(OnInteractAttempt);
        SubscribeLocalEvent<WGInBurrowComponent, ShotAttemptedEvent>(OnShotAttempt);
        SubscribeLocalEvent<WGInBurrowComponent, ThrowAttemptEvent>(OnThrowAttempt);
    }

    #region In

    private void OnTouched(Entity<WGBurrowComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (TryComp<WGInBurrowComponent>(args.User, out var inside))
            TryLeave((args.User, inside));
        else
            TryClimbIn(ent, args.User);
    }

    /// <summary>Climbs into a burrow. Anyone but its digger needs the digger's yes the first time, and asks for it here.</summary>
    public bool TryClimbIn(Entity<WGBurrowComponent> ent, EntityUid user)
    {
        if (!CanClimbIn(ent, user))
            return false;

        if (IsAllowed(ent, user))
            return StartClimb(ent, user);

        // One answer whatever the reason, so that asking doesn't tell where the digger is or how they are.
        if (DiggerNear(ent) is not { } digger || !_ask.TryAsk(user, digger, ent.Comp.Alert, ent.Comp.AskTime))
        {
            _body.Tell(user, Loc.GetString("wg-chitinid-burrow-no-answer"));
            return false;
        }

        EnsureComp<WGBurrowVisitorComponent>(user).Burrow = ent;
        _body.Tell(user, Loc.GetString("wg-chitinid-burrow-ask-self"));
        _popup.PopupEntity(Loc.GetString("wg-chitinid-burrow-ask-digger", ("user", Identity.Entity(user, EntityManager))), ent, digger);
        return true;
    }

    private void OnLetIn(Entity<WGBurrowVisitorComponent> ent, ref WGAskAcceptedEvent args)
    {
        if (!TryComp<WGBurrowComponent>(ent.Comp.Burrow, out var comp) || args.Alert != comp.Alert || !IsDigger(comp, args.Asked))
            return;

        var burrow = new Entity<WGBurrowComponent>(ent.Comp.Burrow, comp);
        comp.Guests.Add(ent);
        if (_blocker.CanInteract(ent, burrow) && CanClimbIn(burrow, ent))
            StartClimb(burrow, ent);
    }

    private bool StartClimb(Entity<WGBurrowComponent> ent, EntityUid user)
    {
        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, ent.Comp.ClimbTime, new WGClimbInBurrowDoAfterEvent(), ent, ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            MultiplyDelay = false,
        });
    }

    private void OnClimbedIn(Entity<WGBurrowComponent> ent, ref WGClimbInBurrowDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        var user = args.User;
        if (!IsAllowed(ent, user) || !CanClimbIn(ent, user))
            return;

        _joints.RecursiveClearJoints(user);
        ent.Comp.Entering = user;
        var inserted = _containers.Insert(user, ent.Comp.Inside);
        ent.Comp.Entering = null;
        if (!inserted)
            return;

        EnsureComp<WGInBurrowComponent>(user).Burrow = ent;
        Ventilate(ent);
        _body.Tell(user, Loc.GetString("wg-chitinid-burrow-in"));
    }

    /// <summary>Whether there is room for someone and they can reach the hole, telling them why not.</summary>
    private bool CanClimbIn(Entity<WGBurrowComponent> ent, EntityUid user)
    {
        string? refusal = null;
        if (!HasComp<MobStateComponent>(user) || !_blocker.CanConsciouslyPerformAction(user) || !_interaction.InRangeUnobstructed(user, ent.Owner))
            refusal = "wg-chitinid-burrow-reach";
        else if (CarriesSomeone(user))
            refusal = "wg-chitinid-burrow-carrying";
        else if (!IsDigger(ent.Comp, user) && ent.Comp.Inside.ContainedEntities.Count(other => HasComp<WGInBurrowComponent>(other) && !IsDigger(ent.Comp, other)) >= ent.Comp.Friends)
            refusal = "wg-chitinid-burrow-full";

        if (refusal == null)
            return true;

        _body.Tell(user, Loc.GetString(refusal));
        return false;
    }

    /// <summary>Whether someone has another person on them, in a bag or in their arms.</summary>
    private bool CarriesSomeone(EntityUid uid)
    {
        var children = Transform(uid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (HasComp<HumanoidAppearanceComponent>(child) || CarriesSomeone(child))
                return true;
        }

        return false;
    }

    private bool IsAllowed(Entity<WGBurrowComponent> ent, EntityUid user)
    {
        return IsDigger(ent.Comp, user) || ent.Comp.Guests.Contains(user);
    }

    private bool IsDigger(WGBurrowComponent burrow, EntityUid user)
    {
        return burrow.Player is { } player
            ? CompOrNull<ActorComponent>(user)?.PlayerSession.UserId == player
            : burrow.Digger == user;
    }

    /// <summary>The body of the digger, if it is in the burrow or close by.</summary>
    private EntityUid? DiggerNear(Entity<WGBurrowComponent> ent)
    {
        var digger = ent.Comp.Player is { } player
            ? _players.TryGetSessionById(player, out var session) ? session.AttachedEntity : null
            : ent.Comp.Digger;
        return digger is { } body && !TerminatingOrDeleted(body) && _transform.InRange(ent.Owner, body, ent.Comp.AskRange) ? body : null;
    }

    /// <summary>
    /// Nobody is put in from outside, or thrown in. What those inside drop stays with them, so that nothing can be
    /// dropped out of the hole.
    /// </summary>
    private void OnInsertAttempt(Entity<WGBurrowComponent> ent, ref ContainerIsInsertingAttemptEvent args)
    {
        if (args.Container.ID != WGBurrowComponent.ContainerId || args.EntityUid == ent.Comp.Entering)
            return;

        if (!HasComp<ItemComponent>(args.EntityUid) || HasComp<MobStateComponent>(args.EntityUid) || CarriesSomeone(args.EntityUid) || !IsOccupied(ent.Comp))
            args.Cancel();
    }

    #endregion

    #region Inside

    private void OnGetAir(Entity<WGInBurrowComponent> ent, ref AtmosExposedGetAirEvent args)
    {
        if (args.Handled || !TryComp<WGBurrowComponent>(ent.Comp.Burrow, out var burrow))
            return;

        args.Gas = burrow.Air;
        args.Handled = true;
    }

    /// <summary>They reach what is in the burrow with them, and the way out, and nothing else.</summary>
    private void OnInteractAttempt(Entity<WGInBurrowComponent> ent, ref InteractionAttemptEvent args)
    {
        if (args.Target is { } target && !IsWithin(target, ent.Comp.Burrow))
            args.Cancelled = true;
    }

    private void OnShotAttempt(Entity<WGInBurrowComponent> ent, ref ShotAttemptedEvent args)
    {
        args.Cancel();
    }

    private void OnThrowAttempt(Entity<WGInBurrowComponent> ent, ref ThrowAttemptEvent args)
    {
        args.Cancel();
    }

    private bool IsWithin(EntityUid uid, EntityUid burrow)
    {
        while (uid.IsValid() && !TerminatingOrDeleted(uid))
        {
            if (uid == burrow)
                return true;

            uid = Transform(uid).ParentUid;
        }

        return false;
    }

    #endregion

    #region Out

    private void OnMove(Entity<WGBurrowComponent> ent, ref ContainerRelayMovementEntityEvent args)
    {
        if (TryComp<WGInBurrowComponent>(args.Entity, out var inside))
            TryLeave((args.Entity, inside));
    }

    /// <summary>Starts climbing out. Cuffs and a lack of hands don't keep anyone in.</summary>
    public bool TryLeave(Entity<WGInBurrowComponent> ent)
    {
        if (_doAfter.IsRunning(ent.Comp.Leaving) || !_blocker.CanMove(ent) || !TryComp<WGBurrowComponent>(ent.Comp.Burrow, out var burrow))
            return false;

        var args = new DoAfterArgs(EntityManager, ent, burrow.ClimbTime, new WGClimbOutBurrowDoAfterEvent(), ent)
        {
            RequireCanInteract = false,
            MultiplyDelay = false,
        };
        if (!_doAfter.TryStartDoAfter(args, out var id))
            return false;

        ent.Comp.Leaving = id;
        _body.Tell(ent, Loc.GetString("wg-chitinid-burrow-leave"));
        return true;
    }

    private void OnClimbedOut(Entity<WGInBurrowComponent> ent, ref WGClimbOutBurrowDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || !_blocker.CanMove(ent) || !TryComp<WGBurrowComponent>(ent.Comp.Burrow, out var burrow))
            return;

        args.Handled = true;
        _containers.Remove(ent.Owner, burrow.Inside, force: true, destination: WayOut(ent.Comp.Burrow));
    }

    private void OnOut(Entity<WGInBurrowComponent> ent, ref EntGotRemovedFromContainerMessage args)
    {
        if (args.Container.Owner == ent.Comp.Burrow)
            RemComp<WGInBurrowComponent>(ent);
    }

    private void OnSomeoneLeft(Entity<WGBurrowComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID == WGBurrowComponent.ContainerId && HasComp<MobStateComponent>(args.Entity))
            ent.Comp.FallsAt = _timing.CurTime + ent.Comp.EmptyTime;
    }

    #endregion
}
