using Content.Server._WG.ShipCommand;
using Content.Shared._NF.Bank.Components;
using Content.Shared._WG.ShipCommand;
using Content.Shared.VendingMachines;
using Robust.Shared.Prototypes;

namespace Content.Server.VendingMachines;

public sealed partial class VendingMachineSystem
{
    [Dependency] private WGShipServiceSystem _wgShipServices = default!;

    /// <summary>The usual price and the rule of the vend just quoted, for its log line; the server vends one at a time.</summary>
    private int _wgShipBasePrice;

    private string? _wgShipRule;

    /// <summary>Vends sold below their usual price, by machine, until the item comes out: the usual price and what was paid.</summary>
    private readonly Dictionary<EntityUid, (int Base, int Paid)> _wgShipBargains = new();

    /// <summary>True, with a popup and deny, when a vending machine turns the customer away.</summary>
    private bool WgShipCommandRefuses(EntityUid vendor, EntityUid customer, VendingMachineComponent component)
    {
        if (!_wgShipServices.Refuses(vendor, customer, WGShipServiceKind.Vending, out var reason))
            return false;

        _popupSystem.PopupEntity(reason, vendor, customer);
        Deny(vendor, component);
        return true;
    }

    /// <summary>What a customer pays at a vending machine: by a commanded ship's price rules, or by standing elsewhere.</summary>
    private int WgShipCommandPrice(EntityUid vendor, EntityUid customer, int price)
    {
        _wgShipBasePrice = price;
        return _wgShipServices.Quote(vendor, customer, WGShipServiceKind.Vending, price, out _wgShipRule);
    }

    /// <summary>
    /// Logs a vend aboard a commanded ship as service use, and holds on to a vend sold below its usual price until the
    /// item comes out.
    /// </summary>
    private void WgShipCommandRecord(EntityUid vendor, EntityUid customer, EntityPrototype proto, int charged)
    {
        _wgShipServices.Record(vendor, customer, WGShipServiceKind.Vending, proto.Name, _wgShipBasePrice, charged, _wgShipRule);
        _wgShipServices.Notify(vendor, customer, _wgShipBasePrice, charged, _wgShipRule);

        // A free machine (an expedition's) quotes nothing, so its vends would resell at full value: an endless money
        // tap with restock boxes. They are bargains against what the item is worth.
        var worth = charged <= 0 && _wgShipBasePrice <= 0 ? (int) _pricing.GetEstimatedPrice(proto) : _wgShipBasePrice;
        if (charged < worth)
            _wgShipBargains[vendor] = (worth, charged);
        else
            _wgShipBargains.Remove(vendor);
    }

    /// <summary>A vend's list price before personal terms, computed as <c>AuthorizedVend</c> does. Keep the two in step.</summary>
    public int WgListPrice(EntityUid vendor, EntityPrototype proto, VendingMachineComponent component)
    {
        if (!component.RequiresCash)
            return 0;

        var price = _pricing.GetEstimatedPrice(proto);
        if (price == 0)
            price = 20;

        if (TryComp<MarketModifierComponent>(vendor, out var modifier))
            price *= modifier.Mod;

        var total = (int) price;
        var vendPrice = _pricing.GetEstimatedVendPrice(proto);
        if (vendPrice > 0.0)
            total = (int) vendPrice;

        return WgTradeBuyPrice(vendor, proto, total);
    }

    /// <summary>Marks a vended item sold below its usual price, so it resells for no more than was paid.</summary>
    private void WgShipCommandMarkVended(EntityUid vendor, EntityUid item)
    {
        if (_wgShipBargains.Remove(vendor, out var bargain))
            _wgShipServices.MarkBargainGoods(item, bargain.Base, bargain.Paid);
    }
}
