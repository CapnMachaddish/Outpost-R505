using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;
using Content.Shared.Hands.EntitySystems;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;

/// <summary>
/// Puts on the piece of pressure gear in the crewman's hand, or with <see cref="Return"/> puts a worn piece back in its
/// storage.
/// </summary>
[NumobRequires(typeof(MobEvaGearComponent))]
public sealed partial class MobEquipOperator : MobOperator
{
    [Dependency] private IEntityManager _entManager = default!;
    private MobEvaGearSystem _eva = default!;
    private MobItemUseSystem _items = default!;
    private SharedHandsSystem _hands = default!;

    /// <summary>Takes the piece off and stores it, not the other way round.</summary>
    [DataField]
    public bool Return;

    /// <summary>Blackboard key of the piece.</summary>
    [DataField]
    public string Key = NumobBlackboard.Item;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _eva = sysManager.GetEntitySystem<MobEvaGearSystem>();
        _items = sysManager.GetEntitySystem<MobItemUseSystem>();
        _hands = sysManager.GetEntitySystem<SharedHandsSystem>();
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!blackboard.TryGetValue<EntityUid>(Key, out var item, _entManager) || !_entManager.EntityExists(item))
            return HTNOperatorStatus.Failed;

        if (Return)
            return _eva.PutBack(owner, item) ? HTNOperatorStatus.Finished : HTNOperatorStatus.Failed;

        if (_eva.PutOn(owner, item))
            return HTNOperatorStatus.Finished;

        // It fits nowhere on it: it lets go of it and leaves it be for a while.
        _hands.TryDrop(owner, item);
        _items.Reject(owner, item);
        return HTNOperatorStatus.Failed;
    }
}
