using Content.Server._WG.Underground;
using Content.Shared.Store;

namespace Content.Server._WG.BoardingTube;

/// <summary>Lists something only at the Filthy Grail's market, not in every uplink.</summary>
public sealed partial class WGHollowOnlyCondition : ListingCondition
{
    public override bool Condition(ListingConditionArgs args)
    {
        return args.EntityManager.HasComponent<WGHollowVendorComponent>(args.StoreEntity);
    }
}
