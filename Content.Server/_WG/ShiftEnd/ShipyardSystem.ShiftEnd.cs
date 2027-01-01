using System.Linq;
using Content.Server._WG.CoreUpload;
using Content.Server.Spawners.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.Traders;
using Content.Shared.Buckle;
using Content.Shared.Ghost;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._NF.Shipyard.Systems;

/// <summary>
/// The shift-end panel's ship sale: the main station's shipyard buys a ship wherever it is, after everyone aboard is
/// moved to that station. The sale itself is the console's own, run on a hidden stand-in at the station.
/// </summary>
public sealed partial class ShipyardSystem
{
    [Dependency] private SharedContainerSystem _wgShiftEndContainers = default!;
    [Dependency] private SharedHandsSystem _wgShiftEndHands = default!;
    [Dependency] private SharedBuckleSystem _wgShiftEndBuckle = default!;
    [Dependency] private IRobustRandom _wgShiftEndRandom = default!;

    /// <summary>The console whose listing, taxes and station a sale from afar uses.</summary>
    public static readonly EntProtoId ShiftEndConsole = "ComputerShipyard";

    /// <summary>The invisible stand-in that runs the sale at the station.</summary>
    private static readonly EntProtoId ShiftEndHost = "WGShiftEndShipyardHost";

    /// <summary>
    /// The main station's shipyard, if it has one: its console, else the dealer who sells that console's ships. The main
    /// station is the one hosting the sector's services, so a point of interest's shipyard is never picked.
    /// </summary>
    public EntityUid? FindShiftEndShipyard()
    {
        var query = EntityQueryEnumerator<ShipyardConsoleComponent, MetaDataComponent>();
        while (query.MoveNext(out var uid, out _, out var meta))
        {
            if (meta.EntityPrototype?.ID == ShiftEndConsole.Id && OnMainStation(uid))
                return uid;
        }

        var dealers = EntityQueryEnumerator<TraderShipyardComponent>();
        while (dealers.MoveNext(out var uid, out var dealer))
        {
            if (dealer.Consoles.Any(listing => listing.Console == ShiftEndConsole) && OnMainStation(uid))
                return uid;
        }

        return null;
    }

    private bool OnMainStation(EntityUid uid)
    {
        return _station.GetOwningStation(uid) is { } station
               && TryComp<Content.Server._NF.SectorServices.StationSectorServiceHostComponent>(station, out var host)
               && host.SectorUid.Valid;
    }

    /// <summary>The card whose ship a player sells from the panel: their ID card, or the one in the core of an AI that bought its ship.</summary>
    private bool TryFindShiftEndDeed(EntityUid player, out EntityUid card)
    {
        if (_wgAiSales.TryGetSeller(player, out _, out card))
            return true;

        var found = _idSystem.TryFindIdCard(player, out var idCard);
        card = idCard.Owner;
        return found;
    }

    /// <summary>
    /// The ship on the player's deed and what the main station's shipyard would pay for it now, after the sale rate and
    /// taxes. A voucher ship pays nothing. False when there is no ship, or no shipyard to sell it to.
    /// </summary>
    public bool TryShiftEndQuote(EntityUid player, out EntityUid shuttle, out int quote, out bool voucher)
    {
        quote = 0;
        voucher = false;
        shuttle = default;

        if (!TryFindShiftEndDeed(player, out var idCard) || !TryGetDeedShip(idCard, out shuttle))
            return false;

        // The rates come off the prototype, as the stand-in's do: a dealer has a console on him only while he sells.
        if (FindShiftEndShipyard() == null
            || !_prototypeManager.Index(ShiftEndConsole).TryComp<ShipyardConsoleComponent>(out var rates, _wgComponentFactory))
        {
            return false;
        }

        voucher = CompOrNull<ShuttleDeedComponent>(idCard)?.PurchasedWithVoucher == true;
        if (voucher)
            return true;

        var appraisal = _wgShipServices.ResaleValue(shuttle, WGShownAppraisal(shuttle));
        quote = WGLessBroken(shuttle, WgResaleValue(rates, appraisal));
        return true;
    }

    /// <summary>
    /// Sells the ship on the player's deed to the main station's shipyard, wherever it is. Everyone aboard is moved to
    /// the station first. The refusal is the console's own reason when it turns the sale down.
    /// </summary>
    public bool TryShiftEndSell(EntityUid player, out string? refusal)
    {
        // An AI's card is in its core and its core goes with the ship.
        if (_wgAiSales.TryGetSeller(player, out var ai, out _))
            return _wgAiSales.TryShiftEndSell(player, ai, out refusal);

        if (!_idSystem.TryFindIdCard(player, out var idCard))
        {
            refusal = Loc.GetString("shipyard-console-no-deed");
            return false;
        }

        if (!CanShiftEndSell(idCard, out var shuttle, out var shipyard, out refusal))
            return false;

        var host = SpawnAttachedTo(ShiftEndHost, Transform(shipyard).Coordinates);
        try
        {
            if (!TryHostConsole(host, ShiftEndConsole, out var uiKey))
            {
                refusal = Loc.GetString("wg-shift-end-no-shipyard");
                return false;
            }

            var card = idCard.Owner;
            // A card in hand goes back through the hands system; one in a PDA or wallet goes back into it.
            _wgShiftEndContainers.TryGetContainingContainer(card, out var cardHome);
            if (_wgShiftEndHands.IsHolding(player, card))
                cardHome = null;
            if (_wgShiftEndContainers.TryGetContainingContainer(card, out var holder))
                _wgShiftEndContainers.Remove(card, holder, force: true);

            if (!TryInsertHostedId(host, card))
            {
                ReturnCard(player, card, cardHome);
                refusal = Loc.GetString("wg-shift-end-no-shipyard");
                return false;
            }

            EvacuateForSale(shuttle, shipyard);

            var sold = TryHostedSell(host, player, uiKey, card, out refusal);

            if (TryComp<ShipyardConsoleComponent>(host, out var hosted) && hosted.TargetIdSlot.HasItem)
            {
                _wgItemSlots.SetLock(host, hosted.TargetIdSlot, false);
                _wgItemSlots.TryEject(host, hosted.TargetIdSlot, null, out _);
            }

            ReturnCard(player, card, cardHome);
            return sold;
        }
        finally
        {
            ClearHostedConsole(host);
            QueueDel(host);
        }
    }

    /// <summary>
    /// Whether the main station's shipyard, a console or a dealer, would buy the ship on a card: everything its console would
    /// refuse anyway, checked before anyone is moved off the ship for nothing.
    /// </summary>
    public bool CanShiftEndSell(EntityUid card, out EntityUid shuttle, out EntityUid shipyard, out string? refusal)
    {
        refusal = null;
        shipyard = default;

        if (!TryGetDeedShip(card, out shuttle))
        {
            refusal = Loc.GetString("shipyard-console-no-deed");
            return false;
        }

        if (FindShiftEndShipyard() is not { } found)
        {
            refusal = Loc.GetString("wg-shift-end-no-shipyard");
            return false;
        }

        shipyard = found;
        if (HasComp<Content.Server._WG.Companies.WGCompanyHangarShipComponent>(shuttle))
        {
            refusal = Loc.GetString("shipyard-console-sale-invalid-ship");
            return false;
        }

        if (FindDisableShipyardSaleObjects(shuttle, Content.Shared._NF.Shipyard.ShipyardConsoleUiKey.Shipyard,
                GetEntityQuery<ShipyardSellConditionComponent>(), GetEntityQuery<TransformComponent>()) is { } blocked)
        {
            refusal = Loc.GetString(blocked);
            return false;
        }

        if (FindVehicleOccupant(shuttle) is { } inVehicle)
        {
            refusal = Loc.GetString("shipyard-console-sale-organic-aboard", ("name", inVehicle));
            return false;
        }

        return true;
    }

    /// <summary>Puts a card back where it came from, or in the player's hands.</summary>
    private void ReturnCard(EntityUid player, EntityUid card, BaseContainer? home)
    {
        if (TerminatingOrDeleted(card) || EntityManager.IsQueuedForDeletion(card))
            return;

        if (home != null && !TerminatingOrDeleted(home.Owner) && _wgShiftEndContainers.Insert(card, home))
            return;

        _wgShiftEndHands.PickupOrDrop(player, card);
    }

    /// <summary>Where people taken off a sold ship arrive: a latejoin spawn on the shipyard's station, else the shipyard.</summary>
    private EntityCoordinates ArrivalPoint(EntityUid shipyard)
    {
        var station = _station.GetOwningStation(shipyard);
        var spots = new List<EntityCoordinates>();
        var query = EntityQueryEnumerator<SpawnPointComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var spawn, out var xform))
        {
            if (spawn.SpawnType == SpawnPointType.LateJoin && station != null && _station.GetOwningStation(uid, xform) == station)
                spots.Add(xform.Coordinates);
        }

        return spots.Count > 0 ? _wgShiftEndRandom.Pick(spots) : Transform(shipyard).Coordinates;
    }

    /// <summary>
    /// Moves everyone aboard a ship, alive or dead, to the station, out of any locker or seat they are in. An AI has no body
    /// to put down there, so its player becomes a ghost at the station. One that is out in a cyborg is moved in it like anyone.
    /// </summary>
    /// <param name="stays">The AI selling its own ship, whose round the sale ends once it has been paid.</param>
    private void EvacuateForSale(EntityUid shuttle, EntityUid shipyard, EntityUid? stays = null)
    {
        var to = ArrivalPoint(shipyard);
        var aboard = new List<EntityUid>();
        FindAboard(shuttle, aboard);

        foreach (var mob in aboard)
        {
            if (mob == stays)
                continue;

            if (HasComp<StationAiHeldComponent>(mob))
            {
                _wgAiSales.GhostAi(mob, shipyard, to);
                continue;
            }

            _wgShiftEndBuckle.Unbuckle(mob, null);
            if (_wgShiftEndContainers.TryGetContainingContainer(mob, out var container))
                _wgShiftEndContainers.Remove(mob, container, force: true);

            _transform.SetCoordinates(mob, to);
            _transform.AttachToGridOrMap(mob);
        }
    }

    /// <summary>Someone sitting inside a vehicle parked aboard, who can't be moved off with the rest.</summary>
    private string? FindVehicleOccupant(EntityUid uid)
    {
        var children = Transform(uid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            var search = new Content.Server._WG.Vehicles.Safety.ShipyardOrganicsSearchEvent();
            RaiseLocalEvent(child, ref search);
            if (search.Name != null)
                return search.Name;

            if (FindVehicleOccupant(child) is { } nested)
                return nested;
        }

        return null;
    }

    /// <summary>
    /// Everyone under an entity who has a player or a mind, or whose mind is in an AI core; what they carry goes with them.
    /// </summary>
    private void FindAboard(EntityUid uid, List<EntityUid> found)
    {
        var children = Transform(uid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (HasComp<GhostComponent>(child))
                continue;

            if (_player.TryGetSessionByEntity(child, out _) || _mind.TryGetMind(child, out _, out _) || HasComp<WGEmptyBodyComponent>(child))
            {
                found.Add(child);
                continue;
            }

            FindAboard(child, found);
        }
    }
}
