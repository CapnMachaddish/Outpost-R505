#nullable enable
using Content.Server._WG.Numob.HTN;
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.Numob;
using Content.Server._WG.Numob.HTN.Preconditions;
using Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;
using Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Points;
using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.Preconditions;
using Content.Server.NPC.HTN.PrimitiveTasks;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Numob;

/// <summary>
/// Every job node in the trees names a job some system registers, and only steps that job has; a step node only runs
/// under a check of its job's steps; and a walk's end is told apart as finished, failed or cut off.
/// </summary>
[TestFixture]
[TestOf(typeof(MobJobSystem))]
public sealed class MobJobTest
{
    [Test]
    public async Task JobNodesNameRealJobsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var jobs = server.EntMan.System<MobJobSystem>();
            var protos = server.ResolveDependency<IPrototypeManager>();
            var problems = new List<string>();
            var used = new HashSet<string>();
            var requirements = server.System<NumobRequirementsSystem>();
            requirements.CheckJobs(problems);
            var air = jobs.Jobs["MobEva"];
            foreach (var stage in new[] { "SafeAir", "Spare", "Refill" })
            {
                Assert.That(requirements.CanRunJob("WGCrewCompound", air, stage), Is.True);
                Assert.That(requirements.CanRunJob("WGCrewDutyCompound", air, stage), Is.False);
            }

            foreach (var job in jobs.Jobs.Values)
                Assert.That(requirements.CanRunJob("WGNumobJobCompound", job, job.Stages.First(s => s != MobJobSystem.Idle)),
                    Is.True, $"No shared category for {job.JobName}.");

            void CheckJob(string compound, string job, IEnumerable<string> stages)
            {
                // An empty job is the mob's active job, whichever it is.
                if (string.IsNullOrEmpty(job))
                    return;

                used.Add(job);
                if (!jobs.TryGet(job, out var registered))
                {
                    problems.Add($"{compound}: no system registers the job {job}");
                    return;
                }

                foreach (var stage in stages.Where(s => !registered.Stages.Contains(s)))
                    problems.Add($"{compound}: the {job} job has no step {stage}");
            }

            void CheckPreconditions(string compound, IEnumerable<HTNPrecondition> preconditions)
            {
                foreach (var precondition in preconditions.OfType<MobJobPrecondition>())
                    CheckJob(compound, precondition.Job, precondition.Stages);
            }

            foreach (var compound in protos.EnumeratePrototypes<HTNCompoundPrototype>())
            {
                foreach (var branch in compound.Branches)
                {
                    CheckPreconditions(compound.ID, branch.Preconditions);
                    foreach (var task in branch.Tasks.OfType<HTNPrimitiveTask>())
                    {
                        CheckPreconditions(compound.ID, task.Preconditions);
                        if (task.Operator is MobPickJobGoalOperator pick)
                            CheckJob(compound.ID, pick.Job, []);
                        else if (task.Operator is MobJobStepOperator step)
                        {
                            CheckJob(compound.ID, step.Job, []);
                            if (!branch.Preconditions.OfType<MobJobPrecondition>().Any(p => p.Job == step.Job))
                                problems.Add($"{compound.ID}: a {step.Job} step runs without a {step.Job} MobJobPrecondition on its branch");
                        }
                    }
                }
            }

            Assert.Multiple(() =>
            {
                Assert.That(problems, Is.Empty);
                Assert.That(jobs.Jobs.Keys, Is.SupersetOf(used));
                Assert.That(used, Is.Not.Empty, "no tree uses a job node");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PlanEndTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var jobs = entMan.System<MobJobSystem>();
            var mob = entMan.SpawnAttachedTo("MobCow", map.GridCoords);
            var htn = entMan.GetComponent<HTNComponent>(mob);
            var blackboard = htn.Blackboard;
            var running = htn.Plan;
            var plan = new HTNPlan(
                new List<HTNPrimitiveTask> { new() { Operator = new MobJobStepOperator() } },
                new List<int>(),
                new List<Dictionary<string, object>?> { null });

            htn.Plan = plan;
            try
            {
                Assert.That(jobs.PlanEnd(mob, blackboard), Is.EqualTo(MobJobEnd.Interrupted), "a plan cut off midway");

                blackboard.SetValue(NumobBlackboard.PlanFailed, true);
                Assert.That(jobs.PlanEnd(mob, blackboard), Is.EqualTo(MobJobEnd.Failed), "a plan whose step failed");
                blackboard.Remove<bool>(NumobBlackboard.PlanFailed);

                plan.Index = plan.Tasks.Count;
                Assert.That(jobs.PlanEnd(mob, blackboard), Is.EqualTo(MobJobEnd.Finished), "a plan run to its end");
            }
            finally
            {
                htn.Plan = running;
            }
        });

        await pair.CleanReturnAsync();
    }
}
