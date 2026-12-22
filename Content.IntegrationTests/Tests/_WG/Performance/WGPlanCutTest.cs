#nullable enable
using System.Collections.Generic;
using Content.Server._WG.Numob;
using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Robust.Shared.CPUJob.JobQueues;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>A planner stops at the first branch that can't replace the running plan, and never before a better one.</summary>
[TestFixture]
[TestOf(typeof(HTNPlanJob))]
public sealed class WGPlanCutTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: htnCompound
  id: WGPlanCutRoot
  branches:
    - preconditions:
        - !type:KeyExistsPrecondition
          key: WGPlanCutFirst
      tasks:
        - !type:HTNCompoundTask
          task: WGPlanCutNested
    - preconditions:
        - !type:KeyExistsPrecondition
          key: WGPlanCutSecond
      tasks:
        - !type:HTNPrimitiveTask
          operator: !type:NoOperator
    - tasks:
        - !type:HTNPrimitiveTask
          operator: !type:NoOperator

- type: htnCompound
  id: WGPlanCutNested
  branches:
    - preconditions:
        - !type:KeyExistsPrecondition
          key: WGPlanCutNestedFirst
      tasks:
        - !type:HTNPrimitiveTask
          operator: !type:NoOperator
    - tasks:
        - !type:HTNPrimitiveTask
          operator: !type:NoOperator
";

    [Test]
    public async Task PlannerStopsBelowTheRunningPlan()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var prototypes = server.ResolveDependency<IPrototypeManager>();

        // The branches the plan found takes, or null when planning was cut short.
        int[]? Plan(int[]? running, bool stops, params string[] keys)
        {
            var blackboard = new NPCBlackboard();
            foreach (var key in keys)
            {
                blackboard.SetValue(key, true);
            }

            if (stops)
                blackboard.SetValue(NumobSystem.PlanEarlyExitKey, true);

            var root = new HTNCompoundTask { Task = "WGPlanCutRoot" };
            var job = new HTNPlanJob(10, prototypes, root, blackboard, running == null ? null : new List<int>(running));
            for (var i = 0; i < 100 && job.Status != JobStatus.Finished; i++)
            {
                job.Run();
            }

            Assert.That(job.Status, Is.EqualTo(JobStatus.Finished));
            Assert.That(job.Exception, Is.Null);
            Assert.That(job.WgCut, Is.EqualTo(job.Result == null), "A plan was cut and found, or neither.");
            return job.Result?.BranchTraversalRecord.ToArray();
        }

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(Plan(new[] { 1 }, true), Is.Null, "Planning goes on past the running branch.");
                Assert.That(Plan(new[] { 2 }, true), Is.Null, "Planning goes on once it has the running plan again.");
                Assert.That(Plan(new[] { 0, 0 }, true, "WGPlanCutFirst"), Is.Null, "A lower nested branch is planned.");

                Assert.That(Plan(new[] { 2 }, true, "WGPlanCutSecond"), Is.EqualTo(new[] { 1 }));
                Assert.That(Plan(new[] { 1 }, true, "WGPlanCutFirst"), Is.EqualTo(new[] { 0, 1 }));
                Assert.That(Plan(new[] { 0, 1 }, true, "WGPlanCutFirst", "WGPlanCutNestedFirst"), Is.EqualTo(new[] { 0, 0 }));

                Assert.That(Plan(null, true), Is.EqualTo(new[] { 2 }), "With no plan running the last branch isn't found.");
                Assert.That(Plan(new[] { 1 }, false), Is.EqualTo(new[] { 2 }), "Planning stops without the early exit.");
            });
        });

        await pair.CleanReturnAsync();
    }
}
