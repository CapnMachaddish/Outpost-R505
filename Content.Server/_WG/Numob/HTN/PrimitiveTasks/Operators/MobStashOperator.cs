using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;

/// <summary>Puts the weapons a merciful mob took off its foes into the armoury it walked to.</summary>
[NumobRequires(typeof(MobMercyComponent))]
public sealed partial class MobStashOperator : MobOperator
{
    [Dependency] private IEntityManager _entManager = default!;
    private MobMercySystem _mercy = default!;

    /// <summary>Blackboard key of the armoury.</summary>
    [DataField]
    public string TargetKey = "MercyTarget";

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _mercy = sysManager.GetEntitySystem<MobMercySystem>();
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        return blackboard.TryGetValue<EntityUid>(TargetKey, out var point, _entManager) && _mercy.Stash(owner, point)
            ? HTNOperatorStatus.Finished
            : HTNOperatorStatus.Failed;
    }

    public override void TaskShutdown(NPCBlackboard blackboard, HTNOperatorStatus status)
    {
        base.TaskShutdown(blackboard, status);
        blackboard.Remove<EntityUid>(TargetKey);
    }
}
