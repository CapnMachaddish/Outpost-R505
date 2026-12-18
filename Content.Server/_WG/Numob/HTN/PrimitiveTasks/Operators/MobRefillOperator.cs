using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;
using Content.Shared.DoAfter;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;

/// <summary>Refill the current magazine from a nearby ammo box.</summary>
[NumobRequires(typeof(MobInventoryComponent))]
public sealed partial class MobRefillOperator : MobOperator
{
    [Dependency] private IEntityManager _entManager = default!;
    private NumobSystem _ai = default!;
    private MobInventorySystem _inventory = default!;
    private SharedDoAfterSystem _doAfter = default!;

    /// <summary>Blackboard key of the ammo box.</summary>
    [DataField]
    public string Key = NumobBlackboard.Item;

    /// <summary>Blackboard key of the running transfer.</summary>
    [DataField]
    public string DoAfterKey = "RefillDoAfter";

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _ai = sysManager.GetEntitySystem<NumobSystem>();
        _inventory = sysManager.GetEntitySystem<MobInventorySystem>();
        _doAfter = sysManager.GetEntitySystem<SharedDoAfterSystem>();
    }

    public override void Startup(NPCBlackboard blackboard)
    {
        base.Startup(blackboard);
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        _inventory.DrawStowed(owner);
        _ai.Log(owner, MobDecisionKind.Reload);
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!_entManager.TryGetComponent<MobInventoryComponent>(owner, out var comp)
            || !_entManager.TryGetComponent<DoAfterComponent>(owner, out var doAfter)
            || !blackboard.TryGetValue<EntityUid>(Key, out var box, _entManager)
            || !_inventory.TryGetHeldGun(owner, out var gun))
            return HTNOperatorStatus.Failed;

        if (blackboard.TryGetValue<ushort>(DoAfterKey, out var running, _entManager)
            && _doAfter.GetStatus(owner, running, doAfter) == DoAfterStatus.Running)
            return HTNOperatorStatus.Continuing;

        // One transfer fills one magazine or gun. Start the next while the box still fits something.
        var next = doAfter.NextId;
        if (_inventory.TryFindRefill(owner, out var found, out var target)
            && found == box
            && _inventory.StartRefill((owner, comp), box, target)
            && _doAfter.GetStatus(owner, next, doAfter) == DoAfterStatus.Running)
        {
            blackboard.SetValue(DoAfterKey, next);
            return HTNOperatorStatus.Continuing;
        }

        return _inventory.IsEmpty(gun) ? HTNOperatorStatus.Failed : HTNOperatorStatus.Finished;
    }

    public override void TaskShutdown(NPCBlackboard blackboard, HTNOperatorStatus status)
    {
        base.TaskShutdown(blackboard, status);
        blackboard.Remove<ushort>(DoAfterKey);
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (_entManager.TryGetComponent<MobInventoryComponent>(owner, out var comp)
            && blackboard.TryGetValue<EntityUid>(Key, out var box, _entManager))
            _inventory.EndRefill((owner, comp), box);
    }
}
