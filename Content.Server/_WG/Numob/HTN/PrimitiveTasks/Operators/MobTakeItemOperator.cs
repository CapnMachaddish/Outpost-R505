using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;
using Content.Shared.Hands.Components;
using Content.Shared.Item;
using Content.Shared.Wieldable.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;

/// <summary>Pick up an item or take it from storage.</summary>
[NumobRequires]
public sealed partial class MobTakeItemOperator : MobOperator
{
    [Dependency] private IEntityManager _entManager = default!;
    private MobErrandSystem _errands = default!;
    private SharedHandsSystem _hands = default!;
    private MobInventorySystem _inventory = default!;
    private MobItemUseSystem _items = default!;
    private SharedInteractionSystem _interaction = default!;

    /// <summary>Blackboard key of the item to take.</summary>
    [DataField]
    public string Key = NumobBlackboard.Item;

    /// <summary>How close, in tiles, the mob has to stand to an item it doesn't carry.</summary>
    [DataField]
    public float Reach = SharedInteractionSystem.InteractionRange;

    /// <summary>Frees a hand first and takes a carried item out of the mob's own bags.</summary>
    [DataField]
    public bool Unstow = true;

    /// <summary>Makes the item's hand the active one, and finishes only once it is.</summary>
    [DataField]
    public bool SetActive = true;

    /// <summary>
    /// Above zero, an item that can't be taken is left alone by every mob for this long. At zero only this mob skips
    /// it, for its <see cref="MobItemUseComponent.RejectTime"/>.
    /// </summary>
    [DataField]
    public TimeSpan RejectAll;

    /// <summary>Seconds the mob waits for its hands to come free for an item that needs both.</summary>
    [DataField]
    public float HandsWait = 1f;

    /// <summary>Blackboard key of the time waited so far.</summary>
    [DataField]
    public string WaitKey = "TakeWait";

    public override void TaskShutdown(NPCBlackboard blackboard, HTNOperatorStatus status)
    {
        base.TaskShutdown(blackboard, status);
        blackboard.Remove<float>(WaitKey);
    }

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _errands = sysManager.GetEntitySystem<MobErrandSystem>();
        _hands = sysManager.GetEntitySystem<SharedHandsSystem>();
        _inventory = sysManager.GetEntitySystem<MobInventorySystem>();
        _items = sysManager.GetEntitySystem<MobItemUseSystem>();
        _interaction = sysManager.GetEntitySystem<SharedInteractionSystem>();
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!blackboard.TryGetValue<EntityUid>(Key, out var item, _entManager) || _entManager.Deleted(item))
            return HTNOperatorStatus.Failed;

        if (!_hands.IsHolding(owner, item, out var hand))
        {
            var carried = _items.IsCarried(owner, item);

            // Planned earlier: since then another mob may have claimed it or picked it up, or it may lie out of reach.
            if (!carried && !_errands.Free(owner, item))
                return HTNOperatorStatus.Failed;

            var stored = _items.TryGetSupplyPoint(item, out var point);
            // An item in a fallen ally's kit is taken from the ally, the way one in a supply point is.
            if (!stored && _items.TryGetFallen(item, out point))
                stored = true;
            // So is one in a bag or toolbox lying about.
            if (!stored && _items.TryGetLooseStorage(item, out point))
                stored = true;

            if (!_items.IsFree(owner, item)
                || !carried && !_interaction.InRangeUnobstructed(owner, stored ? point : item, Reach)
                || stored && !_items.OpenFor(owner, item))
                return Reject(owner, item);

            // An item that needs both hands: the gun goes away first, and the hand it held frees a tick later.
            if (Unstow && _entManager.TryGetComponent<MultiHandedItemComponent>(item, out var multi))
            {
                if (!_entManager.TryGetComponent<HandsComponent>(owner, out var hands)
                    || hands.Count < multi.HandsNeeded)
                {
                    return Reject(owner, item);
                }

                // Make room for the held equipment before freeing both hands.
                if (carried || stored)
                    _inventory.Unstow(item);

                if (!_inventory.PutGunAway(owner))
                    return Reject(owner, item);

                if (hands.CountFreeHands() < multi.HandsNeeded)
                {
                    var waited = blackboard.GetValueOrDefault<float>(WaitKey, _entManager) + frameTime;
                    blackboard.SetValue(WaitKey, waited);
                    if (waited < HandsWait)
                        return HTNOperatorStatus.Continuing;

                    return Reject(owner, item);
                }
            }
            else if (Unstow)
            {
                _inventory.FreeHand(owner);
                var one = _items.TakeOneOf(owner, item);
                if (one != item)
                {
                    item = one;
                    blackboard.SetValue(Key, item);
                }
                else if (carried || stored)
                {
                    _inventory.Unstow(item);
                }
            }

            if (!_hands.TryPickupAnyHand(owner, item) || !_hands.IsHolding(owner, item, out hand))
                return Reject(owner, item);
        }

        _items.ClearSeek(owner, item);
        if (!SetActive)
            return HTNOperatorStatus.Finished;

        _hands.TrySetActiveHand(owner, hand.Name);
        if (_entManager.HasComponent<WieldableComponent>(item))
            _inventory.Ready(owner, item);

        return _hands.GetActiveItem(owner) == item ? HTNOperatorStatus.Finished : HTNOperatorStatus.Failed;
    }

    private HTNOperatorStatus Reject(EntityUid owner, EntityUid item)
    {
        _inventory.TakeGunBack(owner);
        if (RejectAll > TimeSpan.Zero)
            _errands.Reject(item, RejectAll);
        else
            _items.Reject(owner, item);

        return HTNOperatorStatus.Failed;
    }
}
