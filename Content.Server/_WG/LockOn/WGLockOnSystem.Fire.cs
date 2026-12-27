using Content.Server._Mono.Projectiles.TargetGuided;
using Content.Server._Mono.Projectiles.TargetSeeking;
using Content.Server._WG.BoardingAction;
using Content.Server._WG.ShipMissiles;
using Content.Shared._WG.LockOn;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.LockOn;

public sealed partial class WGLockOnSystem
{
    [Dependency] private TargetSeekingSystem _targetSeeking = default!;
    [Dependency] private WGHackHarpoonSystem _wgHack = default!; // WOLFGATE(BoardingAction)

    /// <summary>How long one fire command keeps applying the ship's lock to that weapon's projectiles.</summary>
    public static readonly TimeSpan ShotLifetime = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Records the ship's lock on each weapon a console is about to fire, so the projectiles it spawns can be
    /// pointed at the locked target before their first guidance tick.
    /// </summary>
    internal void MarkFire(EntityUid console, List<NetEntity>? selected)
    {
        if (selected == null || selected.Count == 0)
            return;

        var ship = Transform(console).GridUid;
        var lockOn = ship is { } grid && TryComp<WGLockOnComponent>(grid, out var found) ? found : null;

        foreach (var net in selected)
        {
            if (!TryGetEntity(net, out var entity) || entity is not { } weapon || TerminatingOrDeleted(weapon))
                continue;

            if (lockOn?.Target is not { } target)
            {
                RemComp<WGLockOnShotComponent>(weapon);
                continue;
            }

            var shot = EnsureComp<WGLockOnShotComponent>(weapon);
            shot.Target = target;
            shot.Expires = _timing.CurTime + ShotLifetime;
        }
    }

    /// <summary>Points the projectiles a locked weapon just fired at the ship's locked target.</summary>
    internal void Apply(EntityUid weapon, AmmoShotEvent args)
    {
        if (!TryComp<WGLockOnShotComponent>(weapon, out var shot) ||
            shot.Target is not { } target ||
            TerminatingOrDeleted(target) ||
            !TryComp(target, out TransformComponent? targetXform) ||
            targetXform.MapID == MapId.Nullspace)
            return;

        var targetMap = TargetCenterMap(target, targetXform);
        var targetCoords = _transform.ToCoordinates(targetMap);

        foreach (var projectile in args.FiredProjectiles)
        {
            if (TerminatingOrDeleted(projectile))
                continue;

            // Refused projectiles skip all guidance assignments.
            if (_wgHack.RefusesGuidance(projectile, targetCoords))
                continue;

            if (TryComp<TargetSeekingComponent>(projectile, out var seeker))
                _targetSeeking.SetSeekerTarget((projectile, seeker), target, Transform(projectile));

            if (TryComp<WGMissileFlightComponent>(projectile, out var flight))
                flight.Designated = targetMap;

            if (TryComp<TargetGuidedComponent>(projectile, out var guided))
                guided.TargetPosition = targetCoords;
        }
    }

    /// <summary>The locked target's live position for a cursor-guided missile fired by this console's ship.</summary>
    internal EntityCoordinates? GuidedTarget(EntityUid console)
    {
        if (Transform(console).GridUid is not { } grid ||
            !TryComp<WGLockOnComponent>(grid, out var lockOn) ||
            lockOn.Target is not { } target ||
            TerminatingOrDeleted(target))
            return null;

        if (!TryComp(target, out TransformComponent? targetXform))
            return null;

        return _transform.ToCoordinates(TargetCenterMap(target, targetXform));
    }

    /// <summary>
    /// Returns the map position of an entity's centre: for a grid this is the centre of its AABB,
    /// for anything else it is the transform's world position.  Aiming at the grid origin (0,0)
    /// frequently sends missiles into empty space, so grids are resolved to their innermost
    /// central tile instead.
    /// </summary>
    internal MapCoordinates TargetCenterMap(EntityUid target, TransformComponent targetXform)
    {
        if (TryComp<MapGridComponent>(target, out var grid))
        {
            var center = _transform.ToMapCoordinates(new EntityCoordinates(target, grid.LocalAABB.Center));
            return new MapCoordinates(center.Position, targetXform.MapID);
        }

        return targetXform.MapPosition;
    }
}