using System.Threading;
using System.Threading.Tasks;
using Content.Server.NPC;
using Content.Server.NPC.HTN;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;

/// <summary>
/// Sets which jobs the job nodes after it in the branch take, so one shared job compound serves every job tree: a
/// wrapper puts this before <c>WGNumobJobStepsCompound</c>. The filter lives only while planning and for the frame the
/// task runs.
/// </summary>
[NumobRequires]
public sealed partial class MobJobFilterOperator : MobOperator
{
    /// <summary>Blackboard key of the filter the job nodes read when they name no jobs or categories of their own.</summary>
    public const string FilterKey = NumobBlackboard.JobFilter;

    /// <summary>The jobs to take, by name. Empty: any.</summary>
    [DataField]
    public List<string> Jobs = new();

    /// <summary>The job categories to take. Empty: any.</summary>
    [DataField]
    public List<MobJobCategory> Categories = new();

    protected override Task<(bool Valid, Dictionary<string, object>? Effects)> PlanMob(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        return Task.FromResult<(bool Valid, Dictionary<string, object>? Effects)>((true,
            new Dictionary<string, object> { { FilterKey, new MobJobFilter(Jobs, Categories) } }));
    }

    public override void TaskShutdown(NPCBlackboard blackboard, HTNOperatorStatus status)
    {
        base.TaskShutdown(blackboard, status);
        blackboard.Remove<MobJobFilter>(FilterKey);
    }

    public override void PlanShutdown(NPCBlackboard blackboard)
    {
        base.PlanShutdown(blackboard);
        blackboard.Remove<MobJobFilter>(FilterKey);
    }

    /// <summary>
    /// The filter a job node uses: its own jobs and categories when it names any, else the one a filter node earlier in
    /// the branch set, else every job.
    /// </summary>
    public static MobJobFilter Resolve(NPCBlackboard blackboard, List<string> jobs, List<MobJobCategory> categories,
        IEntityManager entManager)
    {
        if (jobs.Count > 0 || categories.Count > 0)
            return new MobJobFilter(jobs, categories);

        return blackboard.TryGetValue<MobJobFilter>(FilterKey, out var filter, entManager) ? filter : default;
    }
}
