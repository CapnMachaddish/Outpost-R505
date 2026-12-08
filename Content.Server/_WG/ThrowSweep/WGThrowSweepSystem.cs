using System.Numerics;
using Content.Shared._WG.CCVar;
using Content.Shared.Throwing;
using Robust.Shared.Configuration;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Dynamics;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;

namespace Content.Server._WG.ThrowSweep;

/// <summary>
/// Stops fast thrown things and players passing through walls. The engine only tests where a body ends each physics step,
/// so anything that covers more than a wall's width in one step lands inside or beyond it. Before each step the position
/// of every fast thrown thing is noted; after it, if its centre crossed the face of a static wall on the way, it is put
/// back in front of that wall with its speed knocked off. Players are in WGThrowSweepSystem.Players.cs.
/// </summary>
public sealed partial class WGThrowSweepSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    /// <summary>Gap left between the thing and the wall it is put back in front of.</summary>
    private const float Gap = 0.02f;

    /// <summary>Share of its speed a stopped thing keeps, bouncing back off the wall.</summary>
    private const float Bounce = 0.1f;

    private float _sweepSpeed;
    private EntityQuery<FixturesComponent> _fixturesQuery;
    private EntityQuery<PhysicsComponent> _physicsQuery;
    private EntityQuery<MapGridComponent> _gridQuery;

    private readonly List<(EntityUid Uid, EntityUid Parent, Vector2 LocalStart)> _tracked = new();
    private readonly HashSet<EntityUid> _skipped = new();

    /// <summary>Excludes an entity from this physics step's sweep, e.g. after a portal teleport.</summary>
    public void Skip(EntityUid uid)
    {
        _skipped.Add(uid);
    }

    public override void Initialize()
    {
        base.Initialize();

        _fixturesQuery = GetEntityQuery<FixturesComponent>();
        _physicsQuery = GetEntityQuery<PhysicsComponent>();
        _gridQuery = GetEntityQuery<MapGridComponent>();

        SubscribeLocalEvent<PhysicsUpdateBeforeSolveEvent>(OnBeforeSolve);
        SubscribeLocalEvent<PhysicsUpdateAfterSolveEvent>(OnAfterSolve);

        Subs.CVar(_cfg, ThrowSweepCVars.SweepSpeed, value => _sweepSpeed = value, true);
    }

    private void OnBeforeSolve(ref PhysicsUpdateBeforeSolveEvent args)
    {
        _tracked.Clear();
        _players.Clear();
        _skipped.Clear();

        if (_sweepSpeed <= 0f)
            return;

        TrackPlayers();

        var query = EntityQueryEnumerator<ThrownItemComponent, PhysicsComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var body, out var xform))
        {
            if (body.BodyType == BodyType.Static || !body.CanCollide || xform.MapUid == null || !xform.ParentUid.IsValid())
                continue;

            // LinearVelocity is relative to the parent, which carries the walls on it.
            if (body.LinearVelocity.LengthSquared() <= _sweepSpeed * _sweepSpeed)
                continue;

            _tracked.Add((uid, xform.ParentUid, xform.LocalPosition));
        }
    }

    private void OnAfterSolve(ref PhysicsUpdateAfterSolveEvent args)
    {
        foreach (var (uid, parent, localStart) in _tracked)
        {
            if (_skipped.Contains(uid)
                || TerminatingOrDeleted(uid)
                || !TryComp(uid, out TransformComponent? xform)
                || xform.ParentUid != parent
                || !_physicsQuery.TryComp(uid, out var body)
                || !_fixturesQuery.TryComp(uid, out var fixtures)
                || !TryGetHardFixture(fixtures, out var ourFixture, out var mask))
            {
                continue;
            }

            // Both ends in this step's world frame, so a moving grid's walls are where they are now.
            var parentMatrix = _transform.GetWorldMatrix(parent);
            var start = Vector2.Transform(localStart, parentMatrix);
            var end = _transform.GetWorldPosition(xform);
            var travel = end - start;
            var distance = travel.Length();
            if (distance <= 0f)
                continue;

            var direction = travel / distance;
            var hits = _physics.IntersectRay(xform.MapID, new CollisionRay(start, direction, mask), distance, uid, false);

            var nearest = float.MaxValue;
            foreach (var hit in hits)
            {
                if (hit.Distance < nearest && IsWall(uid, body, ourFixture, hit.HitEntity))
                    nearest = hit.Distance;
            }

            if (nearest == float.MaxValue)
                continue;

            // The centre crossed a wall face: back to just in front of it, at the thing's own reach.
            var aabb = _lookup.GetWorldAABB(uid, xform);
            var half = aabb.Size / 2f;
            var reach = MathF.Abs(direction.X) * half.X + MathF.Abs(direction.Y) * half.Y;
            var back = MathF.Max(0f, nearest - reach - Gap);

            _transform.SetWorldPosition((uid, xform), start + direction * back);
            _physics.SetLinearVelocity(uid, -body.LinearVelocity * Bounce, body: body);
        }

        _tracked.Clear();
        SweepPlayers(args.DeltaTime);
        _skipped.Clear();
    }

    private bool IsWall(EntityUid uid, PhysicsComponent body, Fixture ourFixture, EntityUid other)
    {
        if (other == uid || _gridQuery.HasComp(other))
            return false;

        if (!_physicsQuery.TryComp(other, out var otherBody) || otherBody.BodyType != BodyType.Static || !otherBody.CanCollide)
            return false;

        if (!_fixturesQuery.TryComp(other, out var otherFixtures) || !TryGetHardFixture(otherFixtures, out var otherFixture, out _))
            return false;

        // Whatever the physics step lets through (open flaps, the thrower's own things), the sweep does too.
        var ours = new PreventCollideEvent(uid, other, body, otherBody, ourFixture, otherFixture);
        RaiseLocalEvent(uid, ref ours);
        if (ours.Cancelled)
            return false;

        var theirs = new PreventCollideEvent(other, uid, otherBody, body, otherFixture, ourFixture);
        RaiseLocalEvent(other, ref theirs);
        return !theirs.Cancelled;
    }

    private static bool TryGetHardFixture(FixturesComponent fixtures, out Fixture fixture, out int mask)
    {
        fixture = default!;
        mask = 0;
        var found = false;

        foreach (var candidate in fixtures.Fixtures.Values)
        {
            if (!candidate.Hard)
                continue;

            if (!found)
                fixture = candidate;

            found = true;
            mask |= candidate.CollisionMask;
        }

        return found;
    }
}
