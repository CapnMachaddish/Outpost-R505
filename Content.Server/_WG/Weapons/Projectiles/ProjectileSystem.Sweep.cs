using System.Numerics;
using Content.Server._WG.ShipShields;
using Content.Server._WG.Weapons.Projectiles;
using Content.Server.Explosion.Components;
using Content.Server.Explosion.EntitySystems;
using Content.Shared._Crescent.ShipShields;
using Content.Shared._Mono.SpaceArtillery;
using Content.Shared.Projectiles;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Dynamics;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;

namespace Content.Server.Projectiles;

/// <summary>
/// The sweep that keeps fast rounds from stepping over walls. Physics only tests a round where a substep leaves it,
/// metres apart for a ship round, so once a tick each round's travel is cast as rays and the round is put on the first
/// thing in its way, where the physics contact then lands the hit. A held round can hit nothing but what it was held
/// on, and if the contact has not landed by the next tick the sweep lands the hit itself, so a missed contact never
/// lets a round on into the hull. Replaces the sweep in upstream's Update.
/// </summary>
public sealed partial class ProjectileSystem
{
    [Dependency] private IConfigurationManager _wgCfg = default!;
    [Dependency] private SharedMapSystem _wgMap = default!;
    [Dependency] private SharedContainerSystem _wgContainer = default!;
    [Dependency] private TriggerSystem _wgTrigger = default!;

    /// <summary>Upstream's own sweep stays in Update for merges and never runs.</summary>
    private static readonly bool WgSweepReplacesUpstream = true;

    /// <summary>Below this speed relative to the sweep's frame, a grid is left to the frame's own ray.</summary>
    private const float WgMovingGridSpeed = 0.1f;

    /// <summary>Fields a round may pass in one tick, each followed by a sweep of what lies behind it.</summary>
    private const int WgSweepPasses = 4;

    /// <summary>The round whose path is being swept, for collision rules that judge a hit by where the round is now.</summary>
    public EntityUid? WgSweptRound { get; private set; }

    /// <summary>The tick's length, until its first substep has swept.</summary>
    private float _wgSweepTime;

    private readonly HashSet<EntityUid> _wgMovingGrids = new();
    /// <summary>This tick's shielded grids with their hulls' bounds and their shields', which reach well past the hull.</summary>
    private readonly List<(EntityUid Grid, MapId Map, Box2 Bounds, Box2 Hull)> _wgSweepShields = new();
    private readonly List<WgSweepHit> _wgSweepHits = new();
    private readonly List<(EntityUid, ProjectileComponent, PhysicsComponent)> _wgRounds = new();

    /// <summary>A sweep hit, with the direction it was swept along and the fraction of a second until impact.</summary>
    private readonly record struct WgSweepHit(EntityUid Entity, float Distance, Vector2 Direction, float Time);

    private void WgInitializeSweep()
    {
        SubscribeLocalEvent<PhysicsUpdateBeforeSolveEvent>(WgOnBeforeSolve);
        SubscribeLocalEvent<WGSweepHoldComponent, PreventCollideEvent>(WgOnHeldPreventCollide);
        Subs.CVar(_wgCfg, CVars.MaxLinVelocity, value => _wgMaxLinVelocity = value, true);
    }

    /// <summary>The physics speed limit, read once instead of per round per pass.</summary>
    private float _wgMaxLinVelocity;

    /// <summary>A held round hits only what the sweep found first in its way, not what stands behind it.</summary>
    private void WgOnHeldPreventCollide(Entity<WGSweepHoldComponent> ent, ref PreventCollideEvent args)
    {
        if (args.OtherEntity != ent.Comp.Target && _fixQuery.TryComp(ent, out var fixtures) &&
            fixtures.Fixtures.TryGetValue(ProjectileFixture, out var fixture) && fixture == args.OurFixture)
            args.Cancelled = true;
    }

    /// <summary>
    /// Lands a held round's hit when the physics contact did not: the round goes back to where it struck, sets off
    /// its warhead and hits what it was held on. Returns that target.
    /// </summary>
    private EntityUid? WgLandHeldHit(EntityUid uid, ProjectileComponent projectile, PhysicsComponent body, WGSweepHoldComponent hold)
    {
        var target = hold.Target;
        var at = hold.At;
        RemComp<WGSweepHoldComponent>(uid);
        if (projectile.RaycastResetVelocity == null || TerminatingOrDeleted(target) || !at.IsValid(EntityManager))
            return null;

        _transformSystem.SetCoordinates(uid, at);
        if (TryComp<TriggerOnCollideComponent>(uid, out var trigger) && trigger.FixtureID == ProjectileFixture)
            _wgTrigger.Trigger(uid, target);

        if (!Deleted(uid) && !projectile.ProjectileSpent)
            ProjectileCollide((uid, projectile, body), target, _transformSystem.ToMapCoordinates(at));

        return target;
    }

    /// <summary>
    /// Sweeps once a tick, on its first substep: after every system that fires a gun this tick and before any round
    /// moves, so a round is never stepped without a sweep of that step.
    /// </summary>
    private void WgOnBeforeSolve(ref PhysicsUpdateBeforeSolveEvent args)
    {
        var frameTime = _wgSweepTime;
        if (frameTime <= 0f)
            return;

        _wgSweepTime = 0f;
        SweepProjectiles(frameTime);
    }

    /// <summary>How many rounds the last sweep looked at, for tests. With none, no ship's shield is measured.</summary>
    public int WgLastSwept { get; private set; }

    /// <summary>Sweeps every round in flight over one tick of travel.</summary>
    public void SweepProjectiles(float frameTime)
    {
        // Collected first: a hit landed here can burst a shell into more rounds.
        _wgRounds.Clear();
        var query = EntityQueryEnumerator<ProjectileComponent, PhysicsComponent>();
        while (query.MoveNext(out var uid, out var projectile, out var body))
        {
            // An arrow or a plunger lying about is a projectile too, and there are always some. One with a hold on it still goes in, to be let go.
            if (projectile is { Weapon: null, OnlyCollideWhenShot: true, RaycastResetVelocity: null })
                continue;

            _wgRounds.Add((uid, projectile, body));
        }

        WgLastSwept = _wgRounds.Count;

        if (_wgRounds.Count > 0)
        {
            WgForgetSquares();
            _wgSquareReach = _wgMaxLinVelocity * frameTime * 2f + 8f;
            WgCollectShields();
        }

        foreach (var (uid, projectile, body) in _wgRounds)
        {
            WgSweepRound(uid, projectile, body, frameTime);
        }

        _wgRounds.Clear();
    }

    /// <summary>Notes where every raised shield is, once a tick.</summary>
    private void WgCollectShields()
    {
        _wgSweepShields.Clear();
        _wgShieldedGrids.Clear();
        var query = EntityQueryEnumerator<ShipShieldComponent, PhysicsComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var shield, out var body, out var xform))
        {
            if (!body.CanCollide || !TryComp<MapGridComponent>(shield.Shielded, out var grid))
                continue;

            _wgShieldedGrids.Add(shield.Shielded);
            _wgSweepShields.Add((shield.Shielded, xform.MapID, _physics.GetWorldAABB(uid, body: body, xform: xform),
                WgHullBounds((shield.Shielded, grid))));
        }
    }

    /// <summary>The grid a hit moves with. A shield sits on the map but follows its ship.</summary>
    private EntityUid? WgSweptGrid(EntityUid hit)
    {
        return TryComp<ShipShieldComponent>(hit, out var shield) ? shield.Shielded : Transform(hit).GridUid;
    }

    private void WgSweepRound(EntityUid uid, ProjectileComponent projectile, PhysicsComponent body, float frameTime)
    {
        // Not in flight: spent, carried, or an item that is only a projectile once shot. Its carrier's speed is not its
        // own, and a reusable round must not take an old flight's hold into its next shot.
        if (projectile.ProjectileSpent || projectile is { Weapon: null, OnlyCollideWhenShot: true } ||
            TerminatingOrDeleted(uid) || _wgContainer.IsEntityInContainer(uid))
        {
            projectile.RaycastResetVelocity = null;
            RemComp<WGSweepHoldComponent>(uid);
            return;
        }

        // Still held from the last tick: the contact never landed, so land the hit here and sweep on past it.
        EntityUid? struck = null;
        if (TryComp<WGSweepHoldComponent>(uid, out var stale))
        {
            struck = WgLandHeldHit(uid, projectile, body, stale);
            WgForgetSquares(); // the hit can have broken a grid up
            if (projectile.ProjectileSpent || TerminatingOrDeleted(uid))
                return;
        }

        for (var pass = 0; pass < WgSweepPasses; pass++)
        {
            var xform = Transform(uid);
            // Velocities are relative to the parent. A held round sweeps on at the velocity it was stopped with.
            var frameVelocity = _physics.GetMapLinearVelocity(uid, body, xform) - body.LinearVelocity;
            var held = projectile.RaycastResetVelocity != null;
            var velocity = projectile.RaycastResetVelocity - frameVelocity ?? body.LinearVelocity;

            // Ship rounds are swept at every speed, so a slow pulse cannot miss a shield's edge.
            if (!held && !ShouldRaycastProjectile(velocity.Length()) && !HasComp<ShipWeaponProjectileComponent>(uid))
                return;

            if (velocity == Vector2.Zero ||
                !_fixQuery.TryComp(uid, out var fixtures) || !fixtures.Fixtures.TryGetValue(ProjectileFixture, out var fixture) ||
                WgSoonestHit(uid, body, fixture, _transformSystem.GetMapCoordinates(xform), velocity, frameVelocity, frameTime, struck) is not { } hit)
            {
                // Nothing in the way: a held round flies on.
                if (held)
                {
                    _physics.SetLinearVelocity(uid, velocity, body: body);
                    projectile.RaycastResetVelocity = null;
                }

                return;
            }

            // A grid's hit lies along the ray relative to it, at the grid's place this tick.
            var point = _transformSystem.GetMapCoordinates(xform).Offset(hit.Direction * hit.Distance);

            // A shield takes its hit here, as its one-sided edge can miss the physics contact.
            var shieldHit = new WGShipShieldProjectileRayHitEvent(uid, projectile, point);
            RaiseLocalEvent(hit.Entity, ref shieldHit);
            if (shieldHit.Handled)
            {
                WgForgetSquares();
                if (projectile.ProjectileSpent || TerminatingOrDeleted(uid))
                    return;

                // A deflector let the round through. The hull behind the field is within this same tick's travel, so
                // sweep again from the field: flying on unswept is how rounds got inside a standing hull.
                continue;
            }

            // Hold the round on what it hit, in the struck grid's frame so an impact blast moves with the ship, and
            // creep it in at a metre a tick for the physics contact to land the hit. Slower would read as a spent shot
            // to what judges a hit by its speed, the harpoon; in one physics step a metre can carry the round out of
            // the wall's far side, which is what the hold and the next sweep are for.
            var coordinates = _transformSystem.ToCoordinates(point);
            if (Transform(hit.Entity).GridUid is { } grid)
                coordinates = _transformSystem.WithEntityId(coordinates, grid);

            projectile.RaycastResetVelocity ??= velocity + frameVelocity;
            _transformSystem.SetCoordinates(uid, coordinates);
            // Set after the move: changing parent keeps the map velocity, which would add the hull's speed to the creep.
            _physics.SetLinearVelocity(uid, hit.Direction / frameTime, body: body);
            var hold = EnsureComp<WGSweepHoldComponent>(uid);
            hold.Target = hit.Entity;
            hold.At = coordinates;
            return;
        }
    }

    /// <summary>The soonest thing in the round's way this tick that it would collide with.</summary>
    private WgSweepHit? WgSoonestHit(EntityUid uid, PhysicsComponent body, Fixture fixture, MapCoordinates from,
        Vector2 velocity, Vector2 frameVelocity, float frameTime, EntityUid? ignore)
    {
        WgSweepHit? soonest = null;
        WgSweptRound = uid;
        foreach (var hit in WgSweep(uid, from, velocity, frameVelocity, frameTime, fixture.CollisionMask))
        {
            if (soonest is { } best && hit.Time >= best.Time || hit.Entity == ignore ||
                !_physQuery.TryComp(hit.Entity, out var otherBody) || !_fixQuery.TryComp(hit.Entity, out var otherFixtures))
                continue;

            Fixture? hard = null;
            foreach (var other in otherFixtures.Fixtures.Values)
            {
                if (!other.Hard)
                    continue;

                hard = other;
                break;
            }

            if (hard == null)
                continue;

            // Ask what the physics contact will ask, so the round is not held on something it passes through.
            var ours = new PreventCollideEvent(uid, hit.Entity, body, otherBody, fixture, hard);
            RaiseLocalEvent(uid, ref ours);
            if (ours.Cancelled)
                continue;

            var theirs = new PreventCollideEvent(hit.Entity, uid, otherBody, body, hard, fixture);
            RaiseLocalEvent(hit.Entity, ref theirs);
            if (theirs.Cancelled)
                continue;

            soonest = hit;
        }

        WgSweptRound = null;
        return soonest;
    }

    /// <summary>
    /// Casts one tick of travel, with a ray of its own for each grid that moves in this frame, at the round's velocity
    /// relative to that grid. A single ray in the parent's frame misses a hull that closes the gap by more than its
    /// own thickness in a tick. A shield counts as part of its ship's grid.
    /// </summary>
    private List<WgSweepHit> WgSweep(EntityUid uid, MapCoordinates from, Vector2 velocity, Vector2 frameVelocity,
        float frameTime, int mask)
    {
        _wgSweepHits.Clear();
        _wgMovingGrids.Clear();

        if (!_wgMap.TryGetMap(from.MapId, out var mapUid))
            return _wgSweepHits;

        // A grid can reach the path from as far as it moves in a tick at the physics speed limit.
        var map = mapUid.Value;
        var world = velocity + frameVelocity;
        var bounds = Box2.FromTwoPoints(from.Position, from.Position + world * frameTime)
            .Enlarged(_wgMaxLinVelocity * frameTime)
            .ExtendToContain(from.Position + velocity * frameTime); // the frame's own ray, off a parent past the limit
        WgFindGrids(map, from, bounds);

        // A shield stands off its hull, so a round can reach the shield before the hull is in range.
        foreach (var shield in _wgSweepShields)
        {
            if (shield.Map == from.MapId && shield.Bounds.Intersects(bounds) && !WgFoundGrid(shield.Grid))
                _wgSweepGrids.Add(new WgSweepGrid(shield.Grid, shield.Hull));
        }

        foreach (var (grid, hull) in _wgSweepGrids)
        {
            if (!_physQuery.TryComp(grid, out var body))
                continue;

            // Translational only: a spinning grid's speed at the round is not the speed of the hull it will meet.
            var gridVelocity = _physics.GetMapLinearVelocity(grid, body);
            if ((gridVelocity - frameVelocity).Length() < WgMovingGridSpeed)
                continue;

            // A spinning grid keeps its hits on the frame's ray too, so its turn cannot hide a wall from both rays.
            var spin = MathF.Abs(body.AngularVelocity) * (from.Position - _transformSystem.GetWorldPosition(grid)).Length();
            if (spin < WgMovingGridSpeed)
                _wgMovingGrids.Add(grid);

            WgCastAtGrid(uid, map, from, world - gridVelocity, frameTime, mask, grid, hull);
        }

        WgCastInFrame(uid, map, from, velocity, frameTime, mask);
        return _wgSweepHits;
    }

    /// <summary>Whether a grid is among those found for the round being swept.</summary>
    private bool WgFoundGrid(EntityUid grid)
    {
        foreach (var found in _wgSweepGrids)
        {
            if (found.Uid == grid)
                return true;
        }

        return false;
    }

    /// <summary>Casts one ray at a grid, keeping hits on what is on it and on its shield.</summary>
    private void WgCastAtGrid(EntityUid uid, EntityUid map, MapCoordinates from, Vector2 velocity, float frameTime, int mask,
        EntityUid grid, Box2 hull)
    {
        var speed = velocity.Length();
        if (speed <= 0f)
            return;

        // What is on a grid is in the grid's own trees; its shield is on the map. The grid's tile fixtures are in no tree:
        // the engine keeps grids out of them, so no ray or round ever meets bare floor.
        var cast = new WgCast(_wgCastHits, uid, mask, velocity / speed, speed, speed * frameTime);
        var onMap = grid == map;
        if (onMap || _wgShieldedGrids.Contains(grid))
            WgCastTrees(map, from, ref cast);
        if (!onMap && cast.Box(from.Position).Intersects(hull))
            WgCastTrees(grid, from, ref cast);

        WgSortCast();
        foreach (var hit in _wgCastHits)
        {
            if (WgSweptGrid(hit.Entity) == grid)
                _wgSweepHits.Add(hit);
        }

        _wgCastHits.Clear();
    }

    /// <summary>Casts one ray in the round's own frame, keeping hits off every grid that has a ray of its own.</summary>
    private void WgCastInFrame(EntityUid uid, EntityUid map, MapCoordinates from, Vector2 velocity, float frameTime, int mask)
    {
        var speed = velocity.Length();
        if (speed <= 0f)
            return;

        var cast = new WgCast(_wgCastHits, uid, mask, velocity / speed, speed, speed * frameTime);
        WgCastTrees(map, from, ref cast);
        var box = cast.Box(from.Position);
        foreach (var (grid, hull) in _wgSweepGrids)
        {
            if (grid != map && !_wgMovingGrids.Contains(grid) && box.Intersects(hull))
                WgCastTrees(grid, from, ref cast);
        }

        WgSortCast();
        foreach (var hit in _wgCastHits)
        {
            if (WgSweptGrid(hit.Entity) is not { } moving || !_wgMovingGrids.Contains(moving))
                _wgSweepHits.Add(hit);
        }

        _wgCastHits.Clear();
    }
}
