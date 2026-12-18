using System.Threading;
using System.Threading.Tasks;
using Content.Server.NPC;
using Content.Server.NPC.Pathfinding;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;

/// <summary>
/// Base of the operators that pick an item for the mob to fetch or use: puts it and its position on the blackboard,
/// and has the mob skip an item it never got hold of when the plan fails, not when a better plan cuts it off. An item
/// with no path to it is skipped with its whole supply point, so the next pick isn't its neighbour in the same locker.
/// </summary>
public abstract partial class MobFindItemBaseOperator : Errands.MobReservationOperator
{
    protected override string TargetKey => Key;

    protected override bool NeedsClaim(EntityUid owner, EntityUid target) =>
        !Items.IsCarried(owner, target) && Errands.Claimant(target) != owner;

    protected MobItemUseSystem Items { get; private set; } = default!;

    private PathfindingSystem _pathfinding = default!;

    /// <summary>Items picked per plan when the first has no path to it.</summary>
    [DataField]
    public int ReachTries = 2;

    /// <summary>Has the mob skip the item for a while when the plan fails without it carried.</summary>
    [DataField]
    public bool RejectUntaken = true;

    /// <summary>Blackboard key the found item goes in.</summary>
    [DataField]
    public string Key = NumobBlackboard.Item;

    /// <summary>Blackboard key the item's position goes in.</summary>
    [DataField]
    public string CoordinatesKey = NumobBlackboard.ItemCoordinates;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        Items = sysManager.GetEntitySystem<MobItemUseSystem>();
        _pathfinding = sysManager.GetEntitySystem<PathfindingSystem>();
    }

    /// <summary>Called when a plan with this find fails before the item was in hand, or no item was found.</summary>
    protected virtual void FetchFailed(EntityUid owner)
    {
    }

    /// <summary>Picks the item, or false when there is none.</summary>
    protected abstract bool TryFind(EntityUid owner, out EntityUid item);

    protected override async Task<(bool Valid, Dictionary<string, object>? Effects)> PlanMob(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        var flags = _pathfinding.GetFlags(blackboard);
        for (var i = 0; i < ReachTries; i++)
        {
            if (!TryFind(owner, out var item) || NeedsClaim(owner, item) && Errands.ClaimedByOther(owner, item))
                return (false, null);

            // No way to it: CanReach has the mob skip it and its supply point, so the next try picks elsewhere.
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

    public override void PlanShutdown(NPCBlackboard blackboard)
    {
        base.PlanShutdown(blackboard);

        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        // An item that is gone was used up, which is no failed fetch.
        if (RejectUntaken
            && PlanFailed(blackboard)
            && blackboard.TryGetValue<EntityUid>(Key, out var item, EntManager)
            && !EntManager.Deleted(item) && !EntManager.IsQueuedForDeletion(item)
            && !Items.IsCarried(owner, item))
        {
            Items.Reject(owner, item);
            // A walk that failed fails for its neighbours in the same locker or crate too.
            if (Items.TryGetSupplyPoint(item, out var point))
                Items.Reject(owner, point);
            FetchFailed(owner);
        }
    }
}
