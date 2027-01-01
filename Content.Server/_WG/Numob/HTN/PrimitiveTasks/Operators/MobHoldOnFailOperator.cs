using Content.Server.NPC;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;

/// <summary>
/// Passes through, and holds its branch back for a while when a later step of the plan fails, so a walk that fails
/// at once is not planned again every tick.
/// </summary>
[NumobRequires]
public sealed partial class MobHoldOnFailOperator : MobOperator
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IGameTiming _timing = default!;

    private const string StartKey = "MobHoldOnFailStart";

    /// <summary>How long the branch waits after its plan failed.</summary>
    [DataField]
    public TimeSpan Wait = TimeSpan.FromSeconds(5);

    /// <summary>A plan that ends this soon after it started counts as failed, such as a walk that is over at once.</summary>
    [DataField]
    public TimeSpan? QuickEnd;

    public override void Startup(NPCBlackboard blackboard)
    {
        base.Startup(blackboard);
        if (QuickEnd != null)
            blackboard.SetValue(StartKey, _timing.CurTime);
    }

    public override void PlanShutdown(NPCBlackboard blackboard)
    {
        var quick = QuickEnd is { } quickEnd && blackboard.TryGetValue<TimeSpan>(StartKey, out var start, _entities)
                    && _timing.CurTime - start < quickEnd;
        blackboard.Remove<TimeSpan>(StartKey);
        if ((quick || PlanFailed(blackboard))
            && blackboard.TryGetValue<EntityUid>(NPCBlackboard.Owner, out var owner, _entities))
            HoldRetry(owner, Wait);

        base.PlanShutdown(blackboard);
    }
}
