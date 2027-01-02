using Content.Server._WG.Shards;
using Content.Server._WG.Shards.Gates;
using Content.Server._WG.Wolfden.Homes;
using Content.Shared.Clothing.EntitySystems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.Server._WG.Wolfden;

/// <summary>
/// One of a pair that was one thing once. Whoever has it on them finds their way through any gate to whoever has the
/// other.
/// </summary>
[RegisterComponent, Access(typeof(WGDenSystem))]
public sealed partial class WGDenTwinComponent : Component
{
    /// <summary>What both halves share. Empty while it is whole.</summary>
    [DataField]
    public Guid? Pair;
}

/// <summary>Where gates lead on this server: the iron one to the hub, and any other to one's twin.</summary>
public sealed partial class WGDenSystem
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MetaDataSystem _metaData = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    private void InitializeGates()
    {
        SubscribeLocalEvent<WGGateLeadsEvent>(OnGateLeads);
        SubscribeLocalEvent<WGDenTwinComponent, UseInHandEvent>(OnTwinUsed, before: new[] { typeof(ClothingSystem) });
    }

    private void OnGateLeads(ref WGGateLeadsEvent args)
    {
        if (args.To != null)
            return;

        if (args.Marked)
        {
            if (HubMap is { } map && ArrivalIn(map) is { } place)
                (args.To, args.Where) = (_hub, place);
            return;
        }

        if (Twin(args.Who) is { } pair && Holder(pair, args.From, args.Who) is { } there)
            args.To = there;
    }

    /// <summary>The twin that leads somebody: one in hand, or else one on them.</summary>
    private Guid? Twin(EntityUid who)
    {
        foreach (var item in HasOnThem(who))
        {
            if (CompOrNull<WGDenTwinComponent>(item)?.Pair is { } pair)
                return pair;
        }

        return null;
    }

    /// <summary>What somebody holds, and then what they wear.</summary>
    private List<EntityUid> HasOnThem(EntityUid who)
    {
        var items = new List<EntityUid>(_hands.EnumerateHeld(who));
        var worn = _inventory.GetSlotEnumerator(who);
        while (worn.NextItem(out var item))
        {
            items.Add(item);
        }

        return items;
    }

    /// <summary>
    /// The zone in which somebody has the other half of a pair in hand or on them. It has to be one that takes strangers in, and not the one
    /// that is being left.
    /// </summary>
    private WGShard? Holder(Guid pair, WGShard from, EntityUid who)
    {
        var query = EntityQueryEnumerator<WGDenTwinComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var twin, out var xform))
        {
            if (twin.Pair == pair
                && xform.MapUid is { } map
                && _shards.TryGetShard(map, out var there)
                && there != from
                && (_proto.Index(there.Kind).Meet || TryComp<ActorComponent>(who, out var actor) && EntityManager.System<WGDenHomeSystem>().MayEnter(there, actor.PlayerSession.UserId))
                && HasComp<ActorComponent>(xform.ParentUid)
                && HasOnThem(xform.ParentUid).Contains(uid))
                return there;
        }

        return null;
    }

    /// <summary>Two pull at it, and it comes apart. A half is put on when it is used, like anything to wear.</summary>
    private void OnTwinUsed(Entity<WGDenTwinComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled || ent.Comp.Pair != null)
            return;

        args.Handled = true;
        ent.Comp.Pair = Guid.NewGuid();
        _metaData.SetEntityName(ent, Loc.GetString("wg-den-twin-half"));
        var other = SpawnNextToOrDrop(Prototype(ent)?.ID, ent);
        Comp<WGDenTwinComponent>(other).Pair = ent.Comp.Pair;
        _metaData.SetEntityName(other, Loc.GetString("wg-den-twin-half"));
        _hands.TryPickupAnyHand(args.User, other);
        _popup.PopupEntity(Loc.GetString("wg-den-twin-split"), args.User, args.User);
    }
}