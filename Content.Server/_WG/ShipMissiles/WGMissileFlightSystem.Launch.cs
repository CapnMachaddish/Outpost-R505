using System.Numerics;
using Content.Server._Mono.Projectiles.TargetSeeking;
using Content.Shared._WG.ShipMissiles;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.Server._WG.ShipMissiles;

/// <summary>Launch side of a missile: the bearing it is handed at release, and the wider lock it gets while stabilising.</summary>
public sealed partial class WGMissileFlightSystem
{
    /// <summary>
    /// The direction the release impulse goes in: the designated point if the console named one, else the locked
    /// target, clamped to what the missile can take off the rail and blended by <see cref="WGMissileFlightComponent.SnapFraction"/>.
    /// </summary>
    private Vector2 LaunchBearing(TransformComponent xform, WGMissileFlightComponent flight,
        TargetSeekingComponent? carrier, Vector2 ownPos, Vector2 nose)
    {
        var goal = nose;

        if (flight.Designated is { } designated && designated.MapId == xform.MapID)
            goal = designated.Position - ownPos;
        else if (carrier?.CurrentTarget is { } target && !TerminatingOrDeleted(target))
        {
            var targetXform = Transform(target);
            if (targetXform.MapID == xform.MapID)
            {
                // For grid targets, use the center of the grid's AABB instead of its origin
                if (TryComp<MapGridComponent>(target, out var grid))
                    goal = _transform.ToMapCoordinates(new EntityCoordinates(target, grid.LocalAABB.Center)).Position - ownPos;
                else
                    goal = _transform.GetWorldPosition(targetXform) - ownPos;
            }
        }

        if (goal.LengthSquared() <= 0f)
            return nose;

        goal = MissileGuidance.ClampBearing(nose, goal, flight.LaunchOffBoresight);
        return MissileGuidance.BlendDirection(nose, goal, flight.SnapFraction);
    }

    /// <summary>
    /// Locks the nearest seekable hull inside the transient's wider cone, which upstream's own narrow scan arc would
    /// miss. Once the transient ends, upstream's rules take over again.
    /// </summary>
    private void AcquireAtLaunch(EntityUid uid, TransformComponent xform, WGMissileFlightComponent flight,
        TargetSeekingComponent carrier, Vector2 ownPos)
    {
        // A missile without diverters can't steer onto a lock, so it must not raise one.
        if (flight.LaunchAcquireCone <= 0f || flight.LaunchAcquireRange <= 0f || flight.Divert0 <= 0f ||
            carrier.SeekingDisabled)
            return;

        var nose = _transform.GetWorldRotation(xform).ToWorldVec();
        var shooterGrid = _projectiles.TryGetComponent(uid, out var projectile) && projectile.Shooter is { } shooter
            ? Transform(shooter).GridUid
            : null;

        EntityUid? best = null;
        var bestDistance = float.MaxValue;

        var query = EntityQueryEnumerator<TargetSeekingTargetComponent, TransformComponent>();
        while (query.MoveNext(out var markerUid, out _, out var markerXform))
        {
            if (markerXform.MapID != xform.MapID)
                continue;

            // For grid markers, use the center of the grid's AABB instead of its origin
            var position = TryComp<MapGridComponent>(markerUid, out var grid)
                ? _transform.ToMapCoordinates(new EntityCoordinates(markerUid, grid.LocalAABB.Center)).Position
                : _transform.GetWorldPosition(markerXform);
            var distance = Vector2.Distance(ownPos, position);
            if (distance > flight.LaunchAcquireRange || distance >= bestDistance)
                continue;

            if (!MissileGuidance.WithinCone(position - ownPos, nose, flight.LaunchAcquireCone))
                continue;

            var target = markerXform.GridUid ?? markerUid;
            if (markerXform.GridUid != null && markerXform.GridUid == shooterGrid)
                continue;

            if (_wgHack.IsLockedOut(shooterGrid, target))
                continue;

            best = target;
            bestDistance = distance;
        }

        if (best != null)
            _targetSeeking.SetSeekerTarget((uid, carrier), best.Value, xform);
    }
}
