using Content.Shared.Ghost;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using System.Numerics;

namespace Content.Server._Mono.Cleanup;

/// <summary>
///     System with helper methods for entity cleanup.
/// </summary>
public sealed partial class CleanupHelperSystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedMapSystem _mapMan = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private List<Entity<MapGridComponent>> _gridsFound = new();

    private EntityQuery<GhostComponent> _ghostQuery;
    private EntityQuery<MindComponent> _mindQuery;

    public override void Initialize()
    {
        base.Initialize();

        _ghostQuery = GetEntityQuery<GhostComponent>();
        _mindQuery = GetEntityQuery<MindComponent>();
        // WOLFGATE(Cleanup): queries for the player snapshot
        _wgContainerQuery = GetEntityQuery<MindContainerComponent>();
        _wgXformQuery = GetEntityQuery<TransformComponent>();
    }

    /// <summary>
    ///     Whether there is an entity with a player bound to it in radius. Counts dead people and brains but not ghosts.
    /// </summary>
    public bool HasNearbyPlayers(EntityCoordinates coord, float radius)
    {
        // WOLFGATE(Cleanup) START: fail closed, an invalid protection radius must not permit cleanup or reach the spatial query
        if (!float.IsFinite(radius) || radius <= 0f)
            return true;
        // WOLFGATE END

        // WOLFGATE(Cleanup) START: distance check against a player snapshot rebuilt each tick, not a spatial lookup per call
        return WGNearestPlayerDistance(coord) <= radius;
        /*
        var minds = _lookup.GetEntitiesInRange<MindContainerComponent>(coord, radius);

        foreach (var (uid, comp) in minds)
        {
            if (!comp.HasMind
                || _ghostQuery.HasComp(uid)
                || _mindQuery.CompOrNull(comp.Mind.Value)?.OwnedEntity == null
            )
                continue;

            var entCoord = Transform(uid).Coordinates;

            if (coord.TryDistance(EntityManager, entCoord, out var distance)
                && distance <= radius
            )
                return true;
        }
        return false;
        */
        // WOLFGATE END
    }

    /// <summary>
    ///     Whether there is a grid in radius. Approximate.
    /// </summary>
    public bool HasNearbyGrids(EntityCoordinates coord, float radius)
    {
        // WOLFGATE(Cleanup) START: price-scaled cleanup can produce zero or non-finite radii, preserve the entity in that case
        if (!float.IsFinite(radius) || radius <= 0f)
            return true;
        // WOLFGATE END

        var rangeVec = new Vector2(radius, radius);
        var mapPos = _transform.ToMapCoordinates(coord);
        var pos = mapPos.Position;

        _gridsFound.Clear();
        _mapMan.FindGridsIntersecting(mapPos.MapId, new Box2(pos - rangeVec, pos + rangeVec), ref _gridsFound, true);

        return _gridsFound.Count > 0;
    }
}
