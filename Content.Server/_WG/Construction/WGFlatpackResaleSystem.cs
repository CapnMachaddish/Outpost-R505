using Content.Server._NF.Cargo.Components;
using Content.Server._NF.Trade;
using Content.Server._WG.CargoSales;
using Content.Server._WG.Drydock;
using Content.Server.Cargo.Systems;
using Content.Server.Station.Systems;
using Content.Shared._Mono.VendingMachine;
using Content.Shared._WG.Construction;
using Content.Shared.Construction.Components;
using Robust.Shared.Configuration;

namespace Content.Server._WG.Construction;

/// <summary>
/// A flatpack bought from a vending machine, a trader or a bulk cargo order sells for a share of what was paid for it
/// (#416), so buying one to sell it back always loses money. A sale console's market bonus doesn't raise that share.
/// Every other flatpack, such as one found or made with a flatpacker, keeps its normal price. Salvaged hardware keeps
/// the drydock's own resale share.
/// </summary>
public sealed partial class WGFlatpackResaleSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private StationSystem _station = default!;
    [Dependency] private PricingSystem _pricing = default!;

    public override void Initialize()
    {
        base.Initialize();
        // On the purchase mark, as FlatpackComponent's price belongs to FlatpackPrices; ahead of it, so a bought turret
        // flatpack resells for its share of what was paid, not the turret's price.
        SubscribeLocalEvent<VendingMachinePurchaseComponent, PriceCalculationEvent>(OnPrice,
            before: new[] { typeof(FlatpackPrices.WGFlatpackPriceSystem) });
        SubscribeLocalEvent<WGPalletSaleEvent>(OnSale);
        SubscribeLocalEvent<WGPalletAppraisalEvent>(OnAppraisal);
    }

    private void OnPrice(Entity<VendingMachinePurchaseComponent> ent, ref PriceCalculationEvent args)
    {
        // The share is what it resells for; an undiscounted price (repairs, value caps) is the flatpack's own.
        if (args.Handled
            || _pricing.WgIgnoringBargains
            || PaidShare(ent) is not { } price)
            return;

        args.Price = price;
        args.Handled = true;
    }

    private void OnSale(ref WGPalletSaleEvent args)
    {
        args.Cut += MarketBonus(args.Goods, args.Console, args.Modifier);
    }

    private void OnAppraisal(ref WGPalletAppraisalEvent args)
    {
        args.Cut += MarketBonus(args.Goods, args.Console, args.Modifier);
    }

    /// <summary>What a console's market rate above 1 would add to the bought flatpacks among the goods.</summary>
    public double MarketBonus(HashSet<EntityUid> goods, EntityUid console, double modifier)
    {
        // Mirrors GetPalletGoods: a wildcard trade station pays ordinary goods at 1.
        if (modifier <= 1
            || console.IsValid() && _station.GetOwningStation(console) is { } station && HasComp<TradeCrateWildcardDestinationComponent>(station))
            return 0;

        var bonus = 0.0;
        foreach (var uid in goods)
        {
            if (!HasComp<IgnoreMarketModifierComponent>(uid)
                && PaidShare(uid) is { } price)
                bonus += price * (modifier - 1);
        }

        return bonus;
    }

    /// <summary>
    /// What this system prices a flatpack at, or null for one it leaves alone. The share comes from what was paid, so a
    /// bargain the flatpack was bought at is already counted and PricingSystem doesn't take it off again.
    /// </summary>
    public double? PaidShare(EntityUid uid)
    {
        if (!HasComp<FlatpackComponent>(uid) || HasComp<WGSalvagedHardwareComponent>(uid))
            return null;

        return ResalePrice(uid);
    }

    /// <summary>What a bought flatpack resells for, or null for one nobody bought, which keeps its normal price.</summary>
    public double? ResalePrice(EntityUid flatpack)
    {
        var share = _cfg.GetCVar(WGConstructionCVars.FlatpackResaleShare);
        if (share <= 0f || !TryComp<VendingMachinePurchaseComponent>(flatpack, out var purchase))
            return null;

        return Math.Max(0, purchase.OriginalPurchasePrice * share);
    }
}
