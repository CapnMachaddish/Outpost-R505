using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;
using Content.Server.Hands.Systems;
using Content.Shared.ActionBlocker;
using Content.Shared.Hands.Components;
using Content.Shared.Physics;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.Server._WG.Numob.HTN.PrimitiveTasks.Operators;

/// <summary>
/// Throws the held item to an ally unless a close wall or venting window is in the way. A blocked throw puts the item
/// away.
/// </summary>
[NumobRequires(typeof(MobAidComponent))]
public sealed partial class MobThrowAidOperator : MobOperator
{
    [Dependency] private IEntityManager _entManager = default!;
    [Dependency] private IGameTiming _timing = default!;
    private ActionBlockerSystem _actionBlocker = default!;
    private HandsSystem _hands = default!;
    private SharedContainerSystem _container = default!;
    private SharedPhysicsSystem _physics = default!;
    private SharedTransformSystem _transform = default!;
    private MobInventorySystem _inventory = default!;
    private MobItemUseSystem _items = default!;
    private MobAidSystem _aid = default!;
    private MobWindowCareSystem _windowCare = default!;

    /// <summary>Blackboard key of the item to throw.</summary>
    [DataField]
    public string Key = NumobBlackboard.Item;

    /// <summary>Blackboard key of the ally to throw the item to.</summary>
    [DataField]
    public string TargetKey = "ThrowAlly";

    /// <summary>
    /// A wall this close on the throw line stops the throw, so the item never lands at the mob's feet.
    /// </summary>
    [DataField]
    public float MinClear = 1f;

    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _actionBlocker = sysManager.GetEntitySystem<ActionBlockerSystem>();
        _container = sysManager.GetEntitySystem<SharedContainerSystem>();
        _hands = sysManager.GetEntitySystem<HandsSystem>();
        _physics = sysManager.GetEntitySystem<SharedPhysicsSystem>();
        _transform = sysManager.GetEntitySystem<SharedTransformSystem>();
        _inventory = sysManager.GetEntitySystem<MobInventorySystem>();
        _items = sysManager.GetEntitySystem<MobItemUseSystem>();
        _aid = sysManager.GetEntitySystem<MobAidSystem>();
        _windowCare = sysManager.GetEntitySystem<MobWindowCareSystem>();
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (!blackboard.TryGetValue<EntityUid>(Key, out var item, _entManager)
            || !_hands.IsHolding(owner, item, out var hand)
            || !_entManager.TryGetComponent<HandsComponent>(owner, out var hands))
            return HTNOperatorStatus.Failed;

        _hands.TrySetActiveHand(owner, hand.Name);
        if (_hands.GetActiveItem(owner) != item)
            return HTNOperatorStatus.Failed;

        if (!blackboard.TryGetValue<EntityUid>(TargetKey, out var ally, _entManager) || !_entManager.EntityExists(ally))
            return HTNOperatorStatus.Failed;

        var target = _transform.GetMapCoordinates(ally);
        if (target.MapId == MapId.Nullspace)
            return HTNOperatorStatus.Failed;

        var from = _transform.GetMapCoordinates(owner);
        if (WallClose(owner, from, target)
            || _windowCare.Cares(owner) && _windowCare.VentingWindowNearThrow(owner, from, target)
            || _container.IsEntityInContainer(owner)
            || !_actionBlocker.CanThrow(owner, item))
            return Hold(owner, item);

        if (_timing.CurTime < hands.NextThrowTime)
            return HTNOperatorStatus.Continuing;

        if (_hands.ThrowHeldItem(owner, _transform.ToCoordinates(target)))
        {
            _aid.Thrown(owner, ally);
            return HTNOperatorStatus.Finished;
        }

        _items.Reject(owner, item);
        return HTNOperatorStatus.Failed;
    }

    /// <summary>
    /// Puts the item away and skips it a while, so the branch doesn't pick the same blocked throw again.
    /// </summary>
    private HTNOperatorStatus Hold(EntityUid owner, EntityUid item)
    {
        _inventory.StowHeld(owner, item);
        _items.Reject(owner, item);
        return HTNOperatorStatus.Failed;
    }

    /// <summary>Whether a wall stands on the throw line within <see cref="MinClear"/> of the mob.</summary>
    private bool WallClose(EntityUid owner, MapCoordinates from, MapCoordinates target)
    {
        var offset = target.Position - from.Position;
        var length = offset.Length();
        if (target.MapId != from.MapId || length < 0.01f)
            return false;

        var ray = new CollisionRay(from.Position, offset / length, (int) CollisionGroup.ItemMask);
        foreach (var _ in _physics.IntersectRay(from.MapId, ray, MathF.Min(length, MinClear), owner, true))
        {
            return true;
        }

        return false;
    }
}
