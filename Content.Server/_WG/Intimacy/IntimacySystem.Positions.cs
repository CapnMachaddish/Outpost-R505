using System.Linq;
using System.Numerics;
using Content.Shared._WG.CharacterSize;
using Content.Shared._WG.Intimacy;
using Content.Shared._White.Standing;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Climbing.Components;
using Content.Shared.Climbing.Systems;
using Content.Shared.Interaction;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Content.Shared.Traits.Assorted;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Intimacy;

public sealed partial class IntimacySystem
{
    [Dependency] private SharedLayingDownSystem _laying = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private ClimbSystem _climb = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private RotateToFaceSystem _rotate = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private InteractionPosture Posture(EntityUid uid)
    {
        if (TryComp<BuckleComponent>(uid, out var buckle) && buckle.BuckledTo is { } seat)
            return TryComp<StrapComponent>(seat, out var strap) && strap.Position == StrapPosition.Down
                ? InteractionPosture.Reclining : InteractionPosture.Seated;
        if (TryComp<StandingStateComponent>(uid, out var standing) && standing.CurrentState != StandingState.Standing)
            return InteractionPosture.Lying;
        if (TryComp<ClimbingComponent>(uid, out var climbing) && climbing.IsClimbing)
            return InteractionPosture.Elevated;
        return InteractionPosture.Standing;
    }

    /// <summary>Turn once when an action starts. Seated and prone players keep their orientation.</summary>
    private void Face(EntityUid uid, EntityUid partner)
    {
        if (Posture(uid) is InteractionPosture.Standing or InteractionPosture.Elevated && _blocker.CanMove(uid))
            _rotate.TryFaceCoordinates(uid, _transform.GetWorldPosition(partner));
    }

    private void DescribePosition(Session session, Participant who, IntimacyView view)
    {
        var partner = session.Other(who).Body;
        view.Posture = Posture(who.Body);
        view.PartnerPosture = Posture(partner);
        if (session.Phase == IntimacyPhase.Idle)
            view.Positions = Options(who.Body).Keys.OrderBy(p => p).ToArray();
        DescribeHold(session, who, view);
        view.Self = GetNetEntity(who.Body);
        view.PartnerBody = GetNetEntity(partner);
        if (Pairing && !session.Solo && !session.Discreet)
            view.Layer = session.Front == null ? InteractionLayer.Automatic
                : session.Front == who ? InteractionLayer.Self : InteractionLayer.Partner;
        if (session.Hold == null && !session.Posed && session.Phase is not (IntimacyPhase.Active or IntimacyPhase.Attached))
            return;

        view.Started = session.Started;
        var lead = session.Initiator.Body;
        var other = session.Other(session.Initiator).Body;
        var seat = SeatOf(lead, other) ?? SeatOf(other, lead);
        if (seat == null && (view.Posture == InteractionPosture.Elevated || view.PartnerPosture == InteractionPosture.Elevated))
        {
            var surface = view.Posture == InteractionPosture.Elevated ? who.Body : partner;
            foreach (var table in _lookup.GetEntitiesInRange<ClimbableComponent>(Transform(surface).Coordinates, 0.6f))
            {
                if (MetaData(table.Owner).EntityPrototype is { } prototype
                    && _proto.EnumerateAllParents<EntityPrototype>(prototype.ID, includeSelf: true).Any(p => p.id == "TableBase"))
                {
                    seat = table.Owner;
                    break;
                }
            }
        }
        if (seat is { } furniture)
            view.Furniture = GetNetEntity(furniture);
    }

    /// <summary>What someone is buckled to, unless that is their partner or whoever carries them.</summary>
    private EntityUid? SeatOf(EntityUid uid, EntityUid partner)
    {
        return CompOrNull<BuckleComponent>(uid)?.BuckledTo is { } seat && seat != partner
            && !HasComp<WGShoulderRideComponent>(seat) ? seat : null;
    }

    /// <summary>Offer the closest reachable member of each furniture family, excluding occupied straps.</summary>
    private Dictionary<PositionChange, EntityUid> Options(EntityUid uid)
    {
        var options = new Dictionary<PositionChange, EntityUid>();
        if (HasComp<KnockedDownComponent>(uid) || HasComp<LegsParalyzedComponent>(uid) || HeldStill(uid))
            return options;

        if (TryComp<BuckleComponent>(uid, out var buckle) && buckle.Buckled)
        {
            options.Add(PositionChange.Leave, uid);
            return options;
        }

        if (!_blocker.CanMove(uid) || !TryComp<StandingStateComponent>(uid, out var state)
            || state.CurrentState == StandingState.GettingUp)
            return options;

        var standing = state.CurrentState == StandingState.Standing;
        if (HasComp<LayingDownComponent>(uid))
            options.Add(standing ? PositionChange.Lie : PositionChange.Stand, uid);
        if (!standing)
            return options;

        const float seatReach = 1.5f;
        var origin = Transform(uid).Coordinates;
        var world = _transform.GetWorldPosition(uid);
        if (buckle != null)
        {
            foreach (var seat in _lookup.GetEntitiesInRange<StrapComponent>(origin, seatReach))
            {
                if (!seat.Comp.Enabled || seat.Comp.BuckledEntities.Count != 0
                    || !_blocker.CanInteract(uid, seat.Owner)
                    || !_interaction.InRangeUnobstructed(uid, seat.Owner, seatReach, popup: false))
                    continue;
                Consider(seat.Owner, PositionChange.Bed, "Bed");
                var posture = seat.Comp.Position == StrapPosition.Down ? PositionChange.Recline : PositionChange.Sit;
                Consider(seat.Owner, posture, "SeatBase");
            }
        }

        if (TryComp<ClimbingComponent>(uid, out var climbing) && climbing.CanClimb && !climbing.IsClimbing)
        {
            // Shorter than drag-to-climb, and measured to the surface's center.
            const float climbReach = 1f;
            foreach (var surface in _lookup.GetEntitiesInRange<ClimbableComponent>(origin, climbReach))
            {
                if (Vector2.DistanceSquared(world, _transform.GetWorldPosition(surface.Owner)) <= climbReach * climbReach
                    && _climb.CanVault(surface.Comp, uid, surface.Owner, out _))
                    Consider(surface.Owner, PositionChange.Table, "TableBase");
            }
        }

        return options;

        void Consider(EntityUid target, PositionChange change, string family)
        {
            if (MetaData(target).EntityPrototype is not { } prototype
                || !_proto.EnumerateAllParents<EntityPrototype>(prototype.ID, includeSelf: true).Any(p => p.id == family))
                return;

            if (!options.TryGetValue(change, out var nearest)
                || Vector2.DistanceSquared(world, _transform.GetWorldPosition(target))
                < Vector2.DistanceSquared(world, _transform.GetWorldPosition(nearest)))
                options[change] = target;
        }
    }

    /// <summary>Recompute eligibility at click time and delegate all movement to normal gameplay systems.</summary>
    private bool ChangePosition(EntityUid uid, PositionChange change)
    {
        if (!Options(uid).TryGetValue(change, out var target))
            return false;

        return change switch
        {
            PositionChange.Lie => _laying.TryLieDown(uid),
            PositionChange.Stand => _laying.TryStandUp(uid),
            PositionChange.Sit or PositionChange.Bed or PositionChange.Recline =>
                _buckle.TryBuckle(uid, uid, target, popup: false),
            PositionChange.Leave => _buckle.TryUnbuckle(uid, uid, popup: false),
            PositionChange.Table => _climb.TryClimb(uid, uid, target, out _),
            _ => false,
        };
    }
}
