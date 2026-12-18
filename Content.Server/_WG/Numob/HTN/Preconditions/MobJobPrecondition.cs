using Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;
using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;

namespace Content.Server._WG.Numob.HTN.Preconditions;

/// <summary>Checks the current step of a named job, or of the highest-priority job under way that passes the filter.</summary>
[NumobRequires]
public sealed partial class MobJobPrecondition : HTNPrecondition
{
    [Dependency] private IEntityManager _entManager = default!;
    private MobJobSystem _jobs = default!;

    /// <summary>The job, by the name its system registers. Empty: whichever job the mob has under way.</summary>
    [DataField]
    public string Job = string.Empty;

    /// <summary>With no <see cref="Job"/>, only these jobs. Empty: the filter a <c>MobJobFilterOperator</c> set, else any.</summary>
    [DataField]
    public List<string> Jobs = new();

    /// <summary>With no <see cref="Job"/>, only jobs of these categories. Empty: as <see cref="Jobs"/>.</summary>
    [DataField]
    public List<MobJobCategory> Categories = new();

    /// <summary>The steps to match. Empty: any step of a job under way.</summary>
    [DataField]
    public List<string> Stages = new();

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _jobs = sysManager.GetEntitySystem<MobJobSystem>();
    }

    public override bool IsMet(NPCBlackboard blackboard)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        var filter = MobJobFilterOperator.Resolve(blackboard, Jobs, Categories, _entManager);
        if (!_jobs.TryResolve(owner, Job, filter, out _, out var stage))
            return false;

        return Stages.Count > 0 ? Stages.Contains(stage) : stage != MobJobSystem.Idle;
    }
}
