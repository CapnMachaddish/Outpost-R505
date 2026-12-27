using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server._WG.Numob.HTN;
using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;

namespace Content.Server._WG.NpcCrew.HTN;

/// <summary>The ship is at battle stations and this role has no console duty.</summary>
[NumobRequires(typeof(WGCrewComponent))]
public sealed partial class WGCrewAtStationsPrecondition : HTNPrecondition
{
    [Dependency] private IEntityManager _entManager = default!;

    /// <summary>Also requires that it stands to arms, weapon out (an on-sight hand).</summary>
    [DataField]
    public bool Arms;

    public override bool IsMet(NPCBlackboard blackboard)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        var readiness = _entManager.System<WGCrewReadinessSystem>();
        return readiness.AtStations(owner) && (!Arms || readiness.StandsToArms(owner));
    }
}
