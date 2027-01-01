using System.Threading;
using System.Threading.Tasks;
using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;
using Content.Server.NPC.HTN.PrimitiveTasks.Operators;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;

/// <summary>
/// A numob operator. It plans only when the mob has every component the operator requires and the node is not held
/// back for the mob by <see cref="HoldRetry"/>.
/// </summary>
public abstract partial class MobOperator : HTNOperator
{
    [Dependency] private IEntityManager _requiresEntManager = default!;
    private MobErrandSystem _retries = default!;

    private readonly List<Type> _required = new();

    /// <summary>This node's own key in the retry store, so two nodes never hold each other back.</summary>
    private readonly object _retryKey = new();

    /// <summary>The key <see cref="HoldRetry"/> holds the node back under; nodes that share one hold back together.</summary>
    protected virtual object RetryKey => _retryKey;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _retries = sysManager.GetEntitySystem<MobErrandSystem>();
        _required.Clear();
        NumobRequirements.Collect(this, _required);
    }

    /// <summary>A finished plan that is not valid.</summary>
    protected static readonly Task<(bool, Dictionary<string, object>?)> InvalidPlan =
        Task.FromResult<(bool, Dictionary<string, object>?)>((false, null));

    /// <summary>A finished valid plan with no effects.</summary>
    protected static readonly Task<(bool, Dictionary<string, object>?)> EmptyPlan =
        Task.FromResult<(bool, Dictionary<string, object>?)>((true, null));

    /// <summary>A finished plan, for a node that plans without waiting on anything.</summary>
    protected static Task<(bool Valid, Dictionary<string, object>? Effects)> Plan(bool valid,
        Dictionary<string, object>? effects)
    {
        return Task.FromResult<(bool Valid, Dictionary<string, object>? Effects)>((valid, effects));
    }

    public sealed override Task<(bool Valid, Dictionary<string, object>? Effects)> Plan(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        foreach (var type in _required)
        {
            if (!_requiresEntManager.HasComponent(owner, type))
                return InvalidPlan;
        }

        if (!_retries.MayRetry(owner, RetryKey) || !MayPlan(owner))
            return InvalidPlan;

        return PlanMob(blackboard, cancelToken);
    }

    /// <summary>Whether the mob can do what this node plans at all, asked before <see cref="PlanMob"/>.</summary>
    protected virtual bool MayPlan(EntityUid owner)
    {
        return true;
    }

    /// <summary>Plans the task for a mob that has every required component.</summary>
    protected virtual Task<(bool Valid, Dictionary<string, object>? Effects)> PlanMob(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        return EmptyPlan;
    }

    /// <summary>
    /// Keeps this node from planning for the mob for a while, after it found nothing or its plan failed. Planning may
    /// call it: the hold is a memo only this node reads.
    /// </summary>
    protected void HoldRetry(EntityUid owner, TimeSpan wait)
    {
        _retries.HoldRetry(owner, RetryKey, wait);
    }

    /// <summary>Whether the plan is shutting down because one of its steps failed, for use in <c>PlanShutdown</c>.</summary>
    protected static bool PlanFailed(NPCBlackboard blackboard)
    {
        return blackboard.ContainsKey(NumobBlackboard.PlanFailed);
    }

    /// <summary>Whether the plan is shutting down because a walk in it failed, for use in <c>PlanShutdown</c>.</summary>
    protected static bool WalkFailed(NPCBlackboard blackboard, IEntityManager entManager)
    {
        return PlanFailed(blackboard)
            && blackboard.TryGetValue<HTNPlan>(NumobBlackboard.FailedPlan, out var plan, entManager)
            && plan.CurrentOperator is MoveToOperator or MobFireMoveOperator;
    }
}
