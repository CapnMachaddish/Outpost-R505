using System.Threading;
using System.Threading.Tasks;
using Content.Server.NPC;
using Content.Server.NPC.Pathfinding;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Points;

/// <summary>
/// Path to the place a group ambusher stands in its target's way out. With no path the mob gives the place up and
/// attacks.
/// </summary>
[NumobRequires(typeof(MobLurkComponent))]
public sealed partial class MobPickBlockOperator : MobPointOperator
{
    private MobLurkSystem _lurk = default!;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _lurk = sysManager.GetEntitySystem<MobLurkSystem>();
    }

    protected override async Task<(bool Valid, Dictionary<string, object>? Effects)> PlanMob(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!_lurk.TryGetBlock(owner, out var position))
            return (false, null);

        var xform = EntManager.GetComponent<TransformComponent>(owner);
        // On the place already: stay, with no path asked for.
        if (_lurk.OnBlock(owner))
            return Target(xform.Coordinates);

        var target = Ai.ToGridCoordinates(position);
        var path = await PathTo(owner, xform.Coordinates, target, 1f, Pathfinding.GetFlags(blackboard), cancelToken);
        if (cancelToken.IsCancellationRequested)
            return (false, null);

        if (path.Result != PathResult.Path || !Tactics.Safe(owner, path, target))
        {
            _lurk.EndBlock(owner);
            return (false, null);
        }

        if (_lurk.NoteBlock(owner))
            Ai.Log(owner, MobDecisionKind.Block, position);

        return Result(path, target);
    }
}
