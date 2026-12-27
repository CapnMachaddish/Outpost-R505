using System.Numerics;
using Content.Server._NF.Shuttles.Components;
using Content.Server._WG.Planets.Bounds;
using Content.Shared._CE.ZLevels.Core.Components;
using Content.Shared._WG.Planets.Flight;
using Content.Shared._WG.Planets;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.Server._WG.Planets.Flight;

/// <summary>Speed cap and heavy damping on planet layers so hulls don't outrun terrain streaming.</summary>
// A per-tick sweep, not subscriptions: grids change maps through transit, FTL and CE hops this module doesn't own.
public sealed partial class WGPlanetDragSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WGPlanetBoundsSystem _bounds = default!;

    /// <summary>Speed cap multiplier for a hull that has lost lift and is gliding.</summary>
    public const float LiftLostAllowance = 1.5f;

    /// <summary>Metres a second a hull past the world's edge is pushed back towards its centre.</summary>
    public const float PushBackSpeed = 2f;

    /// <summary>A box over the whole of any map.</summary>
    private static readonly Box2 Everywhere = new(-1e6f, -1e6f, 1e6f, 1e6f);

    private readonly List<EntityUid> _leaving = new();
    private List<Entity<MapGridComponent>> _hulls = new();

    private EntityQuery<PhysicsComponent> _bodyQuery;
    private EntityQuery<WGPlanetLayerComponent> _layerQuery;
    private EntityQuery<CEZTransitMapComponent> _transitQuery;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        _bodyQuery = GetEntityQuery<PhysicsComponent>();
        _layerQuery = GetEntityQuery<WGPlanetLayerComponent>();
        _transitQuery = GetEntityQuery<CEZTransitMapComponent>();
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        // Every layer of a bounded world turns hulls back at its edge, the ground too.
        var layers = EntityQueryEnumerator<WGPlanetLayerComponent>();
        while (layers.MoveNext(out var map, out _))
        {
            if (!_transitQuery.HasComp(map))
                VisitHulls(map, true);
        }

        // The gaps between layers have no layer marker, and turn hulls back as well.
        var gaps = EntityQueryEnumerator<CEZTransitMapComponent>();
        while (gaps.MoveNext(out var map, out _))
        {
            VisitHulls(map, false);
        }

        // A hull that has left its layer gets its own damping back.
        _leaving.Clear();
        var dragged = EntityQueryEnumerator<WGPlanetDragComponent, TransformComponent>();
        while (dragged.MoveNext(out var uid, out _, out var draggedXform))
        {
            if (!TryGetLimits(uid, draggedXform, out _, out _))
                _leaving.Add(uid);
        }

        foreach (var uid in _leaving)
        {
            if (TryComp<PhysicsComponent>(uid, out var body))
                Release(uid, body);
        }
    }

    /// <summary>
    /// Turns back, and on a layer drags, the hulls on one map. Asks the map for its own grids: walking every grid visits
    /// each asteroid in space, and walking the map's children each mob and item on a planet's ground.
    /// </summary>
    private void VisitHulls(EntityUid map, bool drag)
    {
        _hulls.Clear();
        _map.FindGridsIntersecting(map, Everywhere, ref _hulls, approx: true, includeMap: false);
        foreach (var (uid, _) in _hulls)
        {
            // Only hulls that move under their own power are turned back or dragged.
            if (!_bodyQuery.TryComp(uid, out var body) || body.BodyType != BodyType.Dynamic || Paused(uid))
                continue;

            var xform = Transform(uid);
            if (xform.ParentUid != map)
                continue;

            TurnBack(uid, body, xform);

            if (!drag || !TryGetLimits(uid, xform, out var maxSpeed, out var damping))
                continue;

            Hold(uid, body, damping);
            Clamp(uid, body, maxSpeed);
        }
    }

    /// <summary>
    /// A hull flying into the margin inside a bounded world's circle loses its outward speed and is pushed back in. One
    /// whose hull reaches the circle itself is put back inside outright, on every layer, so no hull is ever past it.
    /// </summary>
    private void TurnBack(EntityUid grid, PhysicsComponent body, TransformComponent xform)
    {
        // Only what moves under its own power: cities, wrecks and broken-off terrain stay where they were put.
        if (body.BodyType != BodyType.Dynamic || HasComp<WGDetachedTerrainComponent>(grid) || HasComp<ForceAnchorComponent>(grid)
            || xform.MapUid is not { } map || !_bounds.TryGetBounds(map, out var centre, out var radius))
            return;

        var reach = _bounds.HullReach(grid) + WGPlanetBoundsSystem.HullMargin;
        var offset = _bounds.HullCentre(grid) - centre;
        var distance = offset.Length();

        if (distance <= 0f || distance + reach <= radius)
            return;

        // On the ground friction eats the push, so the margin is hard there too.
        var grounded = HasComp<CEZGroundLayerComponent>(map) || TryComp<CEZMapComponent>(map, out var zMap) && zMap.Depth == 0;
        if (grounded || distance + reach > radius + WGPlanetBoundsSystem.HullMargin)
        {
            _bounds.ClampHull(grid);
            _physics.SetLinearVelocity(grid, Vector2.Zero, body: body);
            return;
        }

        var outward = offset / distance;
        var velocity = body.LinearVelocity;
        var along = Vector2.Dot(velocity, outward);

        if (along > 0f)
            velocity -= outward * along;

        _physics.SetLinearVelocity(grid, velocity - outward * PushBackSpeed, body: body);
    }

    /// <summary>The speed cap and damping for this grid, or false when it should not be dragged.</summary>
    private bool TryGetLimits(EntityUid grid, TransformComponent xform, out float maxSpeed, out float damping)
    {
        maxSpeed = 0f;
        damping = 0f;

        // Transit gaps have no layer marker, so falls are never dragged.
        if (xform.MapUid is not { } mapUid || !_layerQuery.TryComp(mapUid, out var layer))
            return false;

        // The ground layer is left to CE friction and skids.
        if (HasComp<CEZGroundLayerComponent>(mapUid) || (TryComp<CEZMapComponent>(mapUid, out var zMap) && zMap.Depth == 0))
            return false;

        if (HasComp<WGDetachedTerrainComponent>(grid) || HasComp<ForceAnchorComponent>(grid))
            return false;

        if (TryComp<WGOrbitLayerComponent>(mapUid, out var orbit))
        {
            maxSpeed = orbit.MaxSpeed;
            damping = orbit.LinearDamping;
            return true;
        }

        maxSpeed = layer.MaxSpeed;
        damping = layer.LinearDamping;
        return true;
    }

    /// <summary>Applies the layer's damping, saving the grid's own the first time.</summary>
    private void Hold(EntityUid grid, PhysicsComponent body, float damping)
    {
        if (!TryComp<WGPlanetDragComponent>(grid, out var comp))
        {
            comp = AddComp<WGPlanetDragComponent>(grid);
            comp.OriginalDamping = body.LinearDamping;
        }

        _physics.SetLinearDamping(grid, body, damping);
    }

    /// <summary>Restores the grid's own damping once it leaves a dragged layer.</summary>
    private void Release(EntityUid grid, PhysicsComponent body)
    {
        if (!TryComp<WGPlanetDragComponent>(grid, out var comp))
            return;

        _physics.SetLinearDamping(grid, body, comp.OriginalDamping);
        RemComp<WGPlanetDragComponent>(grid);
    }

    /// <summary>Clamps a grid to the layer's speed cap; damping alone doesn't bound speed.</summary>
    private void Clamp(EntityUid grid, PhysicsComponent body, float maxSpeed)
    {
        if (maxSpeed <= 0f)
            return;

        if (HasComp<WGLiftLostComponent>(grid))
            maxSpeed *= LiftLostAllowance;

        var speedSquared = body.LinearVelocity.LengthSquared();

        // Skip non-finite speed; scaling it would write NaN velocity.
        if (!float.IsFinite(speedSquared) || speedSquared <= maxSpeed * maxSpeed)
            return;

        _physics.SetLinearVelocity(grid, body.LinearVelocity * (maxSpeed / MathF.Sqrt(speedSquared)), body: body);
    }
}
