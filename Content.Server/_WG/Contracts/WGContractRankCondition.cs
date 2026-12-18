using Content.Server._WG.ShipTiers;
using Content.Shared._WG.Contracts;
using Content.Shared.Store;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Contracts;

/// <summary>Lists stock only to those whose standing with a contractor has reached a rank's points.</summary>
public sealed partial class WGContractRankCondition : ListingCondition
{
    [DataField(required: true)]
    public ProtoId<WGContractorPrototype> Contractor;

    /// <summary>The standing needed, as the rank it opens at holds from.</summary>
    [DataField(required: true)]
    public int From;

    public override bool Condition(ListingConditionArgs args)
    {
        var contracts = args.EntityManager.System<WGContractSystem>();
        return contracts.HolderOf(WGListingBuyer.Body(args)) is { } holder && contracts.Standing(holder, Contractor) >= From;
    }
}
