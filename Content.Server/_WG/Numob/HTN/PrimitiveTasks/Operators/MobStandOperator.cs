using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;

/// <summary>Makes a mob with nowhere to flee to turn and fight for its stand time.</summary>
[NumobRequires(typeof(MobPullBackComponent))]
public sealed partial class MobStandOperator : MobOperator
{
    private MobPullBackSystem _pullBack = default!;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _pullBack = sysManager.GetEntitySystem<MobPullBackSystem>();
    }

    public override void Startup(NPCBlackboard blackboard)
    {
        base.Startup(blackboard);
        _pullBack.Stand(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner), MobPullBackReason.NoRoute);
    }
}
