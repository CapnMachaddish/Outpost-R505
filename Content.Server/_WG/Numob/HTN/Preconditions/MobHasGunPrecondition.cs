using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>Checks for a gun.</summary>
[NumobRequires]
public sealed partial class MobHasGunPrecondition : HTNPrecondition
{
    private MobCombatSystem _combat = default!;

    /// <summary>Met when the mob has no gun instead.</summary>
    [DataField]
    public bool Invert;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _combat = sysManager.GetEntitySystem<MobCombatSystem>();
    }

    public override bool IsMet(NPCBlackboard blackboard)
    {
        return _combat.HasGun(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner)) != Invert;
    }
}
