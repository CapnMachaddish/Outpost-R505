using Content.Server.NPC;
using Content.Server.NPC.HTN;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;

/// <summary>Put away the drawn weapon.</summary>
[NumobRequires]
public sealed partial class MobHolsterWeaponOperator : MobOperator
{
    private MobInventorySystem _inventory = default!;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _inventory = sysManager.GetEntitySystem<MobInventorySystem>();
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        _inventory.TryHolster(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner));
        return HTNOperatorStatus.Finished;
    }
}
