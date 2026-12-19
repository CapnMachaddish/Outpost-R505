using Content.Shared._WG.ScratchTickets;

namespace Content.Server.Cargo.Systems;

public sealed partial class PricingSystem
{
    /// <summary>The share of its price a ticket keeps on the grid it was bought on, as for other things from a machine.</summary>
    private const double WgBoughtHereShare = 0.5;

    /// <summary>A stack's price on a grid. A pile of scratch tickets bought there sells for half, as a single one does.</summary>
    private double WgStackPrice(EntityUid uid, EntityUid grid)
    {
        var price = GetStackPrice(uid);
        return HasComp<WGScratchTicketComponent>(uid) && _vendingPurchase.WasPurchasedOnGrid(uid, grid)
            ? price * WgBoughtHereShare
            : price;
    }
}
