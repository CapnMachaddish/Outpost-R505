using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>Met while the mob's ammo for its held gun is no worse than the given state.</summary>
[NumobRequires]
public sealed partial class MobAmmoPrecondition : HTNPrecondition
{
    private MobInventorySystem _inventory = default!;

    /// <summary>The worst ammo state that still meets the precondition.</summary>
    [DataField(required: true)]
    public MobAmmoState Worst;

    /// <summary>Met when the ammo is worse than that instead.</summary>
    [DataField]
    public bool Invert;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _inventory = sysManager.GetEntitySystem<MobInventorySystem>();
    }

    public override bool IsMet(NPCBlackboard blackboard)
    {
        var state = _inventory.GetAmmoState(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner));
        return state <= Worst != Invert;
    }
}
