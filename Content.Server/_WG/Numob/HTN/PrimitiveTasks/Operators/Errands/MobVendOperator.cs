using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.VendingMachines;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.VendingMachines;
using Robust.Shared.Containers;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators.Errands;

/// <summary>Order an item and pick it up after it drops.</summary>
[NumobRequires]
public sealed partial class MobVendOperator : MobOperator
{
    private const string StartedKey = "MobVendStarted";
    private const string BeforeKey = "MobVendBefore";

    [Dependency] private IEntityManager _entManager = default!;
    [Dependency] private IGameTiming _timing = default!;
    private SharedContainerSystem _containers = default!;
    private SharedHandsSystem _hands = default!;
    private SharedInteractionSystem _interaction = default!;
    private EntityLookupSystem _lookup = default!;
    private MobVendorSystem _vendors = default!;
    private MobErrandSystem _errands = default!;
    private VendingMachineSystem _vending = default!;

    private readonly HashSet<EntityUid> _near = new();

    /// <summary>Blackboard key of the machine.</summary>
    [DataField]
    public string TargetKey = NumobBlackboard.Vendor;

    /// <summary>Blackboard key of the prototype to buy.</summary>
    [DataField]
    public string ItemKey = NumobBlackboard.VendItem;

    /// <summary>Blackboard key the bought thing goes in, once the mob holds it.</summary>
    [DataField, NumobKey(true)]
    public string Key = NumobBlackboard.Item;

    /// <summary>How close, in tiles, the mob has to stand.</summary>
    [DataField]
    public float Reach = 1.5f;

    /// <summary>How long the machine takes to drop the item.</summary>
    [DataField]
    public TimeSpan Wait = TimeSpan.FromSeconds(2);

    /// <summary>How long after that the mob keeps looking for what dropped before it gives up.</summary>
    [DataField]
    public TimeSpan Timeout = TimeSpan.FromSeconds(8);

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _containers = sysManager.GetEntitySystem<SharedContainerSystem>();
        _hands = sysManager.GetEntitySystem<SharedHandsSystem>();
        _interaction = sysManager.GetEntitySystem<SharedInteractionSystem>();
        _lookup = sysManager.GetEntitySystem<EntityLookupSystem>();
        _vendors = sysManager.GetEntitySystem<MobVendorSystem>();
        _errands = sysManager.GetEntitySystem<MobErrandSystem>();
        _vending = sysManager.GetEntitySystem<VendingMachineSystem>();
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!blackboard.TryGetValue<EntityUid>(TargetKey, out var machine, _entManager) || _entManager.Deleted(machine)
            || !blackboard.TryGetValue<string>(ItemKey, out var item, _entManager))
            return HTNOperatorStatus.Failed;

        var now = _timing.CurTime;
        if (!blackboard.TryGetValue<TimeSpan>(StartedKey, out var started, _entManager))
        {
            if (!_vendors.CanShop(owner)
                || !_entManager.TryGetComponent<VendingMachineComponent>(machine, out var vendor)
                || !_vendors.CanOrder(owner, machine, vendor)
                || !_interaction.InRangeUnobstructed(owner, machine, Reach)
                || _vendors.Product(owner, item) == null)
                return HTNOperatorStatus.Failed;

            // AuthorizedVend returns void. Only a new ejection of this item counts as an order.
            _vending.AuthorizedVend(machine, owner, InventoryType.Regular, item, vendor);
            if (!vendor.Ejecting || vendor.NextItemToEject != item)
            {
                _errands.Reject(owner, machine, TimeSpan.FromMinutes(1));
                return HTNOperatorStatus.Failed;
            }

            // What already lies there, so another's purchase or litter of the same kind isn't taken for this one.
            var before = new HashSet<EntityUid>();
            Gather(machine);
            foreach (var near in _near)
            {
                if (IsLoose(near, item))
                    before.Add(near);
            }

            blackboard.SetValue(StartedKey, now);
            blackboard.SetValue(BeforeKey, before);
            return HTNOperatorStatus.Continuing;
        }

        if (now < started + Wait)
            return HTNOperatorStatus.Continuing;

        if (blackboard.TryGetValue<HashSet<EntityUid>>(BeforeKey, out var lying, _entManager)
            && Dropped(machine, item, lying) is { } bought
            && _interaction.InRangeUnobstructed(owner, bought, Reach)
            && _hands.TryPickupAnyHand(owner, bought))
        {
            blackboard.SetValue(Key, bought);
            return HTNOperatorStatus.Finished;
        }

        return now > started + Wait + Timeout ? HTNOperatorStatus.Failed : HTNOperatorStatus.Continuing;
    }

    /// <summary>What the machine dropped: a loose thing of that prototype beside it that wasn't there before.</summary>
    private EntityUid? Dropped(EntityUid machine, string proto, HashSet<EntityUid> before)
    {
        Gather(machine);
        foreach (var near in _near)
        {
            if (!before.Contains(near) && IsLoose(near, proto))
                return near;
        }

        return null;
    }

    /// <summary>Fills the reused set with what lies beside the machine.</summary>
    private void Gather(EntityUid machine)
    {
        _near.Clear();
        _lookup.GetEntitiesInRange(machine, 2f, _near, MobFindOperator.FlagsFor(MobFindPlacement.Loose));
    }

    /// <summary>Whether the thing is a loose one of the prototype.</summary>
    private bool IsLoose(EntityUid uid, string proto)
    {
        return _entManager.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID == proto
            && !_entManager.GetComponent<TransformComponent>(uid).Anchored
            && !_containers.IsEntityInContainer(uid);
    }

    public override void TaskShutdown(NPCBlackboard blackboard, HTNOperatorStatus status)
    {
        base.TaskShutdown(blackboard, status);
        if (status != HTNOperatorStatus.Finished && blackboard.ContainsKey(StartedKey))
            _errands.HoldRetry(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner), typeof(MobVendOperator), TimeSpan.FromMinutes(2));

        blackboard.Remove<TimeSpan>(StartedKey);
        blackboard.Remove<HashSet<EntityUid>>(BeforeKey);
    }
}
