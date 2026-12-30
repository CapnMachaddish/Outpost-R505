using System.Linq;
using Content.Server._WG.Contracts;
using Content.Shared.Examine;
using Content.Shared.Store;
using Content.Shared.Store.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Underground;

/// <summary>Tells whoever examines the night window when the stock that is out comes back.</summary>
public sealed partial class WGHollowVendorSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private WGContractSystem _contracts = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGHollowVendorComponent, ExaminedEvent>(OnExamined);
    }

    private void OnExamined(Entity<WGHollowVendorComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || !TryComp<StoreComponent>(ent, out var store))
            return;

        var missing = store.FullListingsCatalog
            .Where(listing => listing.Conditions?.Any(condition => condition is WGHollowStandingCondition { Rotates: true }) == true
                && !_contracts.InStock(listing.ID))
            .ToList();
        if (missing.Count == 0)
            return;

        var time = _contracts.UntilRestock().ToString(@"mm\:ss");
        args.PushMarkup(missing.Count == 1
            ? Loc.GetString("wg-hollow-restock-one",
                ("item", ListingLocalisationHelpers.GetLocalisedNameOrEntityName(missing[0], _prototype)), ("time", time))
            : Loc.GetString("wg-hollow-restock", ("count", missing.Count), ("time", time)));
    }
}
