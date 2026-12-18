using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;

/// <summary>
/// Takes items off a body one at a time until the mob is done with it, or takes the one item it walked to.
/// </summary>
[NumobRequires(typeof(MobLootComponent))]
public sealed partial class MobLootOperator : MobOperator
{
    [Dependency] private IEntityManager _entManager = default!;
    [Dependency] private IGameTiming _timing = default!;
    private MobLootSystem _loot = default!;

    /// <summary>Blackboard key of the body or item.</summary>
    [DataField]
    public string Key = "LootTarget";

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _loot = sysManager.GetEntitySystem<MobLootSystem>();
    }

    public override void Startup(NPCBlackboard blackboard)
    {
        base.Startup(blackboard);

        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!_entManager.TryGetComponent<MobLootComponent>(owner, out var loot))
            return;

        var body = blackboard.TryGetValue<EntityUid>(Key, out var target, _entManager) && loot.Body == target;
        loot.NextTake = _timing.CurTime + (body ? _loot.Begin((owner, loot), target) : loot.Interval);
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!_entManager.TryGetComponent<MobLootComponent>(owner, out var loot)
            || !blackboard.TryGetValue<EntityUid>(Key, out var target, _entManager))
            return HTNOperatorStatus.Failed;

        var now = _timing.CurTime;
        if (now < loot.NextTake)
            return HTNOperatorStatus.Continuing;

        loot.NextTake = now + loot.Interval;
        if (loot.Body != target)
        {
            _loot.TakeItem((owner, loot), target);
            return HTNOperatorStatus.Finished;
        }

        if (!_loot.TakeOne((owner, loot), target))
            return HTNOperatorStatus.Finished;

        loot.NextTake = now + _loot.Begin((owner, loot), target);
        return HTNOperatorStatus.Continuing;
    }

    public override void TaskShutdown(NPCBlackboard blackboard, HTNOperatorStatus status)
    {
        base.TaskShutdown(blackboard, status);
        blackboard.Remove<EntityUid>(Key);
    }
}
