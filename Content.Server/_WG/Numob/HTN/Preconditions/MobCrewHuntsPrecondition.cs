using Content.Server._WG.NpcCrew.Components;
using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;
using Content.Shared._WG.NpcCrew;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>
/// Not met for a ship's crewman who only fights its own attackers, such as the pilot or a gunner, so an alert does
/// not pull it off its post to look for a hostile.
/// </summary>
[NumobRequires]
public sealed partial class MobCrewHuntsPrecondition : HTNPrecondition
{
    [Dependency] private IEntityManager _entManager = default!;

    public override bool IsMet(NPCBlackboard blackboard)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        return !_entManager.HasComponent<WGCrewComponent>(owner)
            || !_entManager.TryGetComponent<MobRulesComponent>(owner, out var rules)
            || rules.Engagement == MobEngagement.OnSight;
    }
}
