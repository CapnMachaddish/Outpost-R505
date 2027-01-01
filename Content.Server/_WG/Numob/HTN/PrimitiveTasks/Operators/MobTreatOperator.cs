using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;
using Content.Shared.DoAfter;
using Content.Shared.Interaction;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;

/// <summary>Uses the held item on an ally in reach until it does nothing more for the ally.</summary>
[NumobRequires(typeof(MobAidComponent))]
public sealed partial class MobTreatOperator : MobOperator
{
    [Dependency] private IEntityManager _entManager = default!;
    private MobAidSystem _aid = default!;
    private MobItemUseSystem _items = default!;
    private SharedDoAfterSystem _doAfter = default!;
    private SharedInteractionSystem _interaction = default!;

    /// <summary>Blackboard key of the item.</summary>
    [DataField]
    public string Key = NumobBlackboard.Item;

    /// <summary>Blackboard key of the ally.</summary>
    [DataField]
    public string PatientKey = "Patient";

    /// <summary>Blackboard key of the first do-after this visit could have started.</summary>
    [DataField]
    public string DoAfterKey = "AidDoAfter";

    /// <summary>Blackboard key of how the ally stood when the treatment last helped.</summary>
    [DataField]
    public string ProgressKey = "AidProgress";

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _aid = sysManager.GetEntitySystem<MobAidSystem>();
        _items = sysManager.GetEntitySystem<MobItemUseSystem>();
        _doAfter = sysManager.GetEntitySystem<SharedDoAfterSystem>();
        _interaction = sysManager.GetEntitySystem<SharedInteractionSystem>();
    }

    public override void Startup(NPCBlackboard blackboard)
    {
        base.Startup(blackboard);
        if (blackboard.TryGetValue<EntityUid>(PatientKey, out var patient, _entManager))
            _aid.Begin(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner), patient);
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!blackboard.TryGetValue<EntityUid>(Key, out var item, _entManager)
            || !blackboard.TryGetValue<EntityUid>(PatientKey, out var patient, _entManager)
            || !_entManager.EntityExists(patient)
            || !_entManager.TryGetComponent<DoAfterComponent>(owner, out var doAfter))
            return HTNOperatorStatus.Failed;

        _aid.HoldPatient(patient);
        var hasRunning = blackboard.TryGetValue<ushort>(DoAfterKey, out var running, _entManager);

        // A treatment that leaves the ally no better for a while does nothing: the item is set aside.
        if (!blackboard.TryGetValue<MobTreatProgress>(ProgressKey, out var progress, _entManager)
            || _items.Better(patient, progress))
            blackboard.SetValue(ProgressKey, _items.Progress(patient));
        else if (_aid.Futile(owner, item, progress))
        {
            if (hasRunning && _doAfter.GetStatus(owner, running, doAfter) == DoAfterStatus.Running)
                _doAfter.Cancel(owner, running, doAfter);

            return HTNOperatorStatus.Failed;
        }

        if (hasRunning && _doAfter.GetStatus(owner, running, doAfter) == DoAfterStatus.Running)
        {
            // A healing item repeats by itself. Stop it once the ally no longer needs it, so none is wasted.
            if (!_aid.StillNeeds(owner, patient, item))
                _doAfter.Cancel(owner, running, doAfter);

            return HTNOperatorStatus.Continuing;
        }

        if (!_aid.StillNeeds(owner, patient, item))
            return HTNOperatorStatus.Finished;

        // MobFindAidOperator counts the miss when the failed plan shuts down.
        if (!_interaction.InRangeUnobstructed(owner, patient))
            return HTNOperatorStatus.Failed;

        var next = doAfter.NextId;
        if (!_aid.Treat(owner, patient, item, out var tried))
            return HTNOperatorStatus.Failed;

        if (_doAfter.GetStatus(owner, next, doAfter) == DoAfterStatus.Running)
        {
            blackboard.SetValue(DoAfterKey, next);
            _aid.TreatStarted(owner);
        }
        // An item that is still there and started nothing, such as a pack for a wound the ally lacks, is set aside.
        else if (tried && _entManager.EntityExists(item) && _aid.NoEffect(owner, item))
            return HTNOperatorStatus.Failed;

        return HTNOperatorStatus.Continuing;
    }

    public override void TaskShutdown(NPCBlackboard blackboard, HTNOperatorStatus status)
    {
        base.TaskShutdown(blackboard, status);
        blackboard.Remove<ushort>(DoAfterKey);
        blackboard.Remove<MobTreatProgress>(ProgressKey);
        End(blackboard);
    }

    // The plan can stop before this step, with the item in hand and the gun put away, so the visit ends here too.
    public override void PlanShutdown(NPCBlackboard blackboard)
    {
        base.PlanShutdown(blackboard);
        End(blackboard);
        blackboard.Remove<EntityUid>(Key);
        blackboard.Remove<EntityUid>(PatientKey);
    }

    private void End(NPCBlackboard blackboard)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (blackboard.TryGetValue<EntityUid>(Key, out var item, _entManager)
            && blackboard.TryGetValue<EntityUid>(PatientKey, out var patient, _entManager))
            _aid.End(owner, patient, item);
    }
}
