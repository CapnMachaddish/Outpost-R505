using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>Checks for a missing weapon or a need for a gun.</summary>
[NumobRequires(typeof(MobInventoryComponent))]
public sealed partial class MobUnarmedPrecondition : HTNPrecondition
{
    private MobInventorySystem _inventory = default!;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _inventory = sysManager.GetEntitySystem<MobInventorySystem>();
    }

    /// <summary>Checks for a mob that lost its gun, or is unarmed and prefers guns.</summary>
    [DataField]
    public bool Gun;

    public override bool IsMet(NPCBlackboard blackboard)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        return Gun ? _inventory.WantsGun(owner) : _inventory.IsUnarmed(owner);
    }
}
