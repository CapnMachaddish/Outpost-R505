using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Content.Server.NPC;
using Content.Server.NPC.Pathfinding;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Points;

/// <summary>Visit the search origin, then check unexplored tiles.</summary>
[NumobRequires(typeof(MobSearchComponent))]
public sealed partial class MobPickSearchOperator : MobPointOperator
{
    private MobCoverSystem _cover = default!;
    private MobSearchSystem _search = default!;
    private SharedMapSystem _map = default!;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _cover = sysManager.GetEntitySystem<MobCoverSystem>();
        _search = sysManager.GetEntitySystem<MobSearchSystem>();
        _map = sysManager.GetEntitySystem<SharedMapSystem>();
    }

    protected override async Task<(bool Valid, Dictionary<string, object>? Effects)> PlanMob(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        var search = EntManager.GetComponent<MobSearchComponent>(owner);
        if (!_search.TryGetSearch((owner, search), out var state)
            || !EntManager.TryGetComponent<MapGridComponent>(state.Grid, out var grid))
            return (false, null);

        var xform = EntManager.GetComponent<TransformComponent>(owner);
        var own = TransformSystem.GetMapCoordinates(owner, xform);
        if (Ai.ToMap(state.Origin).MapId != own.MapId)
            return (false, null);

        var flags = Pathfinding.GetFlags(blackboard);
        if (!state.OriginVisited)
        {
            var origin = state.Origin;
            var originPath = await PathTo(owner, xform.Coordinates, origin, 1.5f, flags, cancelToken);
            if (cancelToken.IsCancellationRequested)
                return (false, null);

            if (originPath.Result == PathResult.Path && Tactics.Safe(owner, originPath, origin))
                return Result(originPath, origin);

            state.OriginVisited = true;
        }

        var rays = 0;
        EntManager.TryGetComponent<MobCoverComponent>(owner, out var cover);
        var candidates = new List<(float Distance, Vector2i Tile, EntityCoordinates Coordinates)>();
        foreach (var (tile, _) in _search.GetField(state, (owner, search)))
        {
            if (candidates.Count >= search.Candidates)
                break;

            if (state.Searched.Contains(tile))
                continue;

            var coordinates = _map.GridTileToLocal(state.Grid, grid, tile);
            var point = TransformSystem.ToMapCoordinates(coordinates);
            var distance = (point.Position - own.Position).Length();
            if (distance <= search.LookRange && rays < search.Rays)
            {
                rays++;
                if (_cover.IsExposed(own, point))
                {
                    _search.MarkSeen(state, tile);
                    continue;
                }
            }

            if (!Ai.IsInsideLeash(owner, state.Grid, point, true))
                continue;

            if (cover != null)
                distance += cover.DangerWeight * _cover.GetDanger(state.Grid, tile, cover.DangerMemory);

            // Both are on the search's grid, the frame its heading is stored in.
            var fromOrigin = coordinates.Position - state.Origin.Position;
            if (state.Heading != Vector2.Zero && fromOrigin.LengthSquared() > 0.01f)
                distance -= search.HeadingWeight * Vector2.Dot(Vector2.Normalize(fromOrigin), state.Heading);

            candidates.Add((distance, tile, coordinates));
        }

        candidates.Sort(static (a, b) => a.Distance.CompareTo(b.Distance));
        for (var i = 0; i < candidates.Count && i < search.MaxPaths; i++)
        {
            var (_, tile, coordinates) = candidates[i];
            var path = await PathTo(owner, xform.Coordinates, coordinates, 0.5f, flags, cancelToken);
            if (cancelToken.IsCancellationRequested)
                return (false, null);

            if (path.Result == PathResult.Path && Tactics.Safe(owner, path, coordinates))
                return Result(path, coordinates);

            _search.MarkSeen(state, tile);
        }

        if (candidates.Count == 0)
            _search.End((owner, search));

        return (false, null);
    }

    public override void Startup(NPCBlackboard blackboard)
    {
        base.Startup(blackboard);

        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (EntManager.TryGetComponent<MobSearchComponent>(owner, out var search)
            && _search.TryGetSearch((owner, search), out var state)
            && EntManager.TryGetComponent<MapGridComponent>(state.Grid, out var grid)
            && blackboard.TryGetValue<EntityCoordinates>(TargetKey, out var goal, EntManager))
        {
            state.OriginVisited = true;
            _search.MarkSeen(state, _map.CoordinatesToTile(state.Grid, grid, goal));
        }
    }
}
