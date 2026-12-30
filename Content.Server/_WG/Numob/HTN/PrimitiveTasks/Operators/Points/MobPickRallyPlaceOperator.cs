using System.Threading;
using System.Threading.Tasks;
using Content.Server.NPC;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Points;

/// <summary>Find the assigned position at the squad rally.</summary>
[NumobRequires(typeof(MobSquadComponent))]
public sealed partial class MobPickRallyPlaceOperator : MobPointOperator
{
    private MobSquadSystem _squad = default!;

    /// <summary>Blackboard key the range goes in.</summary>
    [DataField]
    public string RangeKey = "RallyRange";

    /// <summary>How long the pick waits after a walk to the place failed.</summary>
    [DataField]
    public TimeSpan FailRetry = TimeSpan.FromSeconds(2);

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _squad = sysManager.GetEntitySystem<MobSquadSystem>();
    }

    protected override Task<(bool Valid, Dictionary<string, object>? Effects)> PlanMob(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!_squad.TryGetRallyPlace(owner, out var place, out var range))
            return Task.FromResult<(bool Valid, Dictionary<string, object>? Effects)>((false, null));

        return Task.FromResult<(bool Valid, Dictionary<string, object>? Effects)>((true, new Dictionary<string, object>
        {
            { TargetKey, place },
            { RangeKey, range },
        }));
    }

    public override void PlanShutdown(NPCBlackboard blackboard)
    {
        // A walk to the place that failed would be planned again at once: the place goes, and the next pick waits.
        if (PlanFailed(blackboard) && blackboard.TryGetValue<EntityUid>(NPCBlackboard.Owner, out var owner, EntManager))
        {
            _squad.DropRallyPlace(owner);
            HoldRetry(owner, FailRetry);
        }

        base.PlanShutdown(blackboard);
    }
}
