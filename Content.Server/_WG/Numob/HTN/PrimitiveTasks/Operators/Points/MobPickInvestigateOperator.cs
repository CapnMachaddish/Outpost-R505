using System.Threading;
using System.Threading.Tasks;
using Content.Server.NPC;
using Robust.Shared.Map;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Points;

/// <summary>Pick a reachable alert within the leash.</summary>
[NumobRequires(typeof(MobSensesComponent))]
public sealed partial class MobPickInvestigateOperator : MobPointOperator
{
    private const string AlertKey = "MobInvestigation";
    private readonly record struct Alert(EntityCoordinates Position, MobAlertKind Kind, TimeSpan Until);

    protected override Task<(bool Valid, Dictionary<string, object>? Effects)> PlanMob(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        return Task.FromResult(PickAlert(owner));
    }

    private (bool Valid, Dictionary<string, object>? Effects) PickAlert(EntityUid owner)
    {
        if (!Senses.TryGetAlert(owner, out var alert, out var kind))
            return (false, null);

        // A search covers the tiles of a grid. Off a grid a searcher goes to the alert itself.
        var target = Ai.ToGridCoordinates(alert);
        var grid = TransformSystem.GetGrid(target);
        if (kind != MobAlertKind.Contact && grid != null && EntManager.HasComponent<MobSearchComponent>(owner))
            return (false, null);

        // A point in open space is on no grid, so the leash is measured from home. A mob out there has left its
        // leash already, so the point is not held against it.
        var open = grid == null
            && (EntManager.GetComponent<TransformComponent>(owner).GridUid == null || Ai.IsInLeashRange(owner, alert));
        if (!Ai.CanReach(owner, alert) || !open && !Ai.IsInsideLeash(owner, grid, alert))
            return (false, null);

        var senses = EntManager.GetComponent<MobSensesComponent>(owner);
        return (true, new Dictionary<string, object>
        {
            { TargetKey, target },
            { AlertKey, new Alert(senses.AlertPosition, kind, senses.AlertUntil) },
        });
    }

    public override void Startup(NPCBlackboard blackboard)
    {
        base.Startup(blackboard);

        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        // An alert heard while planning must remain for the next search.
        if (!blackboard.TryGetValue<Alert>(AlertKey, out var planned, EntManager))
            return;

        blackboard.Remove<Alert>(AlertKey);
        if (!EntManager.TryGetComponent<MobSensesComponent>(owner, out var senses)
            || planned != new Alert(senses.AlertPosition, senses.AlertKind, senses.AlertUntil))
            return;

        // A search takes over from here on a grid. Off a grid there is none, so the alert ends with this one look.
        if (EntManager.HasComponent<MobSearchComponent>(owner)
            && blackboard.TryGetValue<EntityCoordinates>(TargetKey, out var alerted, EntManager)
            && TransformSystem.GetGrid(alerted) != null)
            Senses.DowngradeAlert(owner);
        else
            Senses.ClearAlert(owner);
    }
}
