using System.Threading;
using System.Threading.Tasks;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server._WG.Numob;
using Content.Server._WG.Numob.HTN;
using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;
using Content.Shared.Interaction;
using Robust.Shared.Map;

namespace Content.Server._WG.NpcCrew.HTN;

/// <summary>Choose an available console and a spot to use it from.</summary>
[NumobRequires(typeof(WGCrewComponent))]
public sealed partial class WGPickConsoleOperator : HTNOperator, IMobPlanPurpose
{
    MobPlanPurpose IMobPlanPurpose.Purpose => Seat ? MobPlanPurpose.ConsoleSeat : MobPlanPurpose.None;

    [Dependency] private IEntityManager _entManager = default!;

    /// <summary>Blackboard key of how close the walk to the console ends: on a stand tile, else within reach.</summary>
    public const string RangeKey = "WGCrewConsoleRange";

    /// <summary>How close to a stand tile the walk ends, so it is on it.</summary>
    private const float StandRange = 0.4f;

    private IWGCrewConsoleDuty _duty = default!;
    private WGCrewSeatSystem _seats = default!;
    private MobErrandSystem _errands = default!;
    private NumobSystem _ai = default!;
    private MobHazardSystem _hazard = default!;
    private SharedTransformSystem _transform = default!;

    /// <summary>The console to man.</summary>
    [DataField(required: true)]
    public WGCrewConsole Console;

    /// <summary>Use the nearest console regardless of layout.</summary>
    [DataField]
    public bool Any;

    /// <summary>Require a free chair at the console.</summary>
    [DataField]
    public bool Seat;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _duty = WGCrewConsoles.Duty(sysManager, Console);
        _seats = sysManager.GetEntitySystem<WGCrewSeatSystem>();
        _errands = sysManager.GetEntitySystem<MobErrandSystem>();
        _ai = sysManager.GetEntitySystem<NumobSystem>();
        _hazard = sysManager.GetEntitySystem<MobHazardSystem>();
        _transform = sysManager.GetEntitySystem<SharedTransformSystem>();
    }

    public override async Task<(bool Valid, Dictionary<string, object>? Effects)> Plan(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        if (!TryPick(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner), out var console, out var seat, out var walkTo,
                out var range))
            return (false, null);

        var effects = new Dictionary<string, object>
        {
            { _duty.ConsoleKey, console },
            { _duty.CoordinatesKey, walkTo },
            { RangeKey, range },
        };
        if (seat is { } chair)
            effects[WGCrewSeatSystem.SeatKey] = chair;

        return (true, effects);
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (Seat)
            _seats.EndMissedWalk(owner);

        if (!TryPick(owner, out var console, out var seat, out var walkTo, out var range))
            return HTNOperatorStatus.Failed;

        if (seat is { } chair && !_seats.StartWalk(owner, chair))
            return HTNOperatorStatus.Failed;

        blackboard.SetValue(_duty.ConsoleKey, console);
        blackboard.SetValue(_duty.CoordinatesKey, walkTo);
        blackboard.SetValue(RangeKey, range);
        // A chair left from an earlier plan would make the take treat this walk to the console as a walk to a chair.
        if (seat is { } picked)
            blackboard.SetValue(WGCrewSeatSystem.SeatKey, picked);
        else
            blackboard.Remove<EntityUid>(WGCrewSeatSystem.SeatKey);
        blackboard.Remove<bool>(WGTakeConsoleOperator.ReachedKey);
        return HTNOperatorStatus.Finished;
    }

    public override void PlanShutdown(NPCBlackboard blackboard)
    {
        // A walk to the console that failed on the way would be planned again at once, so the console is left a while.
        // A missed chair is passed over by EndMissedWalk instead.
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (blackboard.ContainsKey(NumobBlackboard.PlanFailed)
            && !blackboard.ContainsKey(WGTakeConsoleOperator.ReachedKey)
            && !blackboard.ContainsKey(WGCrewSeatSystem.SeatKey)
            && blackboard.TryGetValue<EntityUid>(_duty.ConsoleKey, out var console, _entManager))
            _errands.Reject(owner, console, WGTakeConsoleOperator.FailedWalkWait, WGTakeConsoleOperator.FailedTakeKind);

        base.PlanShutdown(blackboard);
    }

    private bool TryPick(EntityUid owner, out EntityUid console, out EntityUid? seat, out EntityCoordinates walkTo,
        out float range)
    {
        seat = null;
        walkTo = default;
        range = SharedInteractionSystem.InteractionRange;
        if (!_duty.TryFindConsole(owner, Any, out console)
            || _errands.RejectedFor(owner, console, WGTakeConsoleOperator.FailedTakeKind))
            return false;

        var target = console;
        if (Seat)
        {
            if (!_seats.TryFindSeat(owner, console, true, out var chair))
                return false;

            seat = chair;
            target = chair;
        }

        // Standing, it walks to a side of the console it can reach it from, as a player would round a window.
        if (!Seat && _ai.TryFindStand(console, _transform.GetMapCoordinates(owner), out var stand))
        {
            walkTo = stand;
            range = StandRange;
        }
        else
            walkTo = _entManager.GetComponent<TransformComponent>(target).Coordinates;

        // A console under another ship's fire, or in a fire, is left until it is safe to stand at.
        return _duty.AtConsole(owner) || !_hazard.IsHazard(owner, walkTo);
    }
}
