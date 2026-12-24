using System.Linq;
using Content.Server._WG.ShipAi;
using Content.Server._WG.Traders;
using Content.Server.Power.EntitySystems;
using Content.Shared._Mono.Company;
using Content.Shared._NF.Shipyard;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.Traders;
using Content.Shared.Station.Components;
using Content.Shared.UserInterface;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Server._NF.Shipyard.Systems;

/// <summary>
/// The one sale a shipyard makes with an AI: its own ship, from the helm. It is the console's own sale, run on a hidden
/// stand-in beside the console or the used ship salesman with the card from the AI's core.
/// </summary>
public sealed partial class ShipyardSystem
{
    /// <summary>The invisible stand-in that runs the sale at the station.</summary>
    private static readonly EntProtoId AiSaleHost = "WGShipAiSaleHost";

    [Dependency] private TraderSystem _wgTraders = default!;
    [Dependency] private WGAiSellUpSystem _wgAiSales = default!;

    /// <summary>The AI whose sale is running: shipyards serve it, and it doesn't count as someone aboard.</summary>
    private EntityUid? _wgSellingAi;

    /// <summary>The AI whose sale is running, if one is.</summary>
    public EntityUid? SellingAi => _wgSellingAi;

    /// <summary>What the running sale has paid the AI.</summary>
    private int? _wgAiPaid;

    /// <summary>
    /// The shipyard that pays most for the ship, among those at the station it is docked to that would buy it from a person
    /// with the AI's card and company: a console, or a used ship salesman. Without one, the refusal is why the last one of
    /// them won't, or null if none serves the AI.
    /// </summary>
    /// <param name="listing">The console prototype whose listing, rates and taxes the sale uses.</param>
    public bool TryGetAiSaleShipyard(EntityUid ai, EntityUid card, EntityUid ship, out EntityUid shipyard, out EntProtoId listing,
        out EntityUid station, out int price, out string? refusal)
    {
        shipyard = default;
        listing = default;
        station = default;
        price = -1;
        int? appraisal = null;
        var voucher = CompOrNull<ShuttleDeedComponent>(card)?.PurchasedWithVoucher == true;

        foreach (var (seller, id, owner) in WgAiShipyards(ai, card, ship, out refusal))
        {
            // The rates come off the prototype, as the stand-in's do: a salesman has a console on him only during a sale.
            if (!_prototypeManager.TryIndex(id, out var proto) || WgListing(proto) is not { } key ||
                !proto.TryComp<ShipyardConsoleComponent>(out var rates, _wgComponentFactory))
                continue;

            if (FindDisableShipyardSaleObjects(ship, key, GetEntityQuery<ShipyardSellConditionComponent>(), GetEntityQuery<TransformComponent>()) is { } blocked)
            {
                refusal = Loc.GetString(blocked);
                continue;
            }

            appraisal ??= GetShipAppraisal(ship);
            var offer = voucher ? 0 : WGLessBroken(ship, WgResaleValue(rates, appraisal.Value));
            if (offer <= price)
                continue;

            shipyard = seller;
            listing = id;
            station = owner;
            price = offer;
        }

        return price >= 0;
    }

    /// <summary>
    /// The consoles and used ship salesmen that serve the AI at the station its ship is docked to, with the listing each buys
    /// under. A new ship dealer isn't one of them: he sells ships and buys none.
    /// </summary>
    private List<(EntityUid Shipyard, EntProtoId Listing, EntityUid Station)> WgAiShipyards(EntityUid ai, EntityUid card, EntityUid ship,
        out string? refusal)
    {
        refusal = null;
        var found = new List<(EntityUid, EntProtoId, EntityUid)>();
        var consoles = EntityQueryEnumerator<ShipyardConsoleComponent>();
        while (consoles.MoveNext(out var uid, out _))
        {
            // A trader's listing isn't a console: his prototype has none.
            if (MetaData(uid).EntityPrototype is not { } proto ||
                !proto.Components.ContainsKey(_wgComponentFactory.GetComponentName<ShipyardConsoleComponent>()) ||
                WgDockedStation(uid, ship) is not { } station || !WgServesAi(uid, ai, card))
                continue;

            found.Add((uid, proto.ID, station));
        }

        var salesmen = EntityQueryEnumerator<TraderUsedShipsComponent, TraderComponent>();
        while (salesmen.MoveNext(out var uid, out var used, out var trader))
        {
            if (WgDockedStation(uid, ship) is not { } station)
                continue;

            // Nobody shows him access or a company: he turns people away as any trader does.
            if (_wgTraders.Serves((uid, trader), ai, out var turnedAway))
                found.Add((uid, used.Console, station));
            else
                refusal = turnedAway ?? refusal;
        }

        return found;
    }

    /// <summary>What a shipyard with these rates pays for an appraised ship, after the sale rate and taxes.</summary>
    private int WgResaleValue(ShipyardConsoleComponent rates, int appraisal)
    {
        var resale = rates.IgnoreBaseSaleRate ? appraisal : (int) (_baseSaleRate * appraisal);
        return resale - CalculateTotalSalesTax(rates, resale);
    }

    /// <summary>The listing a shipyard console sells and buys under.</summary>
    private ShipyardConsoleUiKey? WgListing(EntityPrototype console)
    {
        return console.TryComp<ActivatableUIComponent>(out var ui, _wgComponentFactory) && ui.Key is ShipyardConsoleUiKey key ? key : null;
    }

    /// <summary>The station something stands on, if the ship is docked to that station.</summary>
    private EntityUid? WgDockedStation(EntityUid uid, EntityUid ship)
    {
        return _station.GetOwningStation(uid) is { } station && TryComp<StationDataComponent>(station, out var data) &&
               _station.GetLargestGrid((station, data)) is { } dockside && dockside != ship && WgIsDockedTo(ship, dockside)
            ? station
            : null;
    }

    private bool WgIsDockedTo(EntityUid ship, EntityUid dockside)
    {
        return _docking.GetDocks(ship).Any(dock => dock.Comp.DockedWith is { } other && Transform(other).GridUid == dockside);
    }

    /// <summary>
    /// Whether a console is on and would take this customer. The AI's brain opens every lock, so what counts is its card.
    /// </summary>
    private bool WgServesAi(EntityUid console, EntityUid ai, EntityUid card)
    {
        if (!this.IsPowered(console, EntityManager) || !_access.IsAllowed(card, console) || _wgShipServices.Refuses(console, ai, out _))
            return false;

        if (!TryComp<CompanyAccessReaderComponent>(console, out var reader))
            return true;

        var member = CompOrNull<CompanyComponent>(ai) is { } company && reader.RequiredCompanies.Any(required => required == company.CompanyName);
        return member != reader.Inverted;
    }

    /// <summary>
    /// Runs a shipyard's sale for an AI under the console listing it uses. Once it is sold the card is used up. If the sale is turned down, the card goes back
    /// into the core and the refusal is the console's own reason.
    /// </summary>
    public bool TryAiSell(EntityUid ai, EntityUid card, EntityUid shipyard, EntProtoId listing, out int? paid, out string? refusal) =>
        TryAiSell(ai, card, shipyard, AiSaleHost, listing, out paid, out refusal);

    /// <summary>
    /// The shift-end panel's sale for an AI: the main station's shipyard buys the ship wherever it is, and everyone else
    /// aboard is moved to that station first.
    /// </summary>
    public bool TryShiftEndAiSell(EntityUid ai, EntityUid card, out int? paid, out string? refusal)
    {
        paid = null;
        refusal = null;
        if (_wgSellingAi != null || !CanShiftEndSell(card, out var ship, out var shipyard, out refusal))
            return false;

        EvacuateForSale(ship, shipyard, ai);
        // The shipyard can be a dealer, who has no listing of his own.
        return TryAiSell(ai, card, shipyard, ShiftEndHost, ShiftEndConsole, out paid, out refusal);
    }

    /// <param name="listing">The console whose listing and taxes the sale uses.</param>
    private bool TryAiSell(EntityUid ai, EntityUid card, EntityUid shipyard, EntProtoId hostProto, EntProtoId listing, out int? paid, out string? refusal)
    {
        paid = null;
        refusal = null;
        if (_wgSellingAi != null ||
            !_wgShiftEndContainers.TryGetContainingContainer(card, out var core))
            return false;

        var host = SpawnAttachedTo(hostProto, Transform(shipyard).Coordinates);
        var sold = false;
        try
        {
            if (!TryHostConsole(host, listing, out var uiKey) || !_wgShiftEndContainers.Remove(card, core, force: true) || !TryInsertHostedId(host, card))
                return false;

            _wgSellingAi = ai;
            _wgAiPaid = null;
            sold = TryHostedSell(host, ai, uiKey, card, out refusal);
            paid = _wgAiPaid;
            return sold;
        }
        finally
        {
            _wgSellingAi = null;
            // Takes the card out of the stand-in, which would delete it.
            ClearHostedConsole(host);
            if (sold || !HasDeed(card))
                Del(card);
            else if (!core.Contains(card) && !_wgShiftEndContainers.Insert(card, core, force: true))
                Log.Error($"{ToPrettyString(card)} didn't go back into {ToPrettyString(core.Owner)} after a refused sale.");
            QueueDel(host);
        }
    }
}
