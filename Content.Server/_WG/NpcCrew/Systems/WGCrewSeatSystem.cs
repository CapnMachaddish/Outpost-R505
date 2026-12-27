using Content.Server._WG.Numob.HTN;
using System.Linq;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.HTN;
using Content.Server._WG.Numob;
using Content.Server.NPC.HTN;
using Content.Shared._WG.Cockpit;
using Content.Shared._WG.NpcCrew;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Interaction;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._WG.NpcCrew.Systems;

/// <summary>
/// Buckles a pilot or gunner into a free chair within reach of its console while it holds it, so a ram or a hit on the
/// hull doesn't knock it down, and unbuckles it once it leaves its post. With no chair to be had it stands, as before.
/// </summary>
public sealed partial class WGCrewSeatSystem : EntitySystem
{
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MobErrandSystem _errands = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IGameTiming _timing = default!;

    /// <summary>Blackboard key holding the chair a crewman walks to before taking its console.</summary>
    public const string SeatKey = "WGCrewSeat";

    /// <summary>How far a chair may be from the console it serves: a tile off, diagonals included, inside interaction range.</summary>
    private const float SeatReach = SharedInteractionSystem.InteractionRange - 0.05f;

    /// <summary>Added to an unanchored chair's squared distance, so any anchored chair in reach comes before it.</summary>
    private const float LoosePenalty = SeatReach * SeatReach;

    /// <summary>Added for a chair a pilot would have to take from a gunner, so any chair that is free comes before it.</summary>
    private const float BumpPenalty = LoosePenalty * 2f;

    /// <summary>How often a crewman standing at its post looks for a chair again.</summary>
    private static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(3);

    /// <summary>How long it leaves its chair be after someone else unbuckled it from it.</summary>
    private static readonly TimeSpan UnbuckledRetry = TimeSpan.FromSeconds(15);

    /// <summary>How long a chair it couldn't reach or work from is passed over.</summary>
    private static readonly TimeSpan AvoidTime = TimeSpan.FromSeconds(30);

    /// <summary>The reject list of chairs it set out for and never reached, only passed over when it walks to one.</summary>
    private const string UnreachableKind = "WGCrewSeatWalk";

    /// <summary>Sitting-claim priorities: a pilot's chair outranks a gunner's, and both outrank a crewman sitting out a break.</summary>
    public const int PilotSeatPriority = 30;
    public const int GunnerSeatPriority = 20;

    private readonly HashSet<Entity<StrapComponent>> _straps = new();

    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(WGPilotDutySystem));
        UpdatesAfter.Add(typeof(WGGunnerDutySystem));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;

        var seated = EntityQueryEnumerator<WGCrewSeatComponent, BuckleComponent>();
        while (seated.MoveNext(out var uid, out var comp, out var buckle))
        {
            if (comp.Seat is not { } seat)
                continue;

            // A player in the body decides for itself.
            if (HasComp<ActorComponent>(uid))
            {
                comp.Seat = null;
                _errands.Release(uid, seat);
                continue;
            }

            if (buckle.BuckledTo != seat)
            {
                comp.Seat = null;
                comp.SitAgainAfter = now + UnbuckledRetry;
                _errands.Release(uid, seat);
                continue;
            }

            if (PostConsole(uid) == null)
                Unseat((uid, comp));
        }

        var pilots = EntityQueryEnumerator<WGPilotDutyComponent>();
        while (pilots.MoveNext(out var uid, out var duty))
        {
            if (duty.AtHelm && PostConsole(uid) is { } helm)
                Keep(uid, helm, now);
        }

        var gunners = EntityQueryEnumerator<WGGunnerDutyComponent>();
        while (gunners.MoveNext(out var uid, out var duty))
        {
            if (duty.AtConsole && duty.Console is { } console)
                Keep(uid, console, now);
        }
    }

    /// <summary>The console a crewman holds as pilot or gunner, or null when it is off post.</summary>
    private EntityUid? PostConsole(EntityUid uid)
    {
        if (TryComp<WGPilotDutyComponent>(uid, out var pilot) && pilot.AtHelm
            && CompOrNull<Content.Shared.Shuttles.Components.PilotComponent>(uid)?.Console is { } helm)
            return helm;
        if (TryComp<WGGunnerDutyComponent>(uid, out var gunner) && gunner.AtConsole && gunner.Console is { } console)
            return console;
        return null;
    }

    /// <summary>At its post: seated, or now and then looking for a chair.</summary>
    private void Keep(EntityUid uid, EntityUid console, TimeSpan now)
    {
        if (HasComp<ActorComponent>(uid) || !HasComp<BuckleComponent>(uid))
            return;

        var comp = EnsureComp<WGCrewSeatComponent>(uid);
        comp.Walking = null;
        if (comp.Seat != null || now < comp.NextTry)
            return;

        comp.NextTry = now + RetryInterval;
        TrySeat(uid, console);
    }

    /// <summary>
    /// Buckles the crewman into a free chair in reach of both it and the console. False, and no harm done, when there
    /// is none or it is already sitting.
    /// </summary>
    public bool TrySeat(EntityUid uid, EntityUid console)
    {
        if (HasComp<ActorComponent>(uid) || !TryComp<BuckleComponent>(uid, out var buckle))
            return false;

        var comp = EnsureComp<WGCrewSeatComponent>(uid);
        if (buckle.BuckledTo is { } current)
            return current == comp.Seat;

        if (!TryFindSeat(uid, console, false, buckle.Range, out var seat))
            return false;

        // Only a gunner or a crewman on a break can still sit there now (SeatFree): the claim tells a break sitter's
        // plan it is over, and either gets up; a gunner works its guns standing.
        if (!_errands.TryClaim(uid, seat, MobClaimPurpose.Sitting, SeatPriority(uid)))
            return false;
        if (TryComp<StrapComponent>(seat, out var strap))
        {
            foreach (var other in strap.BuckledEntities.ToArray())
            {
                if (other == uid)
                    continue;
                if (CompOrNull<WGCrewSeatComponent>(other)?.Seat == seat)
                    Unseat(other);
                else if (!HasComp<ActorComponent>(other))
                    _buckle.Unbuckle(other, other);
            }
        }

        if (!_buckle.TryBuckle(uid, uid, seat, buckle, popup: false))
        {
            _errands.Release(uid, seat);
            return false;
        }

        // The chair was picked for its reach, but a buckle offset or a wall corner can still put the console out of it.
        if (!_interaction.InRangeUnobstructed(uid, console))
        {
            _buckle.Unbuckle((uid, buckle), uid);
            _errands.Release(uid, seat);
            _errands.Reject(uid, seat, AvoidTime);
            return false;
        }

        comp.Seat = seat;
        return true;
    }

    /// <summary>Unbuckles the crewman from the chair it took at its post, if it still sits in it.</summary>
    public void Unseat(Entity<WGCrewSeatComponent?> ent)
    {
        if (!Resolve(ent, ref ent.Comp, false) || ent.Comp.Seat is not { } seat)
            return;

        ent.Comp.Seat = null;
        _errands.Release(ent.Owner, seat);
        if (CompOrNull<BuckleComponent>(ent)?.BuckledTo == seat)
            _buckle.Unbuckle(ent.Owner, ent.Owner);
    }

    /// <summary>Records and claims the chair a crewman sets out for; one it never reaches is passed over for a while.</summary>
    public bool StartWalk(EntityUid uid, EntityUid seat)
    {
        if (!_errands.TryClaim(uid, seat, MobClaimPurpose.Sitting, SeatPriority(uid), AvoidTime))
            return false;

        EnsureComp<WGCrewSeatComponent>(uid).Walking = seat;
        return true;
    }

    /// <summary>
    /// As a new walk to a chair starts: the chair it set out for last time and never reached is passed over for a
    /// while.
    /// </summary>
    public void EndMissedWalk(EntityUid uid)
    {
        if (!TryComp<WGCrewSeatComponent>(uid, out var comp) || comp.Walking is not { } missed)
            return;

        _errands.Reject(uid, missed, AvoidTime, UnreachableKind);
        if (comp.Seat != missed)
            _errands.Release(uid, missed);
        comp.Walking = null;
    }

    /// <summary>
    /// The free chair nearest the console within <see cref="SeatReach"/> of it, with a clear line to it. With
    /// <paramref name="walk"/>, a chair it set out for and never reached is passed over too. None while it waits out
    /// being unbuckled. Changes nothing, so planning may call it.
    /// </summary>
    public bool TryFindSeat(EntityUid uid, EntityUid console, bool walk, out EntityUid seat)
    {
        return TryFindSeat(uid, console, walk, null, out seat);
    }

    /// <summary><see cref="TryFindSeat(EntityUid, EntityUid, bool, out EntityUid)"/>, counting only chairs within <paramref name="reach"/> of it when given.</summary>
    private bool TryFindSeat(EntityUid uid, EntityUid console, bool walk, float? reach, out EntityUid seat)
    {
        seat = default;
        if (TerminatingOrDeleted(console) || Transform(console) is not { GridUid: { } grid } consoleXform)
            return false;

        var comp = CompOrNull<WGCrewSeatComponent>(uid);
        if (comp != null && _timing.CurTime < comp.SitAgainAfter)
            return false;

        // A walk it set out on that is no longer running missed its chair; EndMissedWalk records it as the next walk starts.
        var missed = walk && comp?.Walking is { } walking && !SeatWalkRunning(uid) ? walking : (EntityUid?) null;

        var there = _transform.GetWorldPosition(consoleXform);
        var best = float.MaxValue;
        _straps.Clear();
        _lookup.GetEntitiesInRange(consoleXform.Coordinates, SeatReach, _straps);
        foreach (var (strap, strapComp) in _straps)
        {
            var xform = Transform(strap);
            if (xform.GridUid != grid || !strapComp.Enabled || strapComp.Position != StrapPosition.Stand
                || !HasComp<WGCockpitSeatComponent>(strap) || !SeatFree(uid, strap, strapComp, out var bump)
                || _errands.RejectedFor(uid, strap)
                || walk && (strap == missed || _errands.RejectedFor(uid, strap, UnreachableKind)))
                continue;

            // A loose office chair rolls off when the hull is hit; a bolted one is taken first. A pilot takes a gunner's
            // chair only when no other will do.
            var distance = (_transform.GetWorldPosition(xform) - there).LengthSquared()
                           + (xform.Anchored ? 0f : LoosePenalty) + (bump ? BumpPenalty : 0f);
            if (distance >= best
                || !_interaction.InRangeUnobstructed(_transform.GetMapCoordinates(strap, xform), console, SeatReach,
                    predicate: other => other == strap || other == uid)
                || reach is { } range
                    && !_interaction.InRangeUnobstructed(uid, strap, range, predicate: other => other == uid || other == strap))
                continue;

            best = distance;
            seat = strap;
        }

        return best < float.MaxValue;
    }

    /// <summary>
    /// Nobody else sits in it, is headed for it or holds a claim on it as high as its, or only someone who gives it up
    /// to it: a crew gunner to a pilot, or a crewman sitting out a break; <paramref name="bump"/> says so.
    /// </summary>
    private bool SeatFree(EntityUid uid, EntityUid seat, StrapComponent strap, out bool bump)
    {
        bump = false;
        var pilot = Pilots(uid);
        var priority = SeatPriority(uid);
        if (_errands.ClaimedByOther(uid, seat, priority))
            return false;

        foreach (var buckled in strap.BuckledEntities)
        {
            if (buckled == uid)
                continue;
            if (!(pilot && Yields(buckled, seat)) && !Sitter(buckled, seat))
                return false;
            bump = true;
        }

        var others = EntityQueryEnumerator<WGCrewSeatComponent>();
        while (others.MoveNext(out var other, out var comp))
        {
            if (other == uid || comp.Seat != seat && (comp.Walking != seat || !SeatWalkRunning(other)))
                continue;
            if (!pilot || Pilots(other))
                return false;
            bump = true;
        }

        return true;
    }

    /// <summary>The priority of the crewman's claim on a chair at its post.</summary>
    private int SeatPriority(EntityUid uid)
    {
        return Pilots(uid) ? PilotSeatPriority : GunnerSeatPriority;
    }

    /// <summary>
    /// An NPC sitting in the chair on a lower Sitting claim, such as a crewman on a break: it gets up for a post.
    /// Anyone else buckled there, a captive or a player, keeps it.
    /// </summary>
    private bool Sitter(EntityUid buckled, EntityUid seat)
    {
        return !HasComp<ActorComponent>(buckled)
               && _errands.TryGetClaim(seat, out var owner, out var purpose, out var priority)
               && owner == buckled && purpose == MobClaimPurpose.Sitting && priority < GunnerSeatPriority;
    }

    /// <summary>Whether the crewman flies the ship or is meant to: the shuttle console comes first for a chair.</summary>
    private bool Pilots(EntityUid uid)
    {
        return CompOrNull<WGPilotDutyComponent>(uid)?.AtHelm == true
               || CompOrNull<WGCrewComponent>(uid)?.Duty == WGCrewDuties.Pilot;
    }

    /// <summary>A crew gunner who sat down in this chair at its post, and gives it up to a pilot.</summary>
    private bool Yields(EntityUid buckled, EntityUid seat)
    {
        return !Pilots(buckled) && !HasComp<ActorComponent>(buckled)
               && CompOrNull<WGCrewSeatComponent>(buckled)?.Seat == seat;
    }

    /// <summary>Whether the crewman's running plan is still the walk to a chair.</summary>
    private bool SeatWalkRunning(EntityUid uid)
    {
        if (!TryComp<HTNComponent>(uid, out var htn) || htn.Plan is not { } plan)
            return false;

        return plan.Owns(MobPlanPurpose.ConsoleSeat);
    }
}
