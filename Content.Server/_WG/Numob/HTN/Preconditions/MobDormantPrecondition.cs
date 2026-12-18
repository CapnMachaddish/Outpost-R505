using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>Checks for dormancy or a return home to rest.</summary>
[NumobRequires(typeof(MobDormantComponent))]
public sealed partial class MobDormantPrecondition : HTNPrecondition
{
    private MobDormantSystem _dormant = default!;

    /// <summary>Checks whether the mob is heading home instead of whether it is dormant.</summary>
    [DataField]
    public bool Returning;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _dormant = sysManager.GetEntitySystem<MobDormantSystem>();
    }

    public override bool IsMet(NPCBlackboard blackboard)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        return Returning ? _dormant.IsReturning(owner) : _dormant.IsDormant(owner);
    }
}
