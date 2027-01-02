using System.Linq;
using Content.Server._WG.Traders;
using Content.Shared._WG.Traders;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Wolfden;

/// <summary>What is on a shelf: the thing, how many are left and what one costs.</summary>
public readonly record struct WGDenGoods(string Item, string Name, int Left, int Price);

/// <summary>The hub's own shops, for staff: what is on the shelves, and what the keepers still buy.</summary>
public sealed partial class WGDenShopSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private TraderBuyerSystem _buyers = default!;
    [Dependency] private TraderShopSystem _shops = default!;
    [Dependency] private WGDenSystem _den = default!;

    /// <summary>The shopkeepers in the hub, always in the same order.</summary>
    public List<Entity<TraderShopComponent>> Keepers()
    {
        var keepers = new List<Entity<TraderShopComponent>>();
        var query = EntityQueryEnumerator<TraderShelfComponent, TraderShopComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var shop, out var xform))
        {
            if (_den.HubMap is { } hub && xform.MapUid == hub)
                keepers.Add((uid, shop));
        }

        return keepers.OrderBy(keeper => keeper.Owner.Id).ToList();
    }

    /// <summary>The shopkeeper something is, if it is one in the hub.</summary>
    public Entity<TraderShopComponent>? Keeper(EntityUid uid)
    {
        return Keepers().Where(keeper => keeper.Owner == uid).Select(keeper => (Entity<TraderShopComponent>?) keeper).FirstOrDefault();
    }

    /// <summary>Two of them may have the same name, so each has its number with it.</summary>
    public string NameOf(EntityUid keeper) => $"{Name(keeper)} ({GetNetEntity(keeper)})";

    public List<WGDenGoods> Goods(Entity<TraderShopComponent> keeper)
    {
        var stock = _shops.GetStock(keeper);
        var left = keeper.Comp.Limited;
        return stock.ConvertAll(entry => new WGDenGoods(entry.Item, _proto.TryIndex<EntityPrototype>(entry.Item, out var proto) ? proto.Name : entry.Item,
            left?.GetValueOrDefault(entry.Item) ?? 0, entry.Price));
    }

    /// <summary>Whether a shopkeeper buys anything.</summary>
    public bool Buys(EntityUid keeper) => HasComp<TraderBuyerComponent>(keeper);

    /// <summary>What a shopkeeper still buys, in words.</summary>
    public string Wants(EntityUid keeper)
    {
        return TryComp<TraderBuyerComponent>(keeper, out var buyer)
            ? string.Join(", ", _buyers.Needs((keeper, buyer)).Select(need => Loc.GetString("wg-den-board-want", ("name", Loc.GetString(need.Want.Name)), ("more", $"{need.More}"))))
            : "";
    }

    public void Fill(Entity<TraderShopComponent> keeper) => _shops.FillShelves(keeper);

    /// <summary>Has a shopkeeper buy as much as on the first day. False if they buy nothing.</summary>
    public bool BuyAgain(EntityUid keeper)
    {
        if (!TryComp<TraderBuyerComponent>(keeper, out var buyer))
            return false;

        _buyers.UseAll((keeper, buyer));
        return true;
    }
}
