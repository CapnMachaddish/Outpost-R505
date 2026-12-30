using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>Requires a quiet period since the last sighting.</summary>
[NumobRequires(typeof(MobHauntComponent))]
public sealed partial class MobHauntPrecondition : HTNPrecondition
{
    [Dependency] private IEntityManager _entManager = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override bool IsMet(NPCBlackboard blackboard)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!_entManager.TryGetComponent<MobHauntComponent>(owner, out var haunt)
            || _entManager.System<MobMemorySystem>().TryGetRestless(owner, out _))
            return false;

        if (!_entManager.TryGetComponent<MobSensesComponent>(owner, out var senses))
            return true;

        var now = _timing.CurTime;
        return now >= senses.AlertUntil
            && now >= senses.GuardUntil
            && (senses.LastSeen == TimeSpan.Zero || now >= senses.LastSeen + haunt.CalmTime);
    }
}
