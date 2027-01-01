using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;
using Content.Shared.DoAfter;
using Content.Shared.Interaction;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;

/// <summary>Takes the weapons off a downed foe in reach, then cuffs it when the mob holds cuffs.</summary>
[NumobRequires(typeof(MobMercyComponent))]
public sealed partial class MobSubdueOperator : MobOperator
{
    [Dependency] private IEntityManager _entManager = default!;
    private MobMercySystem _mercy = default!;
    private SharedDoAfterSystem _doAfter = default!;
    private SharedInteractionSystem _interaction = default!;

    /// <summary>Blackboard key of the cuffs. Unset, the mob only takes weapons.</summary>
    [DataField]
    public string Key = NumobBlackboard.Item;

    /// <summary>Blackboard key of the foe.</summary>
    [DataField]
    public string TargetKey = "MercyTarget";

    /// <summary>Blackboard key of the cuffing do-after in progress.</summary>
    [DataField]
    public string DoAfterKey = "MercyDoAfter";

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _mercy = sysManager.GetEntitySystem<MobMercySystem>();
        _doAfter = sysManager.GetEntitySystem<SharedDoAfterSystem>();
        _interaction = sysManager.GetEntitySystem<SharedInteractionSystem>();
    }

    public override void Startup(NPCBlackboard blackboard)
    {
        base.Startup(blackboard);
        if (blackboard.TryGetValue<EntityUid>(TargetKey, out var foe, _entManager))
            _mercy.Begin(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner), foe);
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!blackboard.TryGetValue<EntityUid>(TargetKey, out var foe, _entManager)
            || !_entManager.EntityExists(foe)
            || !_entManager.TryGetComponent<DoAfterComponent>(owner, out var doAfter))
            return HTNOperatorStatus.Failed;

        if (blackboard.TryGetValue<ushort>(DoAfterKey, out var running, _entManager)
            && _doAfter.GetStatus(owner, running, doAfter) == DoAfterStatus.Running)
            return HTNOperatorStatus.Continuing;

        // A foe back on its feet is left alone. One out of reach is given up on after a few visits.
        if (!_mercy.IsDown(foe, out var dead))
            return HTNOperatorStatus.Finished;

        if (!_interaction.InRangeUnobstructed(owner, foe))
        {
            _mercy.GiveUp(owner, foe);
            return HTNOperatorStatus.Failed;
        }

        if (_mercy.Disarm(owner, foe))
            return HTNOperatorStatus.Continuing;

        if (dead
            || !blackboard.TryGetValue<EntityUid>(Key, out var cuffs, _entManager)
            || !_entManager.EntityExists(cuffs)
            || _mercy.IsCuffed(foe))
            return HTNOperatorStatus.Finished;

        var next = doAfter.NextId;
        if (!_mercy.Cuff(owner, foe, cuffs))
        {
            _mercy.GiveUp(owner, foe);
            return HTNOperatorStatus.Failed;
        }

        if (_doAfter.GetStatus(owner, next, doAfter) == DoAfterStatus.Running)
            blackboard.SetValue(DoAfterKey, next);

        return HTNOperatorStatus.Continuing;
    }

    public override void TaskShutdown(NPCBlackboard blackboard, HTNOperatorStatus status)
    {
        base.TaskShutdown(blackboard, status);
        blackboard.Remove<ushort>(DoAfterKey);
        End(blackboard);
    }

    // The plan can stop before this step, with the cuffs in hand and the gun put away, so the work ends here too.
    public override void PlanShutdown(NPCBlackboard blackboard)
    {
        base.PlanShutdown(blackboard);
        End(blackboard);
        blackboard.Remove<EntityUid>(Key);
        blackboard.Remove<EntityUid>(TargetKey);
    }

    private void End(NPCBlackboard blackboard)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        EntityUid? cuffs = blackboard.TryGetValue<EntityUid>(Key, out var item, _entManager) ? item : null;
        _mercy.End(owner, cuffs);
    }
}
