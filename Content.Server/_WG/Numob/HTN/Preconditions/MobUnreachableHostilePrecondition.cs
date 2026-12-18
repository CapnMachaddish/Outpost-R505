using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>Checks whether the target is unreachable.</summary>
[NumobRequires(typeof(MobSensesComponent))]
public sealed partial class MobUnreachableHostilePrecondition : HTNPrecondition
{
    private NumobSystem _ai = default!;
    private MobSensesSystem _senses = default!;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _ai = sysManager.GetEntitySystem<NumobSystem>();
        _senses = sysManager.GetEntitySystem<MobSensesSystem>();
    }

    public override bool IsMet(NPCBlackboard blackboard)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (_senses.Sense(owner) is not { Hostile: not null } senses)
            return false;

        return senses.NoPath == senses.Hostile || senses.HostileVisible && !_ai.CanReach(owner, _ai.ToMap(senses.HostilePosition));
    }
}
