using System.Threading;
using System.Threading.Tasks;
using Content.Server.NPC;
using Content.Server.NPC.Pathfinding;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Points;

/// <summary>Pick a tile from which a holding member of a search watches a door of the search area.</summary>
[NumobRequires(typeof(MobSearchComponent))]
public sealed partial class MobPickCoverExitOperator : MobPointOperator
{
    [Dependency] private IGameTiming _timing = default!;
    private MobSearchSystem _search = default!;
    private SharedMapSystem _map = default!;

    /// <summary>Blackboard key of the angle to face.</summary>
    [DataField]
    public string RotateKey = NumobBlackboard.RotateTarget;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _search = sysManager.GetEntitySystem<MobSearchSystem>();
        _map = sysManager.GetEntitySystem<SharedMapSystem>();
    }

    protected override async Task<(bool Valid, Dictionary<string, object>? Effects)> PlanMob(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        var search = EntManager.GetComponent<MobSearchComponent>(owner);
        var xform = EntManager.GetComponent<TransformComponent>(owner);
        if (!search.CoverExits
            || !_search.TryGetSearch((owner, search), out var state)
            || search.ExitSkip == state.Id
            || xform.GridUid != state.Grid
            || !EntManager.TryGetComponent<MapGridComponent>(state.Grid, out var grid))
            return (false, null);

        var from = _map.LocalToTile(state.Grid, grid, xform.Coordinates);
        if (!_search.TryCoverExit(state, (owner, search), from, out var door, out var stand))
            return (false, null);

        var spot = _map.GridTileToLocal(state.Grid, grid, stand);
        var doorway = TransformSystem.ToMapCoordinates(_map.GridTileToLocal(state.Grid, grid, door));
        var facing = doorway.Position - TransformSystem.ToMapCoordinates(spot).Position;
        var now = _timing.CurTime;
        var offset = stand - from;
        if (search.ExitSearch != state.Id || search.ExitDoor != door)
        {
            // The search area can reach a door the mob has no route to, such as through a door it cannot open.
            var path = await PathTo(owner, xform.Coordinates, spot, 1f, Pathfinding.GetFlags(blackboard), cancelToken);
            if (cancelToken.IsCancellationRequested)
                return (false, null);

            if (path.Result != PathResult.Path)
            {
                state.ExitClaims.Remove(door);
                state.NoRoute.Add(door);
                Ai.Log(owner, MobDecisionKind.CoverExitNoRoute, doorway);
                return (false, null);
            }

            search.ExitSearch = state.Id;
            search.ExitDoor = door;
            search.ExitSince = now;
            Ai.Log(owner, MobDecisionKind.CoverExit, doorway);
        }
        else if (Math.Abs(offset.X) <= 1 && Math.Abs(offset.Y) <= 1)
        {
            search.ExitSince = now;
        }
        else if (now - search.ExitSince > search.ExitGiveUp)
        {
            // It cannot get to the door, so another member may take it.
            state.ExitClaims.Remove(door);
            search.ExitSkip = state.Id;
            return (false, null);
        }

        return (true, new Dictionary<string, object>
        {
            { TargetKey, spot },
            { RotateKey, facing.ToWorldAngle() },
        });
    }
}
