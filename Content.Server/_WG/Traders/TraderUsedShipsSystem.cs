using System.Text;
using System.Linq;
using Content.Server._NF.Bank;
using Content.Server._WG.BankLedger;
using Content.Server._NF.Shipyard.Systems;
using Content.Server._Mono.Shipyard;
using Content.Server._WG.Shipyard;
using Content.Server._WG.ShipTiers;
using Content.Shared._Mono.Company;
using Content.Shared._Mono.Traits.Physical;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Server.GameTicking;
using Content.Server.Radio.EntitySystems;
using Content.Shared._NF.Bank;
using Content.Shared._WG.BankLedger;
using Content.Shared._WG.Traders;
using System.Threading.Tasks;
using Robust.Server.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Markdown.Mapping;

namespace Content.Server._WG.Traders;

/// <summary>
/// The used ship salesman: buys ships off customers under a real shipyard console's rules, and
/// sells the round's stock of bought-back hulls back out at a markup.
/// </summary>
public sealed partial class TraderUsedShipsSystem : EntitySystem
{
    [Dependency] private SharedAccessSystem _access = default!;
    [Dependency] private BankSystem _bank = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private ShipyardDirectionSystem _direction = default!;
    [Dependency] private SharedIdCardSystem _idCard = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private GameTicker _gameTicker = default!;
    [Dependency] private RadioSystem _radio = default!;
    [Dependency] private ShipyardSystem _shipyard = default!;
    [Dependency] private TraderSystem _trader = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private UsedShipMarketSystem _market = default!;
    [Dependency] private WGShipTierSystem _shipTiers = default!;

    private float _refreshAccumulator;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<TraderUsedShipsComponent, TraderActionEvent>(OnAction);
        SubscribeLocalEvent<TraderUsedShipsComponent, TraderConfirmedEvent>(OnConfirmed);
        SubscribeLocalEvent<TraderUsedShipsComponent, TraderConversationEndedEvent>(OnConversationEnded);
        SubscribeLocalEvent<TraderUsedShipsComponent, BoundUIClosedEvent>(OnUiClosed);
        SubscribeLocalEvent<TraderUsedShipsComponent, TraderUsedShipBuyMessage>(OnBuy);
        SubscribeLocalEvent<TraderUsedShipsComponent, ShipyardCashPayoutEvent>(OnCashPayout);
        SubscribeLocalEvent<UsedShipListedEvent>(OnListed);
    }

    private void OnAction(Entity<TraderUsedShipsComponent> ent, ref TraderActionEvent args)
    {
        // Any other service taking over means an older quote is dead.
        ent.Comp.AwaitingConfirmation = false;
        ent.Comp.QuotedShip = null;

        if (args.Handled || !TryComp<TraderComponent>(ent, out var trader))
            return;

        var traderEnt = (ent.Owner, trader);

        switch (args.Action)
        {
            case TraderAction.SellShip:
                args.Handled = true;
                QuoteSale(ent, traderEnt, args.Customer);
                return;

            case TraderAction.UsedShips:
                args.Handled = true;
                OpenLot(ent, traderEnt, args.Customer);
                return;
        }
    }

    #region Selling to the salesman

    /// <summary>
    /// Appraises the ship on the customer's deed and asks whether they want that for it.
    /// </summary>
    private void QuoteSale(Entity<TraderUsedShipsComponent> ent, Entity<TraderComponent> trader, EntityUid customer)
    {
        if (!TryGetDeedShip(trader, customer, out var idCard, out var shuttle))
        {
            _trader.SayAndShow(trader, Loc.GetString("trader-used-no-ship"));
            return;
        }

        if (!_shipyard.TryHostConsole(ent.Owner, ent.Comp.Console, out _))
        {
            _trader.SayAndShow(trader, Loc.GetString("trader-cannot-help"));
            return;
        }

        var quote = _shipyard.GetShipResaleValue(ent.Owner, shuttle);
        _shipyard.ClearHostedConsole(ent.Owner);

        ent.Comp.AwaitingConfirmation = true;
        ent.Comp.QuotedShip = shuttle;

        _trader.AskConfirmation(trader, IsVoucherShip(idCard)
            ? Loc.GetString("trader-used-quote-voucher", ("ship", Name(shuttle)))
            : Loc.GetString("trader-used-quote",
                ("amount", BankSystemExtensions.ToSpesoString(quote)),
                ("ship", Name(shuttle))));
    }

    private void OnConfirmed(Entity<TraderUsedShipsComponent> ent, ref TraderConfirmedEvent args)
    {
        if (!ent.Comp.AwaitingConfirmation)
            return;

        ent.Comp.AwaitingConfirmation = false;
        var quoted = ent.Comp.QuotedShip;
        ent.Comp.QuotedShip = null;

        if (!args.Accepted || !TryComp<TraderComponent>(ent, out var trader))
            return;

        var traderEnt = (ent.Owner, trader);
        var customer = args.Customer;

        // The card and the ship can both have moved while the customer was thinking.
        if (!TryGetDeedShip(traderEnt, customer, out var idCard, out var shuttle) || shuttle != quoted)
        {
            _trader.SayAndShow(traderEnt, Loc.GetString("trader-used-no-ship"));
            return;
        }

        // Somebody could have walked a borg aboard while the customer was thinking.
        if (!_shipyard.TryHostConsole(ent.Owner, ent.Comp.Console, out var uiKey))
        {
            _trader.SayAndShow(traderEnt, Loc.GetString("trader-cannot-help"));
            return;
        }

        if (!_trader.TryHoldItem(traderEnt, idCard) || !_shipyard.TryInsertHostedId(ent.Owner, idCard))
        {
            _trader.ReturnHeldItems(traderEnt);
            _shipyard.ClearHostedConsole(ent.Owner);
            _trader.SayAndShow(traderEnt, Loc.GetString("trader-cannot-help"));
            return;
        }

        var voucherShip = IsVoucherShip(idCard);
        var bill = voucherShip ? 0 : _shipyard.GetShipResaleValue(ent.Owner, shuttle);
        var shipName = Name(shuttle);

        // Everything past here is the console's own sale: docking, organics, taxes, the payout.
        var sold = _shipyard.TryHostedSell(ent.Owner, customer, uiKey, idCard, out var refusal);

        _trader.ReturnHeldItems(traderEnt);
        _shipyard.ClearHostedConsole(ent.Owner);

        if (!sold)
        {
            _trader.SayAndShow(traderEnt, refusal == null
                ? Loc.GetString("trader-used-sale-refused")
                : Loc.GetString("trader-used-sale-refused-reason", ("reason", refusal)));
            return;
        }

        PrintSaleReceipt(traderEnt, customer, shipName, bill);
        if (voucherShip)
        {
            _trader.SayAndShow(traderEnt, Loc.GetString("trader-used-sale-done-voucher"));
            return;
        }

        _trader.SayAndShow(traderEnt, Loc.GetString(
            HasComp<IronmanComponent>(customer) ? "trader-used-sale-done-cash" : "trader-used-sale-done",
            ("amount", BankSystemExtensions.ToSpesoString(bill))));
    }

    /// <summary>
    /// An Ironman seller is paid in cash, which goes on the counter like any other change.
    /// </summary>
    private void OnCashPayout(Entity<TraderUsedShipsComponent> ent, ref ShipyardCashPayoutEvent args)
    {
        if (args.Handled || !TryComp<TraderComponent>(ent, out var trader))
            return;

        _trader.GiveChange((ent.Owner, trader), args.Amount);
        args.Handled = true;
    }

    /// <summary>A ship given out on a voucher goes back for nothing.</summary>
    private bool IsVoucherShip(EntityUid idCard)
    {
        return CompOrNull<ShuttleDeedComponent>(idCard)?.PurchasedWithVoucher == true;
    }

    /// <summary>
    /// A voucher with a deed on the counter, otherwise the customer's own deed card, and the ship it points at.
    /// </summary>
    private bool TryGetDeedShip(Entity<TraderComponent> trader, EntityUid customer, out EntityUid idCard, out EntityUid shuttle)
    {
        shuttle = default;

        // Vouchers carry no owner: whoever put one down is giving its ship back.
        if (_trader.TryGetZoneVoucher(trader, out idCard) && _shipyard.TryGetDeedShip(idCard, out shuttle))
            return true;

        if (!_trader.TryGetZoneId(trader, customer, out idCard, out var wrongOwner))
        {
            if (wrongOwner)
                _trader.SayAndShow(trader, Loc.GetString("trader-not-your-id"));

            return false;
        }

        return _shipyard.TryGetDeedShip(idCard, out shuttle);
    }

    #endregion

    #region Buying off the lot

    /// <summary>
    /// The lot is free to look at; the card and the money are only wanted at the point of sale. The
    /// conversation window stays up alongside it, the way the shop's does, because that is where the
    /// salesman answers a refused purchase.
    /// </summary>
    private void OpenLot(Entity<TraderUsedShipsComponent> ent, Entity<TraderComponent> trader, EntityUid customer)
    {
        _ui.TryOpenUi(ent.Owner, TraderUiKey.UsedShips, customer);
        UpdateState(ent, trader, customer);
    }

    private void OnUiClosed(Entity<TraderUsedShipsComponent> ent, ref BoundUIClosedEvent args)
    {
        if (args.UiKey is not TraderUiKey.UsedShips)
            return;

        if (!TryComp<TraderComponent>(ent, out var trader) || trader.Customer != args.Actor)
            return;

        _trader.EndConversation((ent.Owner, trader));
    }

    private void OnConversationEnded(Entity<TraderUsedShipsComponent> ent, ref TraderConversationEndedEvent args)
    {
        ent.Comp.AwaitingConfirmation = false;
        ent.Comp.QuotedShip = null;
        _shipyard.ClearHostedConsole(ent.Owner);
        // A purchase still being prepared was the ended conversation's; it must not go through for the next customer.
        _wgPendingBuys.Remove(ent);
    }

    private void OnBuy(Entity<TraderUsedShipsComponent> ent, ref TraderUsedShipBuyMessage args)
    {
        if (!TryComp<TraderComponent>(ent, out var trader) || trader.Customer != args.Actor)
            return;

        var traderEnt = (ent.Owner, trader);
        if (_trader.TurnAway(traderEnt, args.Actor))
            return;

        _trader.NoteInput(traderEnt);

        if (!_market.TryGetAvailableListing(args.Listing, out var listing))
        {
            _trader.SayAndShow(traderEnt, Loc.GetString("trader-used-gone"));
            UpdateState(ent, traderEnt, args.Actor);
            return;
        }

        if (_market.GetStation(ent.Owner) is not { } station)
        {
            _trader.SayAndShow(traderEnt, Loc.GetString("trader-cannot-help"));
            return;
        }

        // Same rule the console has: one ship per card.
        if (!_trader.TryGetZoneId(traderEnt, args.Actor, out var idCard, out var wrongOwner))
        {
            _trader.SayAndShow(traderEnt, wrongOwner
                ? Loc.GetString("trader-not-your-id")
                : Loc.GetString("trader-request-item", ("thing", Loc.GetString("trader-thing-id"))));
            return;
        }

        if (_shipyard.HasDeed(idCard))
        {
            _trader.SayAndShow(traderEnt, Loc.GetString("shipyard-console-already-deeded"));
            return;
        }

        // The deed needs a player behind the customer; find out before anything changes hands.
        if (!TryComp<ActorComponent>(args.Actor, out var actor) || actor.PlayerSession is not { } session)
        {
            _trader.SayAndShow(traderEnt, Loc.GetString("trader-used-no-session"));
            return;
        }

        if (listing.DesignId is { } hull
            && EntityManager.System<Content.Server._WG.Contracts.WGContractSystem>().HullLocked(args.Actor, hull.Id) is { } reason)
        {
            _trader.SayAndShow(traderEnt, reason);
            return;
        }

        // The hull's YAML is parsed off the main thread first, and the purchase runs again from the top once it is.
        if (WGDeferBuy(ent, traderEnt, args, listing))
            return;

        // Fetched before it is paid for: a hull that will not come out of the yard costs nothing,
        // and nobody's cash has to be handed back as change it did not arrive as.
        var parsed = _wgParsedListing is { } ready && ready.Id == listing.Id ? ready.Data : null;
        _wgParsedListing = null;
        if (!_market.TryLoadListing(listing, station, out var shuttle, parsed))
        {
            _trader.SayAndShow(traderEnt, Loc.GetString("trader-used-load-failed"));
            return;
        }

        // A used capital still takes one of its faction's capital slots, or selling and buying back would dodge the cap.
        if (listing.DesignId is { } design
            && !_shipTiers.TryApproveCapital(shuttle.Value, design.Id, CompOrNull<CompanyComponent>(args.Actor)?.CompanyName.Id,
                true, out var capReason))
        {
            QueueDel(shuttle.Value);
            _trader.SayAndShow(traderEnt, Loc.GetString(capReason));
            return;
        }

        // Counter cash first, the bank for the rest; an Ironman's frozen account refuses and the cash stays put.
        bool paid;
        using (EntityManager.System<WGBankLedgerSystem>().Reason(WGBankLedgerKind.Purchase, listing.ShipName))
            paid = _trader.TryTakePayment(traderEnt, args.Actor, listing.Price);

        if (!paid)
        {
            QueueDel(shuttle.Value);
            return;
        }

        if (!AssignDeed(shuttle.Value, idCard, session, listing))
        {
            // Paid but not deeded: scrap the hull, keep the listing and give the money back. An Ironman
            // could never draw it out of the bank again, so theirs goes back on the counter.
            QueueDel(shuttle.Value);
            if (HasComp<IronmanComponent>(args.Actor))
            {
                _trader.GiveChange(traderEnt, listing.Price);
                _trader.SayAndShow(traderEnt, Loc.GetString("trader-used-deed-failed-cash"));
            }
            else
            {
                using (EntityManager.System<WGBankLedgerSystem>().Reason(WGBankLedgerKind.Refund, Loc.GetString("wg-bank-ledger-note-used-ship")))
                    _bank.TryBankDeposit(args.Actor, listing.Price, tax: false);
                _trader.SayAndShow(traderEnt, Loc.GetString("trader-used-deed-failed"));
            }

            UpdateState(ent, traderEnt, args.Actor);
            return;
        }

        _market.RemoveListing(listing);
        GrantConsolePerks(ent, idCard, args.Actor);

        PrintPurchaseReceipt(traderEnt, args.Actor, listing);
        var sold = Loc.GetString("trader-used-sold", ("ship", listing.ShipName));
        _trader.SayAndShow(traderEnt, sold);
        _trader.Say(traderEnt, sold);
        _radio.SendRadioMessage(ent.Owner, Loc.GetString("shipyard-console-docking",
            ("owner", Name(args.Actor)), ("vessel", listing.ShipName)), ent.Comp.RadioChannel, ent.Owner);
        _direction.SendShipDirectionMessage(args.Actor, shuttle.Value);
        UpdateState(ent, traderEnt, args.Actor);
    }

    /// <summary>
    /// What the console this salesman stands in for would put on the buyer's card: the access levels
    /// the ship's own doors expect, and the job title.
    /// </summary>
    private void GrantConsolePerks(Entity<TraderUsedShipsComponent> ent, EntityUid idCard, EntityUid buyer)
    {
        if (!_proto.TryIndex(ent.Comp.Console, out var consoleProto)
            || !consoleProto.TryComp<ShipyardConsoleComponent>(out var console, EntityManager.ComponentFactory))
        {
            return;
        }

        if (console.NewAccessLevels.Count > 0 && TryComp<AccessComponent>(idCard, out var access))
        {
            var tags = access.Tags.ToList();
            tags.AddRange(console.NewAccessLevels);
            _access.TrySetTags(idCard, tags, access);
        }

        if (!string.IsNullOrEmpty(console.NewJobTitle) && !EntityManager.System<Content.Server._WG.Roles.CustomJobTitleSystem>().HasCustomTitle(buyer))
            _idCard.TryChangeJobTitle(idCard, console.NewJobTitle, player: buyer);
    }

    /// <summary>
    /// Registers the loaded hull to the buyer exactly as a fresh purchase would, keeping its name.
    /// </summary>
    public bool AssignDeed(EntityUid shuttle, EntityUid idCard, ICommonSession buyer, UsedShipListing listing)
    {
        if (!_shipyard.TryAssignDeed(shuttle, idCard, buyer, _market.GetDesign(listing), listing.ShipName))
            return false;
        EntityManager.System<Content.Server._WG.Companies.WGCompanySystem>().MarkBoughtShip(shuttle, idCard);
        // The lot sells far under list, so a chop shop goes by what was paid here.
        EnsureComp<Content.Server._WG.Drydock.WGChopShareComponent>(shuttle).LotPrice = listing.Price;
        return true;
    }

    private void UpdateState(Entity<TraderUsedShipsComponent> ent, Entity<TraderComponent> trader, EntityUid customer)
    {
        var entries = new List<TraderUsedShipEntry>();
        foreach (var listing in _market.GetAvailable())
        {
            entries.Add(new TraderUsedShipEntry(listing.Id, listing.ShipName, listing.DesignName,
                listing.SellerName, listing.Price));
        }

        string? idName = null;
        if (_trader.TryGetZoneId(trader, customer, out var idCard, out _))
            idName = Name(idCard);

        _ui.SetUiState(ent.Owner, TraderUiKey.UsedShips,
            new TraderUsedShipsState(entries, _trader.GetZoneCash(trader), idName, _trader.GetBalance(customer)));
    }

    #endregion

    /// <summary>A purchase waiting for its listing's YAML to be parsed, to run again as it came in once it is.</summary>
    private sealed record WGPendingBuy(TraderUsedShipBuyMessage Message, int ListingId, Task<MappingDataNode?> Parsing);

    private readonly Dictionary<EntityUid, WGPendingBuy> _wgPendingBuys = new();
    private readonly List<EntityUid> _wgParsedTraders = new();

    /// <summary>The parsed listing a purchase running again loads in place of reading its text.</summary>
    private (int Id, MappingDataNode Data)? _wgParsedListing;

    /// <summary>
    /// Whether a purchase waits for its listing to be parsed. If so it has returned; it runs again from the top once the
    /// parse is done, so the listing, the card and the money are all checked again then.
    /// </summary>
    private bool WGDeferBuy(Entity<TraderUsedShipsComponent> ent, Entity<TraderComponent> trader,
        TraderUsedShipBuyMessage args, UsedShipListing listing)
    {
        if (!_cfg.GetCVar(WGShipyardCVars.AsyncPurchase) || _wgParsedListing is { } ready && ready.Id == listing.Id)
            return false;

        if (_wgPendingBuys.ContainsKey(ent))
        {
            _trader.SayAndShow(trader, Loc.GetString("wg-trader-used-preparing-busy"));
            return true;
        }

        _wgPendingBuys[ent] = new WGPendingBuy(args, listing.Id, listing.ParseAsync());
        _trader.SayAndShow(trader, Loc.GetString("wg-trader-used-preparing"));
        return true;
    }

    /// <summary>Runs again each purchase whose listing is parsed, with the parsed listing at hand.</summary>
    private void WGFinishBuys()
    {
        if (_wgPendingBuys.Count == 0)
            return;

        _wgParsedTraders.Clear();
        foreach (var (uid, pending) in _wgPendingBuys)
        {
            if (pending.Parsing.IsCompleted)
                _wgParsedTraders.Add(uid);
        }

        foreach (var uid in _wgParsedTraders)
        {
            if (!_wgPendingBuys.Remove(uid, out var pending) || !TryComp<TraderUsedShipsComponent>(uid, out var used))
                continue;

            // Completed by now, so reading it doesn't wait.
            if (!pending.Parsing.IsCompletedSuccessfully || pending.Parsing.GetAwaiter().GetResult() is not { } data)
            {
                Log.Error($"Could not read used ship listing {pending.ListingId} at {ToPrettyString(uid)}: {pending.Parsing.Exception?.InnerException}");
                if (TryComp<TraderComponent>(uid, out var trader))
                    _trader.SayAndShow((uid, trader), Loc.GetString("trader-used-load-failed"));
                continue;
            }

            _wgParsedListing = (pending.ListingId, data);
            try
            {
                var message = pending.Message;
                OnBuy((uid, used), ref message);
            }
            finally
            {
                _wgParsedListing = null;
            }
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        WGFinishBuys();

        _refreshAccumulator += frameTime;
        if (_refreshAccumulator < 1f)
            return;

        _refreshAccumulator = 0f;

        // What is on the table changes while the lot is open, and the footer has to keep up.
        var query = EntityQueryEnumerator<TraderUsedShipsComponent, TraderComponent>();
        while (query.MoveNext(out var uid, out var used, out var trader))
        {
            if (trader.Customer is not { } customer)
                continue;

            if (!_ui.IsUiOpen((uid, null), TraderUiKey.UsedShips, customer))
                continue;

            UpdateState((uid, used), (uid, trader), customer);
        }
    }

    /// <summary>
    /// Every salesman calls out a fresh arrival on the lot, out loud and on the traffic channel.
    /// </summary>
    private void OnListed(ref UsedShipListedEvent args)
    {
        var line = Loc.GetString("trader-used-new-stock",
            ("ship", args.Listing.ShipName),
            ("design", args.Listing.DesignName),
            ("price", BankSystemExtensions.ToSpesoString(args.Listing.Price)));

        var query = EntityQueryEnumerator<TraderUsedShipsComponent, TraderComponent>();
        while (query.MoveNext(out var uid, out var used, out var trader))
        {
            _trader.Say((uid, trader), line);
            _radio.SendRadioMessage(uid, line, used.RadioChannel, uid);
        }
    }

    #region Receipts

    private void PrintSaleReceipt(Entity<TraderComponent> trader, EntityUid customer, string ship, int amount)
    {
        var body = new StringBuilder();
        body.AppendLine(Loc.GetString("trader-used-sale-receipt-header",
            ("trader", Name(trader)),
            ("seller", Name(customer)),
            ("time", _gameTicker.RoundDuration().ToString("hh\\:mm\\:ss"))));
        body.AppendLine(Loc.GetString("trader-used-sale-receipt-line",
            ("ship", ship),
            ("amount", BankSystemExtensions.ToSpesoString(amount))));

        _trader.PrintReceipt(trader, Loc.GetString("trader-used-sale-receipt-name"), body.ToString());
    }

    private void PrintPurchaseReceipt(Entity<TraderComponent> trader, EntityUid customer, UsedShipListing listing)
    {
        var body = new StringBuilder();
        body.AppendLine(Loc.GetString("trader-used-buy-receipt-header",
            ("trader", Name(trader)),
            ("customer", Name(customer)),
            ("time", _gameTicker.RoundDuration().ToString("hh\\:mm\\:ss"))));
        body.AppendLine(Loc.GetString("trader-used-buy-receipt-line",
            ("ship", listing.ShipName),
            ("design", listing.DesignName),
            ("seller", listing.SellerName),
            ("price", BankSystemExtensions.ToSpesoString(listing.Price))));

        _trader.PrintReceipt(trader, Loc.GetString("trader-used-buy-receipt-name"), body.ToString());
    }

    #endregion
}
