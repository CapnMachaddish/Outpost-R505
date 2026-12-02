using System.Threading;
using System.Threading.Tasks;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;

namespace Content.Server._WG.NpcCrew.HTN;

/// <summary>Plans a walk to an available ship-gun console.</summary>
public sealed partial class WGPickGunneryOperator : HTNOperator
{
    [Dependency] private IEntityManager _entities = default!;
    private WGGunnerDutySystem _gunners = default!;
    private WGCrewSeatSystem _seats = default!;

    /// <summary>Walks to a free chair at the console instead, and fails at planning when there is none.</summary>
    [DataField]
    public bool Seat;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _gunners = sysManager.GetEntitySystem<WGGunnerDutySystem>();
        _seats = sysManager.GetEntitySystem<WGCrewSeatSystem>();
    }

    public override async Task<(bool Valid, Dictionary<string, object>? Effects)> Plan(NPCBlackboard blackboard, CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!_gunners.TryFindConsole(owner, out var console))
            return (false, null);

        var effects = new Dictionary<string, object> { { WGGunnerDutySystem.ConsoleKey, console } };
        var walkTo = console;
        if (Seat)
        {
            if (!_seats.TryFindSeat(owner, console, true, out var seat))
                return (false, null);
            walkTo = seat;
            effects[WGCrewSeatSystem.SeatKey] = seat;
        }

        effects[WGGunnerDutySystem.CoordinatesKey] = _entities.GetComponent<TransformComponent>(walkTo).Coordinates;
        return (true, effects);
    }

    public override void Startup(NPCBlackboard blackboard)
    {
        base.Startup(blackboard);
        if (Seat && blackboard.TryGetValue<EntityUid>(WGCrewSeatSystem.SeatKey, out var seat, _entities))
            _seats.StartWalk(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner), seat);
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime) => HTNOperatorStatus.Finished;
}
