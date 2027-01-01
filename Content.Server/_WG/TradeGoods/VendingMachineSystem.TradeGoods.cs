using Content.Server._WG.TradeGoods.Systems;
using Content.Shared._WG.TradeGoods;
using Robust.Shared.Prototypes;

namespace Content.Server.VendingMachines;

public sealed partial class VendingMachineSystem
{
    [Dependency] private WGTradeMarketSystem _wgMarket = default!;

    /// <summary>The live price a trade vendor charges for a trade good, or the machine's own price for anything else.</summary>
    private int WgTradeBuyPrice(EntityUid vendor, EntityPrototype proto, int price)
    {
        return _wgMarket.BuyPrice(vendor, proto, price);
    }

    /// <summary>Whether a trade vendor turns a buyer away for having taken their share of a capped good, telling them so.</summary>
    private bool WgTradeBuyerCapped(EntityUid vendor, EntityUid buyer, string itemId)
    {
        return HasComp<WGTradeVendorComponent>(vendor) && _wgMarket.BuyerCapRefuses(vendor, buyer, itemId);
    }

    /// <summary>Counts a vended crate of a capped good against its buyer.</summary>
    private void WgTradeRecordBuy(EntityUid vendor, EntityUid buyer, string itemId)
    {
        if (HasComp<WGTradeVendorComponent>(vendor) && Transform(vendor).GridUid is { } grid)
            _wgMarket.RecordBuy(buyer, grid, itemId, 1);
    }
}
