using Content.Server._WG.Contracts;
using Content.Server._WG.ShipTiers;
using Content.Shared.Store;

namespace Content.Server._WG.Underground;

/// <summary>Checks the actual shopper at listing time and again when the window takes payment.</summary>
public sealed partial class WGHollowStandingCondition : ListingCondition
{
    /// <summary>Minimum standing with Rook.</summary>
    [DataField(required: true)]
    public int Points;

    /// <summary>Only equipment costing 25 TC or more rotates.</summary>
    [DataField]
    public bool Rotates;

    public override bool Condition(ListingConditionArgs args)
    {
        var jobs = args.EntityManager.System<WGContractSystem>();
        return (!Rotates || jobs.InStock(args.Listing.ID)) && jobs.RookCustomer(WGListingBuyer.Body(args), Points);
    }
}
