using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;

/// <summary>Start a search around the alert location.</summary>
[NumobRequires(typeof(MobSearchComponent), typeof(MobSensesComponent))]
public sealed partial class MobJoinSearchOperator : MobOperator
{
    [Dependency] private IEntityManager _entManager = default!;
    private MobSearchSystem _search = default!;
    private MobSensesSystem _senses = default!;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _search = sysManager.GetEntitySystem<MobSearchSystem>();
        _senses = sysManager.GetEntitySystem<MobSensesSystem>();
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!_entManager.TryGetComponent<MobSearchComponent>(owner, out var search)
            || !_senses.TryGetAlert(owner, out var alert, out var kind)
            || kind == MobAlertKind.Contact)
            return HTNOperatorStatus.Failed;

        _senses.ClearAlert(owner);
        _search.Join((owner, search), alert, kind == MobAlertKind.Loud);
        return HTNOperatorStatus.Finished;
    }
}
