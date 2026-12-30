using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>Waits for an ally unless a clear shot opens up.</summary>
[NumobRequires(typeof(MobSquadComponent))]
public sealed partial class MobWaitingPrecondition : HTNPrecondition
{
    private MobAimSystem _aim = default!;
    private MobSquadSystem _squad = default!;
    private MobSensesSystem _senses = default!;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _aim = sysManager.GetEntitySystem<MobAimSystem>();
        _squad = sysManager.GetEntitySystem<MobSquadSystem>();
        _senses = sysManager.GetEntitySystem<MobSensesSystem>();
    }

    public override bool IsMet(NPCBlackboard blackboard)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!_squad.IsWaiting(owner))
            return false;

        return _senses.Sense(owner) is not { HostileVisible: true } || _aim.IsBlocked(owner);
    }
}
