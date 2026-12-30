using System.Linq;
using Content.Server._WG.Numob.HTN.Preconditions;
using Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;
using Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Points;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;

namespace Content.Server._WG.Numob;

public sealed partial class NumobRequirementsSystem
{
    [Dependency] private MobJobSystem _jobs = default!;

    /// <summary>Validate the declared job filters and the path from each family root to its expected jobs.</summary>
    public void CheckJobs(List<string> problems)
    {
        foreach (var compound in _proto.EnumeratePrototypes<HTNCompoundPrototype>())
        {
            foreach (var branch in compound.Branches)
            {
                foreach (var condition in branch.Preconditions)
                {
                    if (condition is MobJobPrecondition gate)
                        CheckFilter(compound.ID, gate.Job, gate.Jobs, gate.Categories, gate.Stages, problems);
                }

                foreach (var task in branch.Tasks)
                {
                    if (task is not HTNPrimitiveTask primitive)
                        continue;

                    foreach (var condition in primitive.Preconditions)
                    {
                        if (condition is MobJobPrecondition gate)
                            CheckFilter(compound.ID, gate.Job, gate.Jobs, gate.Categories, gate.Stages, problems);
                    }

                    switch (primitive.Operator)
                    {
                        case MobJobFilterOperator filter:
                            CheckFilter(compound.ID, "", filter.Jobs, filter.Categories, null, problems);
                            break;
                        case MobPickJobGoalOperator pick:
                            CheckFilter(compound.ID, pick.Job, pick.Jobs, pick.Categories, null, problems);
                            break;
                        case MobJobStepOperator step:
                            CheckFilter(compound.ID, step.Job, step.Jobs, step.Categories, null, problems);
                            break;
                    }
                }
            }
        }

        foreach (var family in _proto.EnumeratePrototypes<MobFamilyPrototype>())
        {
            var root = family.Root?.Id ?? NumobSystem.DefaultRoot.Id;
            foreach (var name in family.ExpectedJobs)
            {
                if (!_jobs.TryGet(name, out var job))
                {
                    problems.Add($"{family.ID} expects unknown job {name}");
                    continue;
                }

                foreach (var stage in job.Stages)
                {
                    if (stage != MobJobSystem.Idle && !CanRunJob(root, job, stage))
                        problems.Add($"{family.ID} cannot reach {name}.{stage} from {root}");
                }
            }
        }
    }

    private void CheckFilter(string id, string name, List<string> names, List<MobJobCategory> categories,
        List<string>? stages, List<string> problems)
    {
        if (name.Length != 0 && (names.Count > 0 || categories.Count > 0))
            problems.Add($"{id} mixes a named job with a filter");

        foreach (var key in name.Length == 0 ? names : new List<string> { name })
        {
            if (!_jobs.TryGet(key, out var job))
            {
                problems.Add($"{id} references unknown job {key}");
                continue;
            }

            if (categories.Count > 0 && !categories.Contains(job.Category))
                problems.Add($"{id} excludes {key} with its category filter");

            if (stages == null)
                continue;
            foreach (var stage in stages)
            {
                if (!job.Stages.Contains(stage) || stage == MobJobSystem.Idle)
                    problems.Add($"{id} references unknown or inactive stage {key}.{stage}");
            }
        }
    }

    /// <summary>Follow category, job and stage filters to an action or a walk-only endpoint.</summary>
    public bool CanRunJob(string root, IMobJob job, string stage) =>
        ReachesJob(root, job, stage, new HashSet<string>());

    private bool ReachesJob(string id, IMobJob job, string stage, HashSet<string> visited)
    {
        if (!visited.Add(id) || !_proto.TryIndex<HTNCompoundPrototype>(id, out var compound))
            return false;

        bool Matches(string name, List<string> names, List<MobJobCategory> categories) =>
            name.Length > 0 ? name == job.JobName : new MobJobFilter(names, categories).Matches(job);

        bool Allows(MobJobPrecondition gate) =>
            Matches(gate.Job, gate.Jobs, gate.Categories) && (gate.Stages.Count == 0 || gate.Stages.Contains(stage));

        foreach (var branch in compound.Branches)
        {
            var allowed = branch.Preconditions.OfType<MobJobPrecondition>().All(Allows);

            var endpoint = false;
            foreach (var task in branch.Tasks)
            {
                if (!allowed)
                    break;
                if (task is HTNCompoundTask nested)
                {
                    if (ReachesJob(nested.Task, job, stage, visited))
                        return true;
                    continue;
                }

                if (task is not HTNPrimitiveTask primitive)
                    continue;

                if (!primitive.Preconditions.OfType<MobJobPrecondition>().All(Allows))
                {
                    allowed = false;
                    break;
                }

                switch (primitive.Operator)
                {
                    case MobJobFilterOperator filter:
                        allowed = new MobJobFilter(filter.Jobs, filter.Categories).Matches(job);
                        break;
                    case MobPickJobGoalOperator pick:
                        allowed = Matches(pick.Job, pick.Jobs, pick.Categories);
                        endpoint = true;
                        break;
                    case MobJobStepOperator step:
                        allowed = Matches(step.Job, step.Jobs, step.Categories);
                        endpoint = true;
                        break;
                }
            }

            if (allowed && endpoint)
                return true;
        }

        return false;
    }
}
