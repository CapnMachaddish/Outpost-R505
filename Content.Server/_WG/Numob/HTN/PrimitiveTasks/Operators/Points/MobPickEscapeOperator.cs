using System.Threading;
using System.Threading.Tasks;
using Content.Server.NPC;
using Content.Server.NPC.Pathfinding;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Points;

/// <summary>Find the nearest safe tile by the way there, without crossing another hazard.</summary>
[NumobRequires(typeof(MobHazardComponent))]
public sealed partial class MobPickEscapeOperator : MobPointOperator
{
    private MobHazardSystem _hazard = default!;
    private MobRoomsSystem _rooms = default!;
    private SharedMapSystem _map = default!;

    /// <summary>Safe tiles looked at, nearest first, before they are ranked by the way there.</summary>
    [DataField]
    public int Candidates = 48;

    /// <summary>What each door on the way adds to a tile's distance when ranking, in tiles.</summary>
    [DataField]
    public float DoorCost = 6f;

    /// <summary>How many safe tiles to try a path to, nearest first.</summary>
    [DataField]
    public int Samples;

    /// <summary>How far past the move's arrival range the picked tile has to lie.</summary>
    [DataField]
    public float EscapeMargin = 0.5f;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _hazard = sysManager.GetEntitySystem<MobHazardSystem>();
        _rooms = sysManager.GetEntitySystem<MobRoomsSystem>();
        _map = sysManager.GetEntitySystem<SharedMapSystem>();
    }

    protected override async Task<(bool Valid, Dictionary<string, object>? Effects)> PlanMob(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        var hazard = EntManager.GetComponent<MobHazardComponent>(owner);
        var xform = EntManager.GetComponent<TransformComponent>(owner);
        var flags = Pathfinding.GetFlags(blackboard);
        // A tile inside the move's arrival range would count as reached without a step taken.
        var reach = blackboard.GetValueOrDefault<float>(MoveRangeKey, EntManager) + EscapeMargin;
        var ranked = Rank(owner, xform, hazard, reach);
        var (noPath, back) = (0, 0);
        for (var i = 0; i < ranked.Count && i < Samples; i++)
        {
            var target = ranked[i].At;

            var path = await PathTo(owner, xform.Coordinates, target, 0.5f, flags, cancelToken);
            if (cancelToken.IsCancellationRequested)
                return (false, null);

            if (path.Result != PathResult.Path || path.Path.Count == 0)
            {
                noPath++;
                continue;
            }

            if (Tactics.ReentersHazard((owner, hazard), path))
            {
                back++;
                continue;
            }

            Ai.Log(owner, MobDecisionKind.Escape, TransformSystem.ToMapCoordinates(target));
            return Result(path, target);
        }

        // Outside the hull with no safe tile in walking reach: round to the nearest airlock, as a player would.
        if (xform.GridUid is { } grid
            && Navigation.TryHullEntry(grid, TransformSystem.GetWorldPosition(xform), out var door, out _))
        {
            var entry = await PathTo(owner, xform.Coordinates, door, 0.5f, flags, cancelToken);
            if (cancelToken.IsCancellationRequested)
                return (false, null);

            if (entry.Result == PathResult.Path && entry.Path.Count > 0)
            {
                Ai.Log(owner, MobDecisionKind.Escape, TransformSystem.ToMapCoordinates(door));
                return Result(entry, door);
            }

            noPath++;
        }

        // Penned in or with nowhere safe in reach: the next look waits, so it is not repeated every plan.
        HoldRetry(owner, hazard.EscapeRetry);
        _hazard.EscapeFailed((owner, hazard));
        Ai.Log(owner, MobDecisionKind.EscapeFail, TransformSystem.GetMapCoordinates(owner, xform));
        if (Ai.Tracing)
            Ai.TraceNote(owner, "hazard", $"no escape: {ranked.Count} safe tiles, {noPath} no path, {back} back through hazard");
        return (false, null);
    }

    public override void PlanShutdown(NPCBlackboard blackboard)
    {
        // A walk out that failed on the way would be picked again at once to the same tile, so the next look waits.
        if (PlanFailed(blackboard)
            && blackboard.TryGetValue<EntityUid>(NPCBlackboard.Owner, out var owner, EntManager)
            && EntManager.TryGetComponent<MobHazardComponent>(owner, out var hazard))
        {
            HoldRetry(owner, hazard.EscapeRetry);
            _hazard.EscapeFailed((owner, hazard));
        }

        base.PlanShutdown(blackboard);
    }

    /// <summary>
    /// The nearest safe tiles ranked by the way there: straight distance plus <see cref="DoorCost"/> a door, from the
    /// grid's rooms. Tiles the rooms show no way to are left out.
    /// </summary>
    private List<(EntityCoordinates At, float Cost)> Rank(EntityUid owner, TransformComponent xform,
        MobHazardComponent hazard, float reach)
    {
        var ranked = new List<(EntityCoordinates At, float Cost)>();
        var grid = xform.GridUid;
        var gridComp = grid != null ? EntManager.GetComponentOrNull<MapGridComponent>(grid.Value) : null;
        var origin = grid != null && gridComp != null ? _map.CoordinatesToTile(grid.Value, gridComp, xform.Coordinates) : default;
        foreach (var target in _hazard.SafeTiles((owner, hazard), Pathfinding, reach))
        {
            if (ranked.Count >= Candidates)
                break;

            var cost = (target.Position - xform.LocalPosition).Length();
            if (grid != null && gridComp != null)
            {
                var doors = _rooms.DoorsBetween(grid.Value, origin, _map.CoordinatesToTile(grid.Value, gridComp, target));
                if (doors == int.MaxValue)
                    continue;

                cost += (doors ?? 0) * DoorCost;
            }

            ranked.Add((target, cost));
        }

        ranked.Sort((a, b) => a.Cost.CompareTo(b.Cost));
        return ranked;
    }
}
