using System.Threading;
using System.Threading.Tasks;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;

namespace Content.Server._WG.NpcCrew.HTN;

/// <summary>
/// Picks the helm a pilot works and writes it and its coordinates to the blackboard. Fails at planning when the
/// grid has no usable helm, so the pilot idles instead.
/// </summary>
public sealed partial class WGPickHelmOperator : HTNOperator
{
    [Dependency] private IEntityManager _entManager = default!;

    private WGPilotDutySystem _pilot = default!;
    private WGCrewSeatSystem _seats = default!;

    /// <summary>Takes the nearest helm however it is turned, for the branch tried when no square one can be reached.</summary>
    [DataField]
    public bool AnyHelm;

    /// <summary>Walks to a free chair at the helm instead, and fails at planning when there is none.</summary>
    [DataField]
    public bool Seat;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _pilot = sysManager.GetEntitySystem<WGPilotDutySystem>();
        _seats = sysManager.GetEntitySystem<WGCrewSeatSystem>();
    }

    public override async Task<(bool Valid, Dictionary<string, object>? Effects)> Plan(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!_pilot.TryFindHelm(owner, out var helm, !AnyHelm))
            return (false, null);

        var effects = new Dictionary<string, object> { { WGPilotDutySystem.HelmKey, helm } };
        var walkTo = helm;
        if (Seat)
        {
            if (!_seats.TryFindSeat(owner, helm, true, out var seat))
                return (false, null);
            walkTo = seat;
            effects[WGCrewSeatSystem.SeatKey] = seat;
        }

        effects[WGPilotDutySystem.HelmCoordinatesKey] = _entManager.GetComponent<TransformComponent>(walkTo).Coordinates;
        return (true, effects);
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!_pilot.TryFindHelm(owner, out var helm, !AnyHelm))
            return HTNOperatorStatus.Failed;

        // The chair may have been taken since planning; the planner then finds the walk straight to the helm.
        var walkTo = helm;
        if (Seat)
        {
            if (!_seats.TryFindSeat(owner, helm, true, out var seat))
                return HTNOperatorStatus.Failed;
            walkTo = seat;
            _seats.StartWalk(owner, seat);
        }

        blackboard.SetValue(WGPilotDutySystem.HelmKey, helm);
        blackboard.SetValue(WGPilotDutySystem.HelmCoordinatesKey, _entManager.GetComponent<TransformComponent>(walkTo).Coordinates);
        return HTNOperatorStatus.Finished;
    }
}
