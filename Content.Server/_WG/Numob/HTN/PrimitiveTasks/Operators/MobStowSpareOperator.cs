using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;

/// <summary>Puts the held spare ammo on the blackboard into a bag or pocket and readies the gun again.</summary>
[NumobRequires(typeof(MobInventoryComponent))]
public sealed partial class MobStowSpareOperator : MobOperator
{
    [Dependency] private IEntityManager _entManager = default!;
    private MobInventorySystem _inventory = default!;

    /// <summary>Blackboard key of the spare.</summary>
    [DataField]
    public string Key = NumobBlackboard.Item;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _inventory = sysManager.GetEntitySystem<MobInventorySystem>();
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!blackboard.TryGetValue<EntityUid>(Key, out var item, _entManager) || !_entManager.EntityExists(item))
            return HTNOperatorStatus.Failed;

        return _inventory.StowSpare(owner, item) ? HTNOperatorStatus.Finished : HTNOperatorStatus.Failed;
    }
}
