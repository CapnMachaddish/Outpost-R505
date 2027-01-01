using System.Linq;
using Content.Server._WG.ShipCommand;
using Content.Shared._CorvaxNext.Silicons.Borgs.Components;
using Content.Shared._NF.Shipyard;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.ShipCommand;
using Content.Shared.Silicons.StationAi;

namespace Content.Server._NF.Shipyard.Systems;

/// <summary>Shipyards aboard a commanded ship charge the ship's prices.</summary>
public sealed partial class ShipyardSystem
{
    /// <summary>Stands in for a list price when asking what a rule makes of it.</summary>
    private const int WgProbePrice = 1_000_000;

    [Dependency] private WGShipServiceSystem _wgShipServices = default!;

    /// <summary>
    /// True, with a popup and the deny sound, when a shipyard turns the customer away: anyone barred from a commanded
    /// ship's, and an AI from every one, in its core or driving a borg, unless it is selling its own ship from the helm.
    /// </summary>
    private bool WgRefuses(EntityUid console, EntityUid customer, ShipyardConsoleComponent component)
    {
        string? reason;
        if (customer != _wgSellingAi && (HasComp<StationAiHeldComponent>(customer) || TryComp<AiRemoteControllerComponent>(customer, out var remote) && remote.AiHolder != null))
            reason = Loc.GetString("wg-ai-shipyard-refused");
        else if (!_wgShipServices.Refuses(console, customer, out reason))
            return false;

        ConsolePopup(customer, reason);
        PlayDenySound(customer, console, component);
        return true;
    }

    /// <summary>What a buyer pays for a ship here, and the rule that set it; the list price off a commanded ship.</summary>
    private int WgQuote(EntityUid console, EntityUid buyer, int listPrice, out string? rule)
    {
        return _wgShipServices.Quote(console, buyer, WGShipServiceKind.Shipyard, listPrice, out rule);
    }

    /// <summary>
    /// The prices shown at this console against the list price; 1 off a commanded ship. Everyone watching shares one
    /// state, so it is the highest any of them would pay: nobody is shown a bargain they won't get.
    /// </summary>
    private float WgPriceMultiplier(EntityUid console, ShipyardConsoleUiKey key)
    {
        var quotes = _ui.GetActors(console, key).Select(viewer => _wgShipServices.Quote(console, viewer, WGShipServiceKind.Shipyard, WgProbePrice));
        return quotes.DefaultIfEmpty(WgProbePrice).Max() / (float) WgProbePrice;
    }

    /// <summary>A shipyard's own share of the service log, and the bargain mark on what was bought; a voucher sale is neither.</summary>
    private void WgRecordPurchase(EntityUid console, EntityUid buyer, EntityUid shuttle, string vessel, int listPrice, int charged, string? rule)
    {
        _wgShipServices.Record(console, buyer, WGShipServiceKind.Shipyard, vessel, listPrice, charged, rule);
        _wgShipServices.MarkBargain(shuttle, listPrice, charged);
    }
}
