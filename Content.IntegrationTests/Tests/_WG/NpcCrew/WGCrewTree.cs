#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;
using Content.Server.NPC.HTN.PrimitiveTasks.Operators;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.NpcCrew;

/// <summary>
/// Runs a crew behaviour tree by hand on the server thread, without the planner or the walks: a test puts the crewman
/// where the tree would have walked him and steps it.
/// </summary>
public static class WGCrewTree
{
    /// <summary>
    /// Runs the first branch of a compound that plans, as the planner would pick it. A subtree at the end of the
    /// branch is stepped into. Gives the status it stopped on, or null when no branch plans.
    /// </summary>
    public static HTNOperatorStatus? Step(IEntityManager entMan, EntityUid mob, string compound)
    {
        var prototype = IoCManager.Resolve<IPrototypeManager>().Index<HTNCompoundPrototype>(compound);
        foreach (var branch in prototype.Branches)
        {
            if (Run(entMan, mob, branch) is { } status)
                return status;
        }

        return null;
    }

    /// <summary>
    /// Runs the first branch of a compound that holds a <typeparamref name="T"/>. Gives the status it stopped on, or
    /// null when that branch can't be planned.
    /// </summary>
    public static HTNOperatorStatus? RunBranch<T>(IEntityManager entMan, EntityUid mob, string compound) where T : HTNOperator
    {
        var prototype = IoCManager.Resolve<IPrototypeManager>().Index<HTNCompoundPrototype>(compound);
        var branch = prototype.Branches.First(b => b.Tasks.Any(t => t is HTNPrimitiveTask { Operator: T }));
        return Run(entMan, mob, branch);
    }

    /// <summary>
    /// Plans every task of a branch but the walks, then starts and updates each once in turn, stopping at the first
    /// that does not finish. Null when a precondition fails or a task does not plan.
    /// </summary>
    private static HTNOperatorStatus? Run(IEntityManager entMan, EntityUid mob, HTNBranch branch)
    {
        var blackboard = entMan.GetComponent<HTNComponent>(mob).Blackboard;
        if (branch.Preconditions.Any(c => !c.IsMet(blackboard)))
            return null;

        var tasks = branch.Tasks.OfType<HTNPrimitiveTask>().Where(t => t.Operator is not MoveToOperator).ToList();
        var effects = new List<Dictionary<string, object>?>();
        var planning = blackboard.ShallowClone();
        foreach (var task in tasks)
        {
            if (task.Preconditions.Any(c => !c.IsMet(planning)))
                return null;
            var (valid, planned) = task.Operator.Plan(planning, default).GetAwaiter().GetResult();
            if (!valid)
                return null;
            foreach (var (key, value) in planned ?? new Dictionary<string, object>())
            {
                planning.SetValue(key, value);
            }
            effects.Add(planned);
        }

        var status = HTNOperatorStatus.Finished;
        for (var i = 0; i < tasks.Count && status == HTNOperatorStatus.Finished; i++)
        {
            foreach (var (key, value) in effects[i] ?? new Dictionary<string, object>())
            {
                blackboard.SetValue(key, value);
            }
            tasks[i].Operator.Startup(blackboard);
            status = tasks[i].Operator.Update(blackboard, 0.1f);
            tasks[i].Operator.TaskShutdown(blackboard, status);
        }

        foreach (var task in tasks)
        {
            task.Operator.PlanShutdown(blackboard);
        }

        // A branch whose subtree plans nothing is no plan, as for the planner.
        if (status == HTNOperatorStatus.Finished && branch.Tasks.LastOrDefault() is HTNCompoundTask subtree)
            return Step(entMan, mob, subtree.Task);
        return status;
    }
}
