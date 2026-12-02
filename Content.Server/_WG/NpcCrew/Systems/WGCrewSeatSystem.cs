using System.Linq;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.HTN;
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
/// Buckles a pilot or gunner into a free chair within reach of his console while he holds it, so a ram or a hit on the
/// hull doesn't knock him down, and unbuckles him once he leaves his post. With no chair to be had he stands, as before.
/// </summary>
public sealed partial class WGCrewSeatSystem : EntitySystem
{
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IGameTiming _timing = default!;

    /// <summary>Blackboard key holding the chair a crewman walks to before taking his console.</summary>
    public const string SeatKey = "WGCrewSeat";

    /// <summary>How far a chair may be from the console it serves: a tile off, diagonals included, inside interaction range.</summary>
    private const float SeatReach = SharedInteractionSystem.InteractionRange - 0.05f;

    /// <summary>Added to an unanchored chair's squared distance, so any anchored chair in reach comes before it.</summary>
    private const float LoosePenalty = SeatReach * SeatReach;

    /// <summary>Added for a chair a pilot would have to take from a gunner, so any chair that is free comes before it.</summary>
    private const float BumpPenalty = LoosePenalty * 2f;

    /// <summary>How often a crewman standing at his post looks for a chair again.</summary>
    private static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(3);

    /// <summary>How long he leaves his chair be after someone else unbuckled him from it.</summary>
    private static readonly TimeSpan UnbuckledRetry = TimeSpan.FromSeconds(15);

    /// <summary>How long a chair he couldn't reach or work from is passed over.</summary>
    private static readonly TimeSpan AvoidTime = TimeSpan.FromSeconds(30);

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

            // A player in the body decides for himself.
            if (HasComp<ActorComponent>(uid))
            {
                comp.Seat = null;
                continue;
            }

            if (buckle.BuckledTo != seat)
            {
                comp.Seat = null;
                comp.SitAgainAfter = now + UnbuckledRetry;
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

    /// <summary>The console a crewman holds as pilot or gunner, or null when he is off post.</summary>
    private EntityUid? PostConsole(EntityUid uid)
    {
        if (TryComp<WGPilotDutyComponent>(uid, out var pilot) && pilot.AtHelm
            && CompOrNull<Content.Shared.Shuttles.Components.PilotComponent>(uid)?.Console is { } helm)
            return helm;
        if (TryComp<WGGunnerDutyComponent>(uid, out var gunner) && gunner.AtConsole && gunner.Console is { } console)
            return console;
        return null;
    }

    /// <summary>At his post: seated, or now and then looking for a chair.</summary>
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
    /// Buckles the crewman into a free chair in reach of both him and the console. False, and no harm done, when there
    /// is none or he is already sitting.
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

        // Only a gunner can still sit there now (SeatFree), and he gets up for the pilot and works his guns standing.
        if (TryComp<StrapComponent>(seat, out var strap))
        {
            foreach (var other in strap.BuckledEntities.ToArray())
            {
                if (other != uid)
                    Unseat(other);
            }
        }

        if (!_buckle.TryBuckle(uid, uid, seat, buckle, popup: false))
            return false;

        // The chair was picked for its reach, but a buckle offset or a wall corner can still put the console out of it.
        if (!_interaction.InRangeUnobstructed(uid, console))
        {
            _buckle.Unbuckle((uid, buckle), uid);
            comp.Unusable[seat] = _timing.CurTime + AvoidTime;
            return false;
        }

        comp.Seat = seat;
        return true;
    }

    /// <summary>Unbuckles the crewman from the chair he took at his post, if he still sits in it.</summary>
    public void Unseat(Entity<WGCrewSeatComponent?> ent)
    {
        if (!Resolve(ent, ref ent.Comp, false) || ent.Comp.Seat is not { } seat)
            return;

        ent.Comp.Seat = null;
        if (CompOrNull<BuckleComponent>(ent)?.BuckledTo == seat)
            _buckle.Unbuckle(ent.Owner, ent.Owner);
    }

    /// <summary>Records the chair a crewman sets out for; one he never reaches is passed over for a while.</summary>
    public void StartWalk(EntityUid uid, EntityUid seat)
    {
        EnsureComp<WGCrewSeatComponent>(uid).Walking = seat;
    }

    /// <summary>
    /// The free chair nearest the console within <see cref="SeatReach"/> of it, with a clear line to it. With
    /// <paramref name="walk"/>, a chair he set out for and never reached is passed over too. None while he waits out
    /// being unbuckled.
    /// </summary>
    public bool TryFindSeat(EntityUid uid, EntityUid console, bool walk, out EntityUid seat)
    {
        return TryFindSeat(uid, console, walk, null, out seat);
    }

    /// <summary><see cref="TryFindSeat(EntityUid, EntityUid, bool, out EntityUid)"/>, counting only chairs within <paramref name="reach"/> of him when given.</summary>
    private bool TryFindSeat(EntityUid uid, EntityUid console, bool walk, float? reach, out EntityUid seat)
    {
        seat = default;
        if (TerminatingOrDeleted(console) || Transform(console) is not { GridUid: { } grid } consoleXform)
            return false;

        var now = _timing.CurTime;
        var comp = CompOrNull<WGCrewSeatComponent>(uid);
        if (comp != null)
        {
            if (now < comp.SitAgainAfter)
                return false;

            Expire(comp.Unreachable, now);
            Expire(comp.Unusable, now);
            if (walk && comp.Walking is { } missed && !SeatWalkRunning(uid))
            {
                comp.Unreachable[missed] = now + AvoidTime;
                comp.Walking = null;
            }
        }

        var there = _transform.GetWorldPosition(consoleXform);
        var best = float.MaxValue;
        _straps.Clear();
        _lookup.GetEntitiesInRange(consoleXform.Coordinates, SeatReach, _straps);
        foreach (var (strap, strapComp) in _straps)
        {
            var xform = Transform(strap);
            if (xform.GridUid != grid || !strapComp.Enabled || strapComp.Position != StrapPosition.Stand
                || !HasComp<WGCockpitSeatComponent>(strap) || !SeatFree(uid, strap, strapComp, out var bump)
                || comp != null && (comp.Unusable.ContainsKey(strap) || walk && comp.Unreachable.ContainsKey(strap)))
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
    /// Nobody else sits in it or is headed for it, or for a pilot, only a crew gunner, who gives it up to him;
    /// <paramref name="bump"/> says so.
    /// </summary>
    private bool SeatFree(EntityUid uid, EntityUid seat, StrapComponent strap, out bool bump)
    {
        bump = false;
        var pilot = Pilots(uid);
        foreach (var buckled in strap.BuckledEntities)
        {
            if (buckled == uid)
                continue;
            if (!pilot || !Yields(buckled, seat))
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

    /// <summary>Whether the crewman flies the ship or is meant to: the helm comes first for a chair.</summary>
    private bool Pilots(EntityUid uid)
    {
        return CompOrNull<WGPilotDutyComponent>(uid)?.AtHelm == true
               || CompOrNull<WGCrewComponent>(uid)?.Duty == WGCrewDuties.Pilot;
    }

    /// <summary>A crew gunner who sat down in this chair at his post, and gives it up to a pilot.</summary>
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

        foreach (var task in plan.Tasks)
        {
            if (task.Operator is WGPickGunneryOperator { Seat: true } or WGPickHelmOperator { Seat: true })
                return true;
        }

        return false;
    }

    private static void Expire(Dictionary<EntityUid, TimeSpan> avoided, TimeSpan now)
    {
        if (avoided.Count == 0)
            return;

        foreach (var (seat, until) in avoided)
        {
            if (until <= now)
                avoided.Remove(seat);
        }
    }
}
