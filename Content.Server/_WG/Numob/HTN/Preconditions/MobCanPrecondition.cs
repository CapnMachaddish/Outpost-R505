using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>Met when the mob's body and gear let it do all of one list and none of the other (<see cref="MobSelfSystem"/>).</summary>
public sealed partial class MobCanPrecondition : HTNPrecondition, INumobRequirements
{
    private MobSelfSystem _self = default!;

    [DataField]
    public MobAbility Can;

    [DataField]
    public MobAbility Cannot;

    /// <summary>A mob without self-assessment passes positive checks but cannot report a missing ability.</summary>
    public void GetRequirements(List<Type> required)
    {
        if (Cannot != MobAbility.None)
            required.Add(typeof(MobSelfComponent));
    }

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _self = sysManager.GetEntitySystem<MobSelfSystem>();
    }

    public override bool IsMet(NPCBlackboard blackboard)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        return _self.Can(owner, Can) && (Cannot == MobAbility.None || _self.Lacks(owner, Cannot) == Cannot);
    }
}
