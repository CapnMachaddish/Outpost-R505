using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;

/// <summary>Stop, drop and roll.</summary>
[NumobRequires]
public sealed partial class MobResistFireOperator : MobOperator
{
    private NumobSystem _ai = default!;
    private MobHazardSystem _hazard = default!;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _ai = sysManager.GetEntitySystem<NumobSystem>();
        _hazard = sysManager.GetEntitySystem<MobHazardSystem>();
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        _hazard.ResistFire(owner);
        _ai.Log(owner, MobDecisionKind.ResistFire, null);
        return HTNOperatorStatus.Finished;
    }
}
