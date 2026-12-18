using System.Threading;
using System.Threading.Tasks;
using Content.Server.NPC;
using Content.Server.NPC.Pathfinding;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;

/// <summary>
/// Picks the item that best meets a need the mob posted, for it to fetch (<see cref="MobNeedSystem"/>). An item with
/// no way to it is passed over for the next best, a few times at most.
/// </summary>
[NumobRequires(typeof(MobItemUseComponent), typeof(MobNeedsComponent))]
public sealed partial class MobFindForNeedOperator : MobFindItemBaseOperator
{
    private MobBarkSystem _bark = default!;
    private MobNeedSystem _needs = default!;
    private PathfindingSystem _pathfinding = default!;

    /// <summary>Most items tried in one plan before it gives up.</summary>
    [DataField]
    public int Tries = 3;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _bark = sysManager.GetEntitySystem<MobBarkSystem>();
        _needs = sysManager.GetEntitySystem<MobNeedSystem>();
        _pathfinding = sysManager.GetEntitySystem<PathfindingSystem>();
    }

    protected override bool TryFind(EntityUid owner, out EntityUid item)
    {
        return _needs.TryGetFetch(owner, out item);
    }

    protected override async Task<(bool Valid, Dictionary<string, object>? Effects)> PlanMob(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        var flags = _pathfinding.GetFlags(blackboard);
        for (var i = 0; i < Tries; i++)
        {
            if (!TryFind(owner, out var item) || NeedsClaim(owner, item) && Errands.ClaimedByOther(owner, item))
                return (false, null);

            // No way to it: CanReach has the mob skip it, so the next try picks another.
            if (!await Items.CanReach(owner, item, flags, cancelToken))
            {
                if (cancelToken.IsCancellationRequested)
                    return (false, null);
                continue;
            }

            return (true, new Dictionary<string, object>
            {
                { Key, item },
                { CoordinatesKey, Items.TakeSpot(item) },
                { NumobBlackboard.TakeRange, Items.TakeRange(item) },
            });
        }

        return (false, null);
    }

    public override void Startup(NPCBlackboard blackboard)
    {
        base.Startup(blackboard);
        _bark.TryBark(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner), MobBarkKind.Fetch);
    }

    public override void PlanShutdown(NPCBlackboard blackboard)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (PlanFailed(blackboard)
            && blackboard.TryGetValue<EntityUid>(Key, out var item, EntManager)
            && !Items.IsCarried(owner, item))
            _needs.FetchFailed(owner);

        base.PlanShutdown(blackboard);
    }
}
