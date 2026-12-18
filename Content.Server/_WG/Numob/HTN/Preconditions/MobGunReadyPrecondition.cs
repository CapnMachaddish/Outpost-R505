using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>Checks for a loaded gun in hand.</summary>
[NumobRequires]
public sealed partial class MobGunReadyPrecondition : HTNPrecondition
{
    private MobCombatSystem _combat = default!;

    /// <summary>Met instead when the mob holds a gun that is empty.</summary>
    [DataField]
    public bool Invert;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _combat = sysManager.GetEntitySystem<MobCombatSystem>();
    }

    public override bool IsMet(NPCBlackboard blackboard)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        return _combat.HasGun(owner) && _combat.HasEmptyGun(owner) == Invert;
    }
}
