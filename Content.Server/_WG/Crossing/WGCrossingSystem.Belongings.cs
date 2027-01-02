using System.Linq;
using Content.Server.Carrying;
using Content.Server._WG.Shards;
using Content.Shared._WG.SafetyDepositBox;
using Content.Shared._WG.SafetyDepositBox.Components;
using Content.Shared.Cargo.Components;
using Content.Shared.Cuffs.Components;
using Content.Shared.Ghost;
using Content.Shared.Inventory;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Storage;
using Content.Shared.Whitelist;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Crossing;

// Who may leave, and what stays behind.
public sealed partial class WGCrossingSystem
{
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private SafetyDepositAllowListSystem _boxes = default!;
    [Dependency] private SharedContainerSystem _containers = default!;

    /// <summary>Its rules say what goes to Wolfden. All sizes have the same.</summary>
    private static readonly EntProtoId Box = "SafetyDepositBoxLarge";

    /// <summary>Why somebody can't leave now, or null if they can.</summary>
    public LocId? WhyNot(EntityUid who)
    {
        if (!Open)
            return "wg-crossing-no-closed";
        if (!TryComp<ActorComponent>(who, out var actor) || HasComp<GhostComponent>(who) || _leaving.Contains(actor.PlayerSession.UserId))
            return "wg-crossing-no-busy";

        // Somebody who only visits a body would take it from whoever it belongs to.
        if (!_minds.TryGetMind(actor.PlayerSession.UserId, out _, out var mind) || mind.OwnedEntity != who)
            return "wg-crossing-no-body";
        if (!_mobs.IsAlive(who))
            return "wg-crossing-no-alive";
        if (HasComp<BeingCarriedComponent>(who) || TryComp<CuffableComponent>(who, out var cuffs) && !cuffs.CanStillInteract)
            return "wg-crossing-no-bound";

        if (HasComp<CarryingComponent>(who) || HasRider(who))
            return "wg-crossing-no-carrying";

        var xform = Transform(who);
        if (xform.MapUid is not { } map || _containers.IsEntityInContainer(who) || _shards.Carrier(who, map) != who)
            return "wg-crossing-no-foot";

        // While a zone is saved nobody gets out of it.
        return _shards.TryGetShard(map, out var shard) && !_shards.IsOpen(shard) ? "wg-crossing-no-busy" : (LocId?) null;
    }

    /// <summary>Whether anybody is on them, such as on their shoulders. They would be packed along.</summary>
    private bool HasRider(EntityUid who)
    {
        var children = Transform(who).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (HasComp<MobStateComponent>(child) && !_containers.IsEntityInContainer(child))
                return true;
        }

        return false;
    }

    /// <summary>Whether there is still a player in or on them besides themselves, wherever that is.</summary>
    private bool HasOthers(EntityUid who)
    {
        var children = Transform(who).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (HasComp<ActorComponent>(child) || TryComp<MindContainerComponent>(child, out var mind) && mind.HasMind || HasOthers(child))
                return true;
        }

        return false;
    }

    /// <summary>
    /// What somebody wears or carries that can't come along, however deep. Cash never does, nor another player, but the bag they are in does.
    /// From the main server, nothing does that a deposit box refuses.
    /// </summary>
    public List<EntityUid> StaysBehind(EntityUid who)
    {
        var stays = new List<EntityUid>();
        EntityUid? box = _side.IsSide ? null : Spawn(Box, MapCoordinates.Nullspace);
        try
        {
            foreach (var item in _inventory.GetHandOrInventoryEntities(who).ToList())
            {
                if (HasComp<VirtualItemComponent>(item))
                    continue;

                var refused = new List<EntityUid>();
                if (box != null && TryComp<StorageComponent>(box, out var storage) && TryComp<SafetyDepositAllowListComponent>(box, out var list))
                {
                    if (_whitelist.IsBlacklistPass(storage.Blacklist, item) || !_boxes.Accepts((box.Value, list), item))
                        refused.Add(item);
                    else
                        _boxes.FindRefusedInside((box.Value, storage, list), item, refused);
                }

                Sift(item, refused, stays);
            }
        }
        finally
        {
            if (box != null)
                Del(box.Value);
        }

        return stays;
    }

    private void Sift(EntityUid item, List<EntityUid> refused, List<EntityUid> stays)
    {
        if (refused.Contains(item) || HasComp<CashComponent>(item) || TryComp<MindContainerComponent>(item, out var mind) && mind.HasMind)
        {
            stays.Add(item);
            return;
        }

        if (!TryComp<ContainerManagerComponent>(item, out var manager))
            return;

        foreach (var inside in _containers.GetAllContainers(item, manager).SelectMany(container => container.ContainedEntities).ToList())
        {
            Sift(inside, refused, stays);
        }
    }

    /// <summary>Puts that on the ground. False if some of it can't be taken off them.</summary>
    private bool PutDown(EntityUid who, List<EntityUid> things)
    {
        var at = Transform(who).Coordinates;
        foreach (var thing in things)
        {
            if (_containers.TryGetContainingContainer(thing, out var holder) && !_containers.Remove(thing, holder, force: true, destination: at))
                return false;
        }

        return true;
    }
}
