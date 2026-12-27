using System.Linq;
using Content.Server._Mono.FireControl;
using Content.Server._Mono.ShipRepair;
using Content.Server._WG.BankLedger;
using Content.Server.Power.Components;
using Content.Shared._Mono.ShipRepair.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.BankLedger;
using Content.Shared._WG.Drydock;
using Content.Shared._WG.ShipAccess;
using Content.Shared.Cargo.Components;
using Content.Shared.Chat;
using Content.Shared.Construction.Components;
using Content.Shared.Containers;
using Content.Shared.Database;
using Content.Shared.Maps;
using Content.Shared.Storage.Components;
using Content.Shared.VendingMachines;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Drydock;

/// <summary>
/// Recording a ship's current fit: for a price, its repair snapshot is taken again as the ship stands. Each part added
/// since is paid for at least what a copy of it is worth and is covered for one rebuild
/// (<see cref="ShipRepairEntitySpecifier.WgOnce"/>), so having a part rebuilt never costs less than buying another,
/// whoever rebuilds it: this yard under its cap, a voucher, a free price rule or the ship repair tool.
/// </summary>
public sealed partial class WGDrydockSystem
{
    [Dependency] private ShipRepairSystem _shipRepair = default!;
    [Dependency] private WGShipAccessSystem _shipAccess = default!;

    /// <summary>Least time between presses a console answers, as each looks over the whole ship.</summary>
    private static readonly TimeSpan RecordDelay = TimeSpan.FromSeconds(0.5);

    /// <summary>How long a quoted price stands for the press that pays it.</summary>
    private static readonly TimeSpan RecordOfferTime = TimeSpan.FromSeconds(30);

    /// <summary>Most kinds of part one line of a report names.</summary>
    private const int MaxNamedParts = 12;

    /// <summary>Flooring any ship may add to its record; other kinds have to be in it already.</summary>
    private static readonly ProtoId<ContentTileDefinition> RecordPlating = "Plating";

    /// <summary>The last price quoted to each player for recording a ship.</summary>
    private readonly Dictionary<EntityUid, RecordOffer> _recordOffers = new();

    /// <summary>The dearest listed or vending price among the flatpacks of each entity prototype.</summary>
    private Dictionary<string, double>? _flatpackPrices;

    private readonly record struct RecordOffer(EntityUid Console, EntityUid Ship, int Price, TimeSpan Until);

    private void InitializeRecord()
    {
        SubscribeLocalEvent<WGDrydockConsoleComponent, WGDrydockRecordMessage>(OnRecord);
    }

    private void OnRecord(EntityUid uid, WGDrydockConsoleComponent comp, WGDrydockRecordMessage args)
    {
        if (WalkInLocked(uid, comp, args.Actor)
            || HasComp<WGDrydockChopShopComponent>(uid)
            || HasComp<WGDrydockMaterialPaymentComponent>(uid))
            return;

        // Recording needs no cranes and, like cleaning Drift, leaves the berthed ship's booking in place.
        if (GetBerthedShip(uid, comp) is not { } ship)
        {
            Deny(uid, comp, args.Actor, Loc.GetString("drydock-console-no-ship"));
            return;
        }

        if (HasComp<WGDrydockJobComponent>(uid))
        {
            Deny(uid, comp, args.Actor, Loc.GetString("drydock-console-busy"));
            return;
        }

        if (TryComp<WGDrydockBookingComponent>(uid, out var booking) && booking.Ship != ship)
        {
            Deny(uid, comp, args.Actor, Loc.GetString("drydock-console-reserved", ("berth", BerthLabel(uid, comp)), ("ship", Name(booking.Ship))));
            return;
        }

        if (!IsHeldStill(uid, comp, ship))
        {
            Deny(uid, comp, args.Actor, Loc.GetString("drydock-console-ship-moving"));
            return;
        }

        if (IsShipyardGrid(uid, comp, ship))
        {
            Deny(uid, comp, args.Actor, Loc.GetString("drydock-console-own-grid"));
            return;
        }

        if (_timing.CurTime < comp.NextRecord)
            return;

        comp.NextRecord = _timing.CurTime + RecordDelay;
        TryRecordFit(uid, comp, ship, args.Actor);
    }

    /// <summary>
    /// Quotes recording the ship's current fit, or, when the actor was just quoted the same price, charges it and
    /// records. True once recorded. A commanded ship's price rules don't apply, since the price is what covers the parts.
    /// </summary>
    public bool TryRecordFit(EntityUid console, WGDrydockConsoleComponent comp, EntityUid ship, EntityUid actor)
    {
        if (!TryComp<ShipRepairDataComponent>(ship, out var data))
            return Deny(console, comp, actor, Loc.GetString("drydock-record-no-record"));

        // The name on the deed proves nothing, as anyone can share it.
        if (HasComp<ShuttleDeedComponent>(ship) && !_shipAccess.IsOwner(actor, ship))
            return Deny(console, comp, actor, Loc.GetString("drydock-record-not-owner"));

        if (_dockingTubes.IsOut(ship))
            return Deny(console, comp, actor, Loc.GetString("drydock-record-tube-out"));

        // The unpriced list leaves out what a player changed on purpose, such as new flooring or a gun they unbolted.
        if (BuildFreeRepairItems(ship).Count > 0)
            return Deny(console, comp, actor, Loc.GetString("drydock-record-damaged"));

        var fit = SurveyFit(ship, data, comp);
        if (!fit.Changed)
        {
            return Deny(console, comp, actor, fit.Uncovered.Count == 0
                ? Loc.GetString("drydock-record-unchanged")
                : Loc.GetString("drydock-record-only-uncovered", ("parts", NameParts(fit.Uncovered))));
        }

        var price = (int) Math.Min(RepairFee(ship, comp) + fit.Price, int.MaxValue);
        var now = _timing.CurTime;
        if (!_recordOffers.Remove(actor, out var offer)
            || offer.Console != console
            || offer.Ship != ship
            || offer.Price != price
            || offer.Until < now)
        {
            foreach (var (uid, old) in _recordOffers.ToArray())
            {
                if (old.Until < now)
                    _recordOffers.Remove(uid);
            }

            _recordOffers[actor] = new RecordOffer(console, ship, price, now + RecordOfferTime);
            ReportFit(actor, fit, Loc.GetString("drydock-record-offer",
                ("price", price.ToString("N0")), ("seconds", (int) RecordOfferTime.TotalSeconds)));
            return false;
        }

        using var ledgerReason = EntityManager.System<WGBankLedgerSystem>().Reason(WGBankLedgerKind.Purchase, Loc.GetString("wg-bank-ledger-note-drydock"));
        if (!TryCharge(console, comp, actor, price))
            return false;

        data.Chunks = fit.Chunks;
        data.EntityPalette = fit.Palette;
        Dirty(ship, data);

        _adminLog.Add(LogType.Action, LogImpact.Medium,
            $"{ToPrettyString(actor):actor} recorded the current fit of {ToPrettyString(ship):ship} for {price}: {fit.Added.Values.Sum()} parts and {fit.AddedTiles} tiles added, {fit.Moved} parts moved, {fit.Dropped} parts dropped");
        ReportFit(actor, fit, Loc.GetString("drydock-record-done", ("price", price.ToString("N0"))));
        _audio.PlayPvs(comp.ConfirmSound, console);
        UpdateUi(console, comp, true);
        return true;
    }

    /// <summary>A ship's snapshot as it would be taken now, and how it differs from the one it has.</summary>
    private sealed class FitSurvey
    {
        public Dictionary<Vector2i, ShipRepairChunk> Chunks = new();
        public List<EntProtoId> Palette = new();

        /// <summary>Parts added since, by prototype, each to be covered for one rebuild.</summary>
        public readonly Dictionary<string, int> Added = new();

        /// <summary>Parts added since that can't be covered, and stay off the record.</summary>
        public readonly Dictionary<string, int> Uncovered = new();

        public int AddedTiles;
        public int Dropped;

        /// <summary>Recorded parts that now stand or face elsewhere. They cost nothing beyond the fee.</summary>
        public int Moved;

        /// <summary>What covering the additions costs, before the fee.</summary>
        public long Price;

        public bool Changed => Added.Count > 0 || AddedTiles > 0 || Dropped > 0 || Moved > 0;
    }

    /// <summary>Takes the ship's snapshot again without keeping it, and prices what was added since the one it has.</summary>
    private FitSurvey SurveyFit(EntityUid ship, ShipRepairDataComponent data, WGDrydockConsoleComponent comp)
    {
        var chunks = data.Chunks;
        var palette = data.EntityPalette;
        data.Chunks = new Dictionary<Vector2i, ShipRepairChunk>();
        data.EntityPalette = new List<EntProtoId>();
        _shipRepair.GenerateRepairData(ship, wgSend: false);
        var fit = new FitSurvey { Chunks = data.Chunks, Palette = data.EntityPalette };
        data.Chunks = chunks;
        data.EntityPalette = palette;

        var recorded = new Dictionary<NetEntity, ShipRepairEntitySpecifier>();
        var lost = new Dictionary<(string Proto, Vector2i Tile), Stack<ShipRepairEntitySpecifier>>();
        var flooring = new HashSet<int> { _tileDefs[RecordPlating.Id].TileId };
        var entries = 0;
        foreach (var chunk in chunks.Values)
        {
            flooring.UnionWith(chunk.Tiles);
            entries += chunk.Entities.Count;
            foreach (var spec in chunk.Entities.Values)
            {
                if (spec.OriginalEntity is { } original)
                    recorded[original] = spec;

                if (!IsMissing(ship, spec))
                    continue;

                var spot = (palette[spec.ProtoIndex].Id, _hull.TileOf(ship, spec.LocalPosition));
                if (!lost.TryGetValue(spot, out var gone))
                    lost[spot] = gone = new Stack<ShipRepairEntitySpecifier>();
                gone.Push(spec);
            }
        }

        var kept = 0;
        foreach (var (index, chunk) in fit.Chunks)
        {
            SurveyTiles(chunk, chunks.GetValueOrDefault(index), flooring, comp, fit);
            foreach (var (id, spec) in chunk.Entities.ToArray())
            {
                // The part already on record, wherever aboard it stands now, is as covered as it was.
                if (spec.OriginalEntity is { } original && recorded.TryGetValue(original, out var before))
                {
                    spec.WgOnce = before.WgOnce;
                    kept++;
                    if (HasMoved(original, before, spec))
                        fit.Moved++;
                    continue;
                }

                // One built by hand where a recorded part of its kind was lost takes over that part's cover.
                if (lost.TryGetValue((fit.Palette[spec.ProtoIndex].Id, _hull.TileOf(ship, spec.LocalPosition)), out var replaced)
                    && replaced.TryPop(out var old))
                {
                    spec.WgOnce = old.WgOnce;
                    kept++;
                    continue;
                }

                var proto = _prototype.Index<EntityPrototype>(fit.Palette[spec.ProtoIndex].Id);
                if (CoverPrice(comp, proto) is not { } price)
                {
                    chunk.Entities.Remove(id);
                    fit.Uncovered[proto.ID] = fit.Uncovered.GetValueOrDefault(proto.ID) + 1;
                    continue;
                }

                spec.WgOnce = true;
                fit.Added[proto.ID] = fit.Added.GetValueOrDefault(proto.ID) + 1;
                fit.Price += price;
            }
        }

        fit.Dropped = entries - kept;
        return fit;
    }

    /// <summary>Whether a part stands or faces elsewhere than recorded. Guns turn as they aim, so their facing doesn't count.</summary>
    private bool HasMoved(NetEntity part, ShipRepairEntitySpecifier before, ShipRepairEntitySpecifier now)
    {
        return !before.LocalPosition.EqualsApprox(now.LocalPosition, 0.01)
               || !before.Rotation.EqualsApprox(now.Rotation, 0.01) && !HasComp<FireControlRotateComponent>(GetEntity(part));
    }

    /// <summary>
    /// Prices the flooring laid since. A kind the ship's record has none of isn't taken, as a re-laid tile can't be
    /// limited to one rebuild: the old floor stays on record there.
    /// </summary>
    private static void SurveyTiles(ShipRepairChunk chunk, ShipRepairChunk? before, HashSet<int> flooring,
        WGDrydockConsoleComponent comp, FitSurvey fit)
    {
        for (var i = 0; i < chunk.Tiles.Length; i++)
        {
            var old = before?.Tiles[i] ?? Tile.Empty.TypeId;
            if (chunk.Tiles[i] == old || chunk.Tiles[i] == Tile.Empty.TypeId)
                continue;

            if (!flooring.Contains(chunk.Tiles[i]))
            {
                chunk.Tiles[i] = old;
                continue;
            }

            fit.AddedTiles++;
            fit.Price += comp.TilePrice;
        }
    }

    /// <summary>
    /// What covering a part for one rebuild costs: the most a copy of it could be worth, plus labor. That is the largest
    /// of its price times the yard's factor, its construction materials in full and its dearest flatpack. Null for a part
    /// that can't be covered: one that comes back stocked, or one with nothing to price it by. Cable is the exception,
    /// at labor alone, since all it gives up is cable.
    /// </summary>
    public int? CoverPrice(WGDrydockConsoleComponent comp, EntityPrototype proto)
    {
        if (proto.TryComp<VendingMachineComponent>(out _, Factory)
            || proto.TryComp<StorageFillComponent>(out _, Factory)
            || proto.TryComp<EntityTableContainerFillComponent>(out _, Factory))
            return null;

        var worth = Math.Max(_pricing.GetEstimatedPrice(proto) * comp.EntityPriceFactor, MaterialValue(ConstructionMaterials(proto)));
        worth = Math.Max(worth, ListedPrice(proto));
        worth = Math.Max(worth, FlatpackPrices().GetValueOrDefault(proto.ID));
        if (worth <= 0d && !proto.TryComp<CableComponent>(out _, Factory))
            return null;

        return (int) Math.Min(Math.Ceiling(worth) + comp.EntityLabor, int.MaxValue);
    }

    /// <summary>The larger of a prototype's listed and vending prices, or 0.</summary>
    private double ListedPrice(EntityPrototype proto)
    {
        return proto.TryComp<StaticPriceComponent>(out var price, Factory) ? Math.Max(price.Price, price.VendPrice) : 0d;
    }

    /// <summary>The dearest price of each prototype's flatpacks, gathered on first use.</summary>
    private Dictionary<string, double> FlatpackPrices()
    {
        if (_flatpackPrices != null)
            return _flatpackPrices;

        _flatpackPrices = new Dictionary<string, double>();
        foreach (var proto in _prototype.EnumeratePrototypes<EntityPrototype>())
        {
            if (proto.Abstract || !proto.TryComp<FlatpackComponent>(out var flatpack, Factory) || flatpack.Entity is not { } packed)
                continue;

            _flatpackPrices[packed.Id] = Math.Max(_flatpackPrices.GetValueOrDefault(packed.Id), ListedPrice(proto));
        }

        return _flatpackPrices;
    }

    /// <summary>Tells the actor a headline at the cursor, and in chat with what it covers.</summary>
    private void ReportFit(EntityUid actor, FitSurvey fit, string headline)
    {
        _popup.PopupCursor(headline, actor);
        if (!TryComp<ActorComponent>(actor, out var player))
            return;

        var lines = new List<string> { headline };
        if (fit.Added.Count > 0)
            lines.Add(Loc.GetString("drydock-record-added", ("parts", NameParts(fit.Added))));
        if (fit.AddedTiles > 0)
            lines.Add(Loc.GetString("drydock-record-tiles", ("count", fit.AddedTiles)));
        if (fit.Moved > 0)
            lines.Add(Loc.GetString("drydock-record-moved", ("count", fit.Moved)));
        if (fit.Dropped > 0)
            lines.Add(Loc.GetString("drydock-record-dropped", ("count", fit.Dropped)));
        if (fit.Uncovered.Count > 0)
            lines.Add(Loc.GetString("drydock-record-uncovered", ("parts", NameParts(fit.Uncovered))));

        var message = string.Join("\n", lines);
        _chat.ChatMessageToOne(ChatChannel.Server, message, message, EntityUid.Invalid, false, player.PlayerSession.Channel);
    }

    /// <summary>Counted part names, most first, cut short past <see cref="MaxNamedParts"/> kinds.</summary>
    private string NameParts(Dictionary<string, int> parts)
    {
        var names = parts.OrderByDescending(part => part.Value)
            .Take(MaxNamedParts)
            .Select(part => Loc.GetString("drydock-record-part",
                ("count", part.Value), ("name", _prototype.Index<EntityPrototype>(part.Key).Name)))
            .ToList();
        if (parts.Count > MaxNamedParts)
            names.Add(Loc.GetString("drydock-record-more", ("count", parts.Count - MaxNamedParts)));

        return string.Join(", ", names);
    }
}
