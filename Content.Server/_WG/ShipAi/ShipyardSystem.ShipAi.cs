using System.Linq;
using Content.Server._WG.ShipAi;
using Content.Server.Power.EntitySystems;
using Content.Shared._Mono.Company;
using Content.Shared._NF.Shipyard;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared.Station.Components;
using Content.Shared.UserInterface;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Server._NF.Shipyard.Systems;

/// <summary>
/// The one sale a shipyard makes with an AI: its own ship, from the helm. It is the console's own sale, run on a hidden
/// stand-in beside the console with the card from the AI's core.
/// </summary>
public sealed partial class ShipyardSystem
{
    /// <summary>The invisible stand-in that runs the sale at the station.</summary>
    private static readonly EntProtoId AiSaleHost = "WGShipAiSaleHost";

    [Dependency] private WGAiSellUpSystem _wgAiSales = default!;

    /// <summary>The AI whose sale is running: shipyards serve it, and it doesn't count as someone aboard.</summary>
    private EntityUid? _wgSellingAi;

    /// <summary>The AI whose sale is running, if one is.</summary>
    public EntityUid? SellingAi => _wgSellingAi;

    /// <summary>What the running sale has paid the AI.</summary>
    private int? _wgAiPaid;

    /// <summary>
    /// The shipyard console that pays most for the ship, among those at the station it is docked to that a person with the
    /// AI's card and company could use and that take what is aboard. Without one, the refusal is why the last one of them
    /// won't, or null if none serves the AI.
    /// </summary>
    public bool TryGetAiSaleConsole(EntityUid ai, EntityUid card, EntityUid ship, out EntityUid console, out EntityUid station, out int price,
        out string? refusal)
    {
        refusal = null;
        console = default;
        station = default;
        price = -1;
        int? appraisal = null;
        var voucher = CompOrNull<ShuttleDeedComponent>(card)?.PurchasedWithVoucher == true;

        var query = EntityQueryEnumerator<ShipyardConsoleComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out _))
        {
            // A dealer's listing isn't a console: his prototype has none.
            if (MetaData(uid).EntityPrototype?.Components.ContainsKey(_wgComponentFactory.GetComponentName<ShipyardConsoleComponent>()) != true ||
                _station.GetOwningStation(uid) is not { } owner || !TryComp<StationDataComponent>(owner, out var data) ||
                _station.GetLargestGrid((owner, data)) is not { } dockside || dockside == ship || !WgIsDockedTo(ship, dockside) ||
                !WgServesAi(uid, ai, card))
                continue;

            if (WgListing(uid) is not { } key)
                continue;

            if (FindDisableShipyardSaleObjects(ship, key, GetEntityQuery<ShipyardSellConditionComponent>(), GetEntityQuery<TransformComponent>()) is { } blocked)
            {
                refusal = Loc.GetString(blocked);
                continue;
            }

            appraisal ??= GetShipAppraisal(ship);
            var offer = voucher ? 0 : WGLessBroken(ship, CalculateShipResaleValue((uid, comp), appraisal.Value));
            if (offer <= price)
                continue;

            console = uid;
            station = owner;
            price = offer;
        }

        return price >= 0;
    }

    /// <summary>The listing a shipyard console sells and buys under.</summary>
    private ShipyardConsoleUiKey? WgListing(EntityUid console)
    {
        return MetaData(console).EntityPrototype is { } proto && proto.TryComp<ActivatableUIComponent>(out var ui, _wgComponentFactory) &&
               ui.Key is ShipyardConsoleUiKey key
            ? key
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
    /// Runs the console's sale for an AI. Once it is sold the card is used up. If the sale is turned down, the card goes back
    /// into the core and the refusal is the console's own reason.
    /// </summary>
    public bool TryAiSell(EntityUid ai, EntityUid card, EntityUid console, out int? paid, out string? refusal) =>
        TryAiSell(ai, card, console, AiSaleHost, MetaData(console).EntityPrototype?.ID, out paid, out refusal);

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
    private bool TryAiSell(EntityUid ai, EntityUid card, EntityUid console, EntProtoId hostProto, EntProtoId? listing, out int? paid, out string? refusal)
    {
        paid = null;
        refusal = null;
        if (_wgSellingAi != null || listing is not { } proto ||
            !_wgShiftEndContainers.TryGetContainingContainer(card, out var core))
            return false;

        var host = SpawnAttachedTo(hostProto, Transform(console).Coordinates);
        var sold = false;
        try
        {
            if (!TryHostConsole(host, proto, out var uiKey) || !_wgShiftEndContainers.Remove(card, core, force: true) || !TryInsertHostedId(host, card))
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
