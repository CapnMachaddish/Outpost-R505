using System.Linq;
using Content.Server._WG.BulkCargo;
using Content.Server._WG.TradeGoods.Components;
using Content.Server.Cargo.Systems;
using Content.Shared._Crescent.Dispenser;
using Content.Shared._Mono.VendingMachine;
using Content.Shared._NF.Bank.Components;
using Content.Shared._WG.TradeGoods;
using Content.Shared.VendingMachines;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._WG.TradeGoods.Systems;

/// <summary>A trade vendor's live price for one good: its base price, what it charges now and the reason players see.</summary>
public readonly record struct WGTradeBuyQuote(int Base, int Amount, float Factor, LocId Reason);

/// <summary>
/// Buy prices at station trade vendors. A vendor sells from its station's ledger and prices by how full the shelf is, a
/// few minutes behind the stock; station conditions add modifiers through <see cref="WGTradeBuyQuoteEvent"/>. A vendor
/// never charges less than its base price, so the sell floors still cover a bought crate.
/// </summary>
public sealed partial class WGTradeMarketSystem
{
    [Dependency] private PricingSystem _pricing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private WGTradeRushSystem _rush = default!;

    private static readonly TimeSpan VendorInterval = TimeSpan.FromSeconds(5);

    private TimeSpan _nextVendorRefresh;

    /// <summary>The best price any open chute table lists per good, worked out once per tick.</summary>
    private readonly Dictionary<string, int> _openBest = new();

    private GameTick _openBestTick;

    private void InitializeBuy()
    {
        SubscribeLocalEvent<VendingMachinePurchaseComponent, ComponentStartup>(OnPurchased);
    }

    /// <summary>A random wait before a purchase or sale moves a console's material prices.</summary>
    public TimeSpan PriceDelay(EntityUid? grid)
    {
        var profile = Profile(grid);
        return _random.Next(profile.PriceDelayMin, profile.PriceDelayMax);
    }

    /// <summary>What a vendor charges for a good before the market moves it, as the vending machine works it out.</summary>
    public int? VendorBasePrice(EntityUid vendor, EntityPrototype proto)
    {
        var vend = _pricing.GetEstimatedVendPrice(proto);
        if (vend > 0.0)
            return (int) vend;

        var price = _pricing.GetEstimatedPrice(proto);
        if (price == 0)
            price = 20;

        if (TryComp<MarketModifierComponent>(vendor, out var modifier))
            price *= modifier.Mod;

        return price > 0 ? (int) price : null;
    }

    /// <summary>What a trade vendor charges for a trade good now, or null if it isn't a trade vendor or good.</summary>
    public WGTradeBuyQuote? BuyQuote(EntityUid vendor, string good)
    {
        if (!HasComp<WGTradeVendorComponent>(vendor)
            || Transform(vendor).GridUid is not { } grid
            || !_proto.TryIndex<EntityPrototype>(good, out var proto)
            || !proto.HasComp<WGTradeOriginComponent>(_factory)
            || VendorBasePrice(vendor, proto) is not { } basePrice)
            return null;

        var factor = BuyFactor(grid, good, out var reason);
        return new WGTradeBuyQuote(basePrice, (int) MathF.Round(basePrice * factor), factor, reason);
    }

    /// <summary>The share of base a station's vendors charge for a good now, or with its shelf at a given level, never below 1.</summary>
    private float BuyFactor(EntityUid grid, string good, out LocId reason, float? level = null)
    {
        var profile = Profile(grid);

        // Contraband has a fixed street price: buying it never makes it dearer.
        if (profile.ContrabandGoods.Contains(good))
        {
            reason = "wg-trade-reason-steady";
            return 1f;
        }

        var stock = MathF.Max(1f, LevelFactor(profile, level ?? PricedLevel(grid, good)));
        var raise = BuyRaise(grid, good, out var raiseReason);

        reason = raiseReason ?? (stock >= 1f + SteadyBand ? "wg-trade-reason-scarce" : "wg-trade-reason-steady");
        return MathF.Min(stock * Math.Min(raise, profile.ModifierCap), profile.PriceCap);
    }

    /// <summary>
    /// What a vending machine charges for an item: the live price for a trade good at a trade vendor, scaling the price
    /// the machine worked out, or that price unchanged.
    /// </summary>
    public int BuyPrice(EntityUid vendor, EntityPrototype proto, int price)
    {
        if (price <= 0
            || !HasComp<WGTradeVendorComponent>(vendor)
            || Transform(vendor).GridUid is not { } grid
            || !proto.HasComp<WGTradeOriginComponent>(_factory))
            return price;

        return (int) MathF.Round(price * BuyFactor(grid, proto.ID, out _));
    }

    /// <summary>A trade good bought from a vendor comes off its station's shelf now and reaches its price later; contraband does neither.</summary>
    private void OnPurchased(Entity<VendingMachinePurchaseComponent> ent, ref ComponentStartup args)
    {
        // A bulk order took its crates off the shelf when it was paid for; the delivered crate only records the sale.
        if (HasComp<WGBulkPurchasedComponent>(ent))
            return;

        if (!HasComp<WGTradeOriginComponent>(ent)
            || Transform(ent).GridUid is not { } grid
            || MetaData(ent).EntityPrototype?.ID is not { } good
            || Profile(grid).ContrabandGoods.Contains(good))
            return;

        AddStock(grid, good, -1f);
        RefreshVendors(grid);
    }

    /// <summary>Moves prices toward stock and reprices every trade vendor every few seconds, so purchases and events show in their menus.</summary>
    private void UpdateVendors()
    {
        if (_timing.CurTime < _nextVendorRefresh)
            return;

        _nextVendorRefresh = _timing.CurTime + VendorInterval;
        SmoothPrices(VendorInterval);
        RefreshVendors(null);
    }

    /// <summary>Recomputes the live prices of the trade vendors on one grid, or on every grid, dirtying those that changed.</summary>
    private void RefreshVendors(EntityUid? onGrid)
    {
        var query = AllEntityQuery<WGTradeVendorComponent, VendingMachineComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var vendor, out var machine, out var xform))
        {
            if (onGrid != null && xform.GridUid != onGrid)
                continue;

            SyncStock(uid, machine, xform.GridUid);
            var prices = new Dictionary<string, int>();
            foreach (var good in machine.Inventory.Keys)
            {
                if (BuyQuote(uid, good) is { } quote)
                    prices[good] = quote.Amount;
            }

            if (prices.Count == vendor.Prices.Count && prices.All(entry => vendor.Prices.GetValueOrDefault(entry.Key) == entry.Value))
                continue;

            vendor.Prices = prices;
            Dirty(uid, vendor);
        }
    }

    /// <summary>Whether a vendor's stock of a good is finite: every trade good but contraband, which never runs out.</summary>
    private bool HasLimitedStock(string good)
    {
        return _proto.TryIndex<EntityPrototype>(good, out var proto)
               && proto.HasComp<WGTradeOriginComponent>(_factory)
               && !_proto.Index(DefaultProfile).ContrabandGoods.Contains(good);
    }

    /// <summary>Shows what a station has for sale on one of its vendors, replacing the machine's infinite trade goods.</summary>
    private void SyncStock(EntityUid vendor, VendingMachineComponent machine, EntityUid? grid)
    {
        if (grid is not { } onGrid)
            return;

        var changed = false;
        foreach (var (good, entry) in machine.Inventory)
        {
            if (!HasLimitedStock(good))
                continue;

            var stock = (uint) ForSale(onGrid, good);
            if (entry.Amount == stock)
                continue;

            entry.Amount = stock;
            changed = true;
        }

        if (changed)
            Dirty(vendor, machine);
    }

    /// <summary>Whether a station is scarce of a good, so its chutes take it to fill the shelf.</summary>
    public bool Restocking(EntityUid grid, string good)
    {
        var profile = Profile(grid);
        return !profile.ContrabandGoods.Contains(good)
               && TryComp<WGTradeMarketComponent>(grid, out var market)
               && market.Ledger.TryGetValue(good, out var row)
               && row.Stock < profile.StockTarget * profile.ScarceLevel;
    }

    /// <summary>Whether a station ran scarce of a good and isn't back at its refill level, so its chutes still take it.</summary>
    public bool Refilling(EntityUid grid, string good)
    {
        var profile = Profile(grid);
        return !profile.ContrabandGoods.Contains(good) && TryGetRow(grid, good, out var row) && Filling(row, profile);
    }

    /// <summary>How many more crates a chute takes of a good it buys only to refill its station's shelf, or null for any other good.</summary>
    public int? RefillLeft(EntityUid grid, DispenserComponent chute, string good)
    {
        if (chute.Inventory.ContainsKey(good) || _rush.Wants(grid, good) || !Refilling(grid, good) || !TryGetRow(grid, good, out var row))
            return null;

        var profile = Profile(grid);
        return Math.Max(1, (int) MathF.Ceiling(profile.StockTarget * profile.RefillLevel - row.Stock));
    }

    /// <summary>
    /// What a chute pays for a good its table doesn't list but its station is refilling, or has an open order for: the
    /// best any open table lists. An order keeps the chute taking the good once the shelf is refilled, by when
    /// <see cref="VendorCeiling"/> applies.
    /// </summary>
    private int? RestockBase(EntityUid grid, string good)
    {
        if (!Refilling(grid, good) && !_rush.Wants(grid, good))
            return null;

        if (_openBestTick != _timing.CurTick)
        {
            _openBestTick = _timing.CurTick;
            _openBest.Clear();
        }

        if (!_openBest.TryGetValue(good, out var best))
        {
            best = Chutes().Where(chute => !IsHiddenChute(chute.Chute)).Select(chute => BasePrice(chute.Dispenser, good) ?? 0).DefaultIfEmpty(0).Max();
            _openBest[good] = best;
        }

        return best > 0 ? best : null;
    }

    /// <summary>
    /// The most a station's chutes pay for a good its own vendors have for sale: the cheapest vendor's base price, and
    /// that with the events its vendors charge for, both at the chute rate. Scarcity adds nothing, since a vendor's price
    /// trails its stock: a shelf bought down at the old price could be sold back once the price caught up. Null where no
    /// vendor on the grid sells the good.
    /// </summary>
    private (int Base, int Amount)? VendorCeiling(EntityUid grid, string good)
    {
        if (!HasLimitedStock(good))
            return null;

        var proto = _proto.Index<EntityPrototype>(good);
        int? lowest = null;
        var query = AllEntityQuery<WGTradeVendorComponent, VendingMachineComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var machine, out var xform))
        {
            if (xform.GridUid == grid
                && machine.Inventory.ContainsKey(good)
                && VendorBasePrice(uid, proto) is { } price
                && (lowest == null || price < lowest))
                lowest = price;
        }

        if (lowest is not { } charged)
            return null;

        var rate = Profile(grid).ChuteTableRate;
        var factor = BuyFactor(grid, good, out _, 1f);
        return ((int) MathF.Round(charged * rate), (int) MathF.Round(charged * factor * rate));
    }

    /// <summary>Whether a chute would take a crate only because its station's vendors are scarce of it.</summary>
    public bool TakesToRestock(EntityUid chute, EntityUid crate)
    {
        return TryComp<DispenserComponent>(chute, out var dispenser)
               && Transform(chute).GridUid is { } grid
               && MetaData(crate).EntityPrototype?.ID is { } good
               && BasePrice(dispenser, good) == null
               && RestockBase(grid, good) != null;
    }

    /// <summary>The goods a chute takes that its table doesn't list: those its station is refilling or has an open order for.</summary>
    public List<string> Unlisted(EntityUid grid, DispenserComponent chute)
    {
        var filling = TryComp<WGTradeMarketComponent>(grid, out var market)
            ? market.Ledger.Keys.Where(good => Refilling(grid, good))
            : Enumerable.Empty<string>();
        return filling.Concat(_rush.Wanted(grid)).Distinct().Where(good => !chute.Inventory.ContainsKey(good)).ToList();
    }

    /// <summary>The trade goods with finite stock that a station's vendors sell.</summary>
    public HashSet<string> StockedGoods(EntityUid grid)
    {
        var goods = new HashSet<string>();
        var query = AllEntityQuery<WGTradeVendorComponent, VendingMachineComponent, TransformComponent>();
        while (query.MoveNext(out _, out var machine, out var xform))
        {
            if (xform.GridUid != grid)
                continue;

            foreach (var good in machine.Inventory.Keys)
            {
                if (HasLimitedStock(good))
                    goods.Add(good);
            }
        }

        return goods;
    }

    /// <summary>For each good, the names of the trade vendors on a grid that have it in, listed once each.</summary>
    public Dictionary<string, string> GoodVendors(EntityUid grid)
    {
        var names = new Dictionary<string, SortedSet<string>>();
        var query = AllEntityQuery<WGTradeVendorComponent, VendingMachineComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var machine, out var xform))
        {
            if (xform.GridUid != grid)
                continue;

            foreach (var (good, entry) in machine.Inventory)
            {
                if (entry.Amount == 0)
                    continue;

                if (!names.TryGetValue(good, out var sellers))
                    names[good] = sellers = new SortedSet<string>(StringComparer.Ordinal);

                sellers.Add(Name(uid));
            }
        }

        return names.ToDictionary(pair => pair.Key, pair => string.Join(", ", pair.Value));
    }

    /// <summary>The live buy prices of every trade vendor on a grid, one per good at the lowest. Sold-out goods aren't listed.</summary>
    public Dictionary<string, WGTradeBuyQuote> StationBuyQuotes(EntityUid grid)
    {
        var quotes = new Dictionary<string, WGTradeBuyQuote>();
        var query = AllEntityQuery<WGTradeVendorComponent, VendingMachineComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var machine, out var xform))
        {
            if (xform.GridUid != grid)
                continue;

            foreach (var (good, entry) in machine.Inventory)
            {
                if (entry.Amount > 0
                    && BuyQuote(uid, good) is { } quote
                    && (!quotes.TryGetValue(good, out var current) || quote.Amount < current.Amount))
                    quotes[good] = quote;
            }
        }

        return quotes;
    }
}
