using System.Threading;
using System.Threading.Tasks;
using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Pathfinding;
using Robust.Shared.Map;
using Robust.Shared.Random;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Points;

/// <summary>Reserve a spot near a matching landmark.</summary>
[NumobRequires(typeof(MobHauntComponent))]
public sealed partial class MobPickHauntOperator : MobPointOperator, IMobStroll
{
    private const string SpotKey = "MobHauntSpot";

    [Dependency] private IRobustRandom _random = default!;
    private MobSpotSystem _spots = default!;

    [DataField] public bool Rest;

    /// <summary>How many points beside the spot to try.</summary>
    [DataField]
    public int Samples;

    /// <summary>Distance from the spot to the point.</summary>
    [DataField]
    public float Step;

    /// <summary>Blackboard key of the angle to face at the point.</summary>
    [DataField]
    public string RotateKey = NumobBlackboard.RotateTarget;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _spots = sysManager.GetEntitySystem<MobSpotSystem>();
    }

    protected override async Task<(bool Valid, Dictionary<string, object>? Effects)> PlanMob(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        var haunt = EntManager.GetComponent<MobHauntComponent>(owner);
        var xform = EntManager.GetComponent<TransformComponent>(owner);
        var own = TransformSystem.GetMapCoordinates(owner, xform);

        // The shared sets are read before the first await.
        if (xform.GridUid is not { } grid || !_spots.TryPick((owner, haunt), grid, own, Rest, out var spot, out var use))
            return (false, null);

        var centre = TransformSystem.GetMapCoordinates(spot);
        var flags = Pathfinding.GetFlags(blackboard);
        for (var i = 0; i < Samples; i++)
        {
            var side = _random.NextAngle().ToVec();
            var point = new MapCoordinates(centre.Position + side * (use.Pose == MobSpotPose.Stand ? Step : 0.4f), centre.MapId);
            if (!Ai.IsInsideLeash(owner, xform.GridUid, point))
                continue;

            var target = Ai.ToGridCoordinates(point);
            if (!target.IsValid(EntManager))
                return (false, null);

            var path = await PathTo(owner, xform.Coordinates, target, 0.5f, flags, cancelToken);
            if (cancelToken.IsCancellationRequested)
                return (false, null);

            if (path.Result != PathResult.Path || !Tactics.Safe(owner, path, target))
                continue;

            return (true, new Dictionary<string, object>
            {
                { TargetKey, target },
                { PathfindKey, path },
                { RotateKey, (-side).ToWorldAngle() },
                { SpotKey, spot },
            });
        }

        return (false, null);
    }

    public override void Startup(NPCBlackboard blackboard)
    {
        base.Startup(blackboard);

        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!blackboard.TryGetValue<EntityUid>(SpotKey, out var spot, EntManager)
            || !EntManager.TryGetComponent<MobHauntComponent>(owner, out var haunt)
            || !EntManager.EntityExists(spot) || !_spots.Claim((owner, haunt), spot))
        {
            blackboard.Remove<EntityUid>(SpotKey);
            return;
        }

        if (blackboard.TryGetValue<EntityCoordinates>(TargetKey, out var point, EntManager))
            Ai.Log(owner, MobDecisionKind.Haunt, TransformSystem.ToMapCoordinates(point));
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        return blackboard.TryGetValue<EntityUid>(SpotKey, out var spot, EntManager)
            && _spots.TryGetSpot(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner), out var claimed) && spot == claimed
            ? HTNOperatorStatus.Finished : HTNOperatorStatus.Failed;
    }

    public override void PlanShutdown(NPCBlackboard blackboard)
    {
        base.PlanShutdown(blackboard);
        if (blackboard.TryGetValue<EntityUid>(SpotKey, out var spot, EntManager))
            _spots.Leave(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner));

        blackboard.Remove<EntityUid>(SpotKey);
    }
}
