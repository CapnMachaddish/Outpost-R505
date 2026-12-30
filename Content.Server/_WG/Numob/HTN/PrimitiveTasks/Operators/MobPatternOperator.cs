using System.Threading;
using System.Threading.Tasks;
using Content.Server.NPC;
using Content.Server.NPC.HTN;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;

/// <summary>Run the current pattern while the picked opponent remains in sight.</summary>
[NumobRequires(typeof(MobPatternComponent), typeof(MobSensesComponent))]
public sealed partial class MobPatternOperator : MobOperator
{
    [Dependency] private IEntityManager _entities = default!;
    private MobPatternSystem _pattern = default!;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _pattern = sysManager.GetEntitySystem<MobPatternSystem>();
    }

    private HTNOperatorStatus Tick(NPCBlackboard blackboard, bool preview) =>
        blackboard.TryGetValue<EntityUid>(NumobBlackboard.Target, out var target, _entities)
            ? _pattern.Tick(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner), target, preview)
            : HTNOperatorStatus.Failed;

    protected override Task<(bool Valid, Dictionary<string, object>? Effects)> PlanMob(NPCBlackboard blackboard,
        CancellationToken cancelToken) =>
        Task.FromResult<(bool, Dictionary<string, object>?)>((Tick(blackboard, true) != HTNOperatorStatus.Failed, null));

    public override void TaskShutdown(NPCBlackboard blackboard, HTNOperatorStatus status)
    {
        if (status != HTNOperatorStatus.Finished)
            _pattern.Interrupt(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner));
        base.TaskShutdown(blackboard, status);
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime) => Tick(blackboard, false);
}
