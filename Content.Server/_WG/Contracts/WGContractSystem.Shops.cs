using System.Linq;
using Content.Server._WG.CargoSales;
using Content.Server._WG.ShipCommand;
using Content.Shared._WG.TradeGoods;
using Content.Shared._Mono.Company;
using Content.Shared._WG.Contracts;
using Content.Shared._WG.ShipCommand;
using Content.Shared.Examine;
using Robust.Shared.Random;

namespace Content.Server._WG.Contracts;

/// <summary>Shops beyond rank prices: chits, notes and loyalty cards, the short-handed contractor, sale days and buy-backs.</summary>
public sealed partial class WGContractSystem
{
    /// <summary>The contractor short of hands this round, and the characters who have worked for it since.</summary>
    private string? _shortHanded;
    private bool _shortHandedPicked;
    private readonly HashSet<WGContractHolder> _shortHandedHelped = new();

    /// <summary>The contractor whose station holds a sale day this round.</summary>
    private string? _saleDay;

    /// <summary>The contractor short of hands this round, if one is.</summary>
    public string? ShortHanded => _shortHanded;

    /// <summary>The contractor whose station holds a sale day this round, if one does.</summary>
    public string? SaleDay => _saleDay;

    private void InitializeShops()
    {
        SubscribeLocalEvent<WGServiceChargedEvent>(OnServiceCharged);
        SubscribeLocalEvent<WGContractChitComponent, ExaminedEvent>(OnChitExamined);
        SubscribeLocalEvent<WGPalletSaleEvent>(OnPalletSale);
    }

    /// <summary>Once a round, picks a public contractor with shops to be short of hands and announces it.</summary>
    private void PickShortHanded(Dictionary<string, EntityUid> homes)
    {
        if (_shortHandedPicked)
            return;

        var candidates = _proto.EnumeratePrototypes<WGContractorPrototype>()
            .Where(c => c.Companies.Count == 0 && c.HomeServices.Count > 0 && homes.ContainsKey(c.ID))
            .ToList();
        if (candidates.Count == 0)
            return;

        _shortHandedPicked = true;
        var shortHanded = _random.Pick(candidates);
        SetShortHanded(shortHanded.ID, homes);
        candidates.Remove(shortHanded);
        if (candidates.Count > 0)
            SetSaleDay(_random.Pick(candidates).ID, homes);
    }

    /// <summary>Gives a contractor's station a sale day this round, for admins and tests as well, and says so.</summary>
    public void SetSaleDay(string contractor, Dictionary<string, EntityUid>? homes = null)
    {
        // Chosen by hand, the shift's shop events are not rolled again over it.
        _shortHandedPicked = true;
        _saleDay = contractor;
        homes ??= ContractorHomes();
        if (homes.TryGetValue(contractor, out var home))
            _market.Radio(Loc.GetString("wg-contract-sale-day-radio", ("station", StationName(home)), ("percent", Percent(Table.SaleDiscount))));

        _dirty = true;
    }

    /// <summary>What the board says about the sale day, or null with none.</summary>
    private string? SaleDayNote(Dictionary<string, EntityUid> homes)
    {
        return _saleDay is { } id && homes.TryGetValue(id, out var home)
            ? Loc.GetString("wg-contract-sale-day-note", ("station", StationName(home)), ("percent", Percent(Table.SaleDiscount)))
            : null;
    }

    /// <summary>A buy-back: the seller's best rank with the station's contractors adds its share to non-trade-crate sales.</summary>
    private void OnPalletSale(ref WGPalletSaleEvent ev)
    {
        if (ev.Seller is not { } seller || HolderOf(seller) is not { } holder || _station.GetOwningStation(ev.Console) is not { } station)
            return;

        var company = CompOrNull<CompanyComponent>(seller)?.CompanyName.Id;
        var homes = ContractorHomes();
        WGContractorPrototype? by = null;
        var share = 0f;
        foreach (var contractor in _proto.EnumeratePrototypes<WGContractorPrototype>())
        {
            if (contractor.HomeServices.Count == 0 || !homes.TryGetValue(contractor.ID, out var home) || home != station
                || contractor.Companies.Count > 0 && (company == null || !contractor.Companies.Any(c => c.Id == company)))
                continue;

            var rank = RankWith(holder, contractor.ID);
            if (rank.BuyBack > share)
            {
                share = rank.BuyBack;
                by = contractor;
            }
        }

        if (by == null)
            return;

        // Bargain-marked goods earn no buy-back; each item is valued as the sale values it, less its vend resale cut.
        var grid = ev.Grid;
        var value = ev.Goods.Where(good => !HasComp<WGTradeOriginComponent>(good) && !HasComp<WGBargainComponent>(good))
            .Sum(good => _pricing.GetPriceWithVendingDiscount(good, grid, includeContents: false));
        var premium = (int) Math.Round(value * ev.Modifier * share);
        if (premium <= 0)
            return;

        // Apart from the console's cash, so the message says where it went.
        var paid = Pay(holder, premium, Loc.GetString(by.Name));
        Tell(holder, Loc.GetString(paid ? "wg-contract-buy-back" : "wg-contract-buy-back-owed",
            ("contractor", Loc.GetString(by.Name)), ("pay", premium), ("percent", Percent(share))));
    }

    /// <summary>Makes a contractor the one short of hands this round, for admins and tests as well, and says so.</summary>
    public void SetShortHanded(string contractor, Dictionary<string, EntityUid>? homes = null)
    {
        _shortHandedPicked = true;
        _shortHanded = contractor;
        _shortHandedHelped.Clear();
        homes ??= ContractorHomes();
        var proto = _proto.Index<WGContractorPrototype>(contractor);
        if (homes.TryGetValue(contractor, out var home))
        {
            _market.Radio(Loc.GetString("wg-contract-short-handed-radio", ("contractor", Loc.GetString(proto.Name)), ("station", StationName(home)),
                ("percent", Percent(Table.ShortHandedDiscount))));
        }

        _dirty = true;
    }

    /// <summary>What the board says about the contractor short of hands, or null with none.</summary>
    private string? ShortHandedNote(Dictionary<string, EntityUid> homes)
    {
        if (_shortHanded is not { } id || !_proto.TryIndex<WGContractorPrototype>(id, out var contractor) || !homes.TryGetValue(id, out var home))
            return null;

        return Loc.GetString("wg-contract-short-handed-note", ("contractor", Loc.GetString(contractor.Name)), ("station", StationName(home)),
            ("percent", Percent(Table.ShortHandedDiscount)));
    }

    /// <summary>A chit that set a price is spent, even if it only cancelled a surcharge.</summary>
    private void OnServiceCharged(ref WGServiceChargedEvent ev)
    {
        if (ev.BasePrice <= 0)
            return;

        var terms = new WGServiceTermsEvent(ev.Service, ev.Customer, ev.Kind) { BasePrice = ev.BasePrice };
        OnServiceTerms(ref terms);
        if (terms.Spent is not { } chit || CompOrNull<WGContractChitComponent>(chit) is not { Reusable: false })
            return;

        _popup.PopupEntity(Loc.GetString("wg-contract-chit-spent", ("chit", Name(chit))), ev.Customer, ev.Customer);
        QueueDel(chit);
    }

    private void OnChitExamined(Entity<WGContractChitComponent> ent, ref ExaminedEvent args)
    {
        if (!_proto.TryIndex(ent.Comp.Contractor, out var contractor))
            return;

        var station = ContractorHomes().TryGetValue(contractor.ID, out var home) ? StationName(home) : Loc.GetString(contractor.Name);
        var kinds = ent.Comp.Kinds.Count > 0 ? ent.Comp.Kinds : contractor.HomeServices;
        var services = string.Join(", ", kinds.Select(ServiceName));
        args.PushMarkup(Loc.GetString(ent.Comp.Anywhere ? "wg-contract-chit-examine-anywhere" : "wg-contract-chit-examine",
            ("percent", Percent(ent.Comp.Discount)), ("station", station), ("services", services), ("max", ent.Comp.MaxOff),
            ("reusable", ent.Comp.Reusable)));
        // OnServiceTerms puts only a kept card on top of a rank's rate.
        if (!ent.Comp.Reusable)
            args.PushMarkup(Loc.GetString("wg-contract-chit-replaces"));
        if (ent.Comp.Holder is { } bound)
            args.PushMarkup(Loc.GetString("wg-contract-chit-bound", ("name", ShownName(bound.Character))));
    }
}
