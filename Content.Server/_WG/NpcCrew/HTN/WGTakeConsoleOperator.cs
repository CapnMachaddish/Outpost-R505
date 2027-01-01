using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server._WG.Numob;
using Content.Server._WG.Numob.HTN;
using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;

namespace Content.Server._WG.NpcCrew.HTN;

/// <summary>Stay at the selected console until relieved or interrupted.</summary>
[NumobRequires(typeof(WGCrewComponent))]
public sealed partial class WGTakeConsoleOperator : HTNOperator
{
    [Dependency] private IEntityManager _entManager = default!;

    private IWGCrewConsoleDuty _duty = default!;
    private WGCrewSeatSystem _seats = default!;
    private MobErrandSystem _errands = default!;
    private NumobSystem _numob = default!;

    /// <summary>Reject list kind for a console a crewman failed to take.</summary>
    public const string FailedTakeKind = "console-take";

    /// <summary>Blackboard flag set once the walk to the console ended and the take was tried.</summary>
    public const string ReachedKey = "WGCrewConsoleReached";

    /// <summary>How long a console it failed to walk to is left before it tries it again.</summary>
    public static readonly TimeSpan FailedWalkWait = TimeSpan.FromSeconds(10);

    /// <summary>The console to man.</summary>
    [DataField(required: true)]
    public WGCrewConsole Console;

    /// <summary>How long a console it failed to take is left before it tries it again.</summary>
    [DataField]
    public TimeSpan FailedTakeWait = TimeSpan.FromSeconds(10);

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _duty = WGCrewConsoles.Duty(sysManager, Console);
        _seats = sysManager.GetEntitySystem<WGCrewSeatSystem>();
        _errands = sysManager.GetEntitySystem<MobErrandSystem>();
        _numob = sysManager.GetEntitySystem<NumobSystem>();
    }

    public override void Startup(NPCBlackboard blackboard)
    {
        base.Startup(blackboard);
        if (!blackboard.TryGetValue<EntityUid>(_duty.ConsoleKey, out var console, _entManager))
            return;

        // Into the chair first: buckling moves it onto it, and the console is checked for reach from there.
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        blackboard.SetValue(ReachedKey, true);
        var seated = _seats.TrySeat(owner, console);
        if (_duty.TakeConsole(owner, console))
            return;

        // It walked to a chair it could not sit in and stopped out of reach: that chair is passed over, and the next
        // plan walks to another or to the console itself.
        if (!seated && blackboard.ContainsKey(WGCrewSeatSystem.SeatKey))
        {
            _seats.EndMissedWalk(owner);
            return;
        }

        // A console it reached and could not take is left a while, or the next plan picks it again at once.
        _errands.Reject(owner, console, FailedTakeWait, FailedTakeKind);
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);

        // A new duty isn't a better branch, so the planner would keep this plan forever; let go here.
        if (blackboard.TryGetValue<string>(WGCrewSystem.DutyKey, out var duty, _entManager) && duty != _duty.Duty)
        {
            _numob.TraceNote(owner, "console", $"{_duty.Duty} hold ends: duty now {duty}");
            _duty.ReleaseConsole(owner);
            return HTNOperatorStatus.Failed;
        }

        if (_duty.AtConsole(owner))
            return HTNOperatorStatus.Continuing;

        _numob.TraceNote(owner, "console", $"{_duty.Duty} hold ends: no longer at the console");
        return HTNOperatorStatus.Failed;
    }

    public override void TaskShutdown(NPCBlackboard blackboard, HTNOperatorStatus status)
    {
        base.TaskShutdown(blackboard, status);

        // A plain failure is also how an NPC is put to sleep when no player is near; the duty's system then decides.
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (status == HTNOperatorStatus.Failed && _duty.KeepsOnFailure(owner))
            return;

        _duty.ReleaseConsole(owner);
    }
}
