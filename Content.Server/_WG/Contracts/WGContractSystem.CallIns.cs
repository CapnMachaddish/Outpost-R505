using System.Linq;
using Content.Server._WG.Encounters;
using Content.Server._WG.PlanetWarrants;
using Content.Server._WG.ShipCommand;
using Content.Server._WG.TradeGoods.Systems;
using Content.Server.Shuttles.Components;
using Content.Shared._NF.Bank.Components;
using Content.Shared._Mono.Company;
using Content.Shared._WG.BankLedger;
using Content.Shared._WG.Contracts;
using Content.Shared._WG.Drydock;
using Content.Shared.Database;
using Content.Shared.Examine;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Stacks;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Spawners;

namespace Content.Server._WG.Contracts;

/// <summary>Call-ins: what a contractor does for favours, standing or both, limited per shift. Handed gear resells for nothing.</summary>
public sealed partial class WGContractSystem
{
    [Dependency] private WGShipServiceSystem _shipServices = default!;
    [Dependency] private WGTradeMarketSystem _market = default!;
    [Dependency] private WGMarketCartridgeSystem _marketApp = default!;
    [Dependency] private WGPlanetWarrantSystem _warrants = default!;
    [Dependency] private LazyParts.WGLazyPartsSystem _lazyParts = default!;
    [Dependency] private Content.Server._NF.Shipyard.Systems.ShipyardSystem _shipyard = default!;
    [Dependency] private Content.Server._Mono.Shipyard.ShipyardDirectionSystem _shipDirections = default!;

    /// <summary>How far from the caller a supply pod lands, in tiles.</summary>
    private const int CallInPodMin = 3;
    private const int CallInPodMax = 8;

    /// <summary>Times each character has asked for each call-in this round.</summary>
    private readonly Dictionary<(WGContractHolder, string), int> _callIns = new();

    private void InitializeCallIns()
    {
        SubscribeLocalEvent<WGContractLoanComponent, ExaminedEvent>(OnLoanExamined);
        SubscribeLocalEvent<WGContractLoanComponent, WGFlatpackUnpackedEvent>(OnLoanUnpacked);
        SubscribeLocalEvent<WGContractLoanComponent, Content.Server._WG.VehicleShop.WGVehicleBeaconOpenedEvent>(OnLoanBeaconOpened);
        SubscribeLocalEvent<WGContractLoanComponent, TimedDespawnEvent>(OnLoanReturned);
        SubscribeLocalEvent<WGContractLoanComponent, ComponentShutdown>(OnLoanGone);
        SubscribeLocalEvent<WGContractRecallBeaconComponent, Content.Shared.Interaction.Events.UseInHandEvent>(OnRecallUsed);
    }

    /// <summary>A lent vehicle beacon's vehicle is lent for what time the beacon had left.</summary>
    private void OnLoanBeaconOpened(Entity<WGContractLoanComponent> ent, ref Content.Server._WG.VehicleShop.WGVehicleBeaconOpenedEvent args)
    {
        var left = (float) (ent.Comp.Until - _timing.CurTime).TotalMinutes;
        Lend(args.Vehicle, Math.Max(1f, left));
    }

    /// <summary>Sets a recall beacon off, or calls it off if it is already counting down.</summary>
    private void OnRecallUsed(Entity<WGContractRecallBeaconComponent> ent, ref Content.Shared.Interaction.Events.UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (ent.Comp.ArmedBy != null)
        {
            ent.Comp.ArmedBy = null;
            _popup.PopupEntity(Loc.GetString("wg-contract-recall-cancelled"), args.User, args.User);
            return;
        }

        ent.Comp.ArmedBy = args.User;
        ent.Comp.ArmedUntil = _timing.CurTime + TimeSpan.FromSeconds(ent.Comp.Delay);
        _popup.PopupEntity(Loc.GetString("wg-contract-recall-armed", ("seconds", (int) ent.Comp.Delay)), args.User, args.User);
    }

    /// <summary>Recalls whoever set off a beacon once its countdown ends, if they still hold it and live; then it is spent.</summary>
    private void UpdateRecalls(TimeSpan now)
    {
        var beacons = EntityQueryEnumerator<WGContractRecallBeaconComponent>();
        while (beacons.MoveNext(out var uid, out var beacon))
        {
            if (beacon.ArmedBy is not { } user || now < beacon.ArmedUntil)
                continue;

            beacon.ArmedBy = null;
            if (TerminatingOrDeleted(user) || !_hands.IsHolding(user, uid) || _mobState.IsDead(user))
                continue;

            if (!ContractorHomes().TryGetValue(beacon.Contractor, out var home) || Anchor(home) is not { } at)
            {
                _popup.PopupEntity(Loc.GetString("wg-contract-recall-nowhere"), user, user);
                continue;
            }

            // Out of any locker, bag or seat first, so no container is left holding someone who has gone.
            for (var depth = 0; depth < 4 && _containers.IsEntityInContainer(user); depth++)
            {
                _containers.TryRemoveFromContainer(user, force: true);
            }

            if (_containers.IsEntityInContainer(user))
            {
                _popup.PopupEntity(Loc.GetString("wg-contract-recall-contained"), user, user);
                continue;
            }

            _transform.SetCoordinates(user, at);
            _transform.AttachToGridOrMap(user);
            _popup.PopupEntity(Loc.GetString("wg-contract-recall-done", ("station", StationName(home))), user, user);
            _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(user):player} was recalled to {ToPrettyString(home)} by a contractor's beacon");
            QueueDel(uid);
        }
    }

    /// <summary>Why a character can't ask for a call-in now, or null if they can.</summary>
    private string? CallInLocked(WGContractHolder holder, EntityUid? mob, WGContractCallInPrototype callIn)
    {
        if (SideRefusal() is { } refusal)
            return refusal;

        var contractor = _proto.Index(callIn.Contractor);
        if (contractor.Companies.Count > 0
            && (mob is not { } body || CompOrNull<CompanyComponent>(body)?.CompanyName.Id is not { } company
                || !contractor.Companies.Any(c => c.Id == company)))
            return Loc.GetString("wg-contract-locked-company", ("contractor", Loc.GetString(contractor.Name)));

        if (callIn.Story is { } story && !StoryFinished(holder, story))
            return Loc.GetString("wg-contract-callin-locked-story", ("story", Loc.GetString(_proto.Index(story).Name)));

        var standing = Standing(holder, callIn.Contractor);
        if (standing < callIn.From)
            return Loc.GetString("wg-contract-callin-locked-rank", ("rank", Loc.GetString(RankName(RankOf(callIn.From)))));

        if (callIn.Effect is WGContractCallInHiddenMarket && mob is { } viewer && _marketApp.SeesUnderground(viewer))
            return Loc.GetString("wg-contract-callin-locked-sees-hidden");

        if (_callIns.GetValueOrDefault((holder, callIn.ID)) >= callIn.PerShift)
            return Loc.GetString("wg-contract-callin-locked-used", ("count", callIn.PerShift));

        if (Favours(holder, callIn.Contractor) < callIn.Favours)
            return Loc.GetString("wg-contract-callin-locked-favours", ("count", callIn.Favours));

        // Standing paid for a favour never takes it below neutral.
        if (callIn.Standing > 0 && standing - callIn.Standing < 0)
            return Loc.GetString("wg-contract-callin-locked-standing", ("points", callIn.Standing));

        if (callIn.Thalers > 0 && mob is { } buyer && (CompOrNull<BankAccountComponent>(buyer)?.Balance ?? 0) < CallInPrice(holder, callIn))
            return Loc.GetString("wg-contract-callin-locked-thalers", ("pay", CallInPrice(holder, callIn)));

        return null;
    }

    /// <summary>What a call-in costs a character in thalers: its price less their rank's discount with the contractor.</summary>
    private int CallInPrice(WGContractHolder holder, WGContractCallInPrototype callIn)
    {
        var discount = Math.Max(0f, RankWith(holder, callIn.Contractor).Discount);
        return (int) MathF.Round(callIn.Thalers * (1f - discount));
    }

    /// <summary>Asks a contractor for a call-in for the character a mob plays. Returns why not, or null once done and paid for.</summary>
    public string? TryCallIn(EntityUid mob, string id)
    {
        if (HolderOf(mob) is not { } holder)
            return Loc.GetString("wg-contract-locked-no-character");

        if (!_proto.TryIndex<WGContractCallInPrototype>(id, out var callIn))
            return Loc.GetString("wg-contract-error-gone");

        if (CallInLocked(holder, mob, callIn) is { } locked)
            return locked;

        var contractor = callIn.Contractor.Id;
        var price = CallInPrice(holder, callIn);
        using var ledgerReason = _bankLedger.Reason(WGBankLedgerKind.Contract, Loc.GetString(callIn.Name));
        if (price > 0 && !_bank.TryBankWithdraw(mob, price))
            return Loc.GetString("wg-contract-callin-locked-thalers", ("pay", price));

        var error = callIn.Effect switch
        {
            WGContractCallInGive give => GiveCallIn(holder, mob, contractor, give),
            WGContractCallInPay pay => _bank.TryBankDeposit(mob, pay.Amount) ? null : Loc.GetString("wg-contract-callin-no-account"),
            WGContractCallInDropPod pod => DropCallIn(holder, mob, pod),
            WGContractCallInPost post => PostCallIn(holder, contractor, post),
            WGContractCallInRaise raise => RaiseCallIn(holder, contractor, raise),
            WGContractCallInCommend => CommendCallIn(holder, contractor),
            WGContractCallInHiddenMarket look => HiddenMarketCallIn(holder, mob, look),
            WGContractCallInExchange exchange => ExchangeCallIn(mob, exchange),
            WGContractCallInEscort escort => EscortCallIn(holder, mob, escort),
            WGContractCallInMarketTip tip => MarketTipCallIn(holder, mob, tip),
            WGContractCallInImportLicence licence => ImportLicenceCallIn(holder, mob, licence),
            WGContractCallInWarrants => WarrantsCallIn(holder, mob),
            WGContractCallInLoaner loaner => LoanerCallIn(holder, mob, loaner),
            _ => Loc.GetString("wg-contract-error-gone"),
        };
        if (error != null)
        {
            // Nothing is kept for something that couldn't be done.
            if (price > 0)
                _bank.TryBankDeposit(mob, price);
            return error;
        }

        var name = Loc.GetString(callIn.Name);
        _callIns[(holder, callIn.ID)] = _callIns.GetValueOrDefault((holder, callIn.ID)) + 1;
        if (callIn.Favours > 0)
            SpendFavour(holder, contractor, $"call-in {callIn.ID}", callIn.Favours);
        if (callIn.Standing > 0)
            AddStanding(holder, contractor, -callIn.Standing, Loc.GetString("wg-contract-ledger-call-in", ("name", name)), keepRun: true);

        _adminLog.Add(LogType.Action, LogImpact.Low,
            $"{ToPrettyString(mob):player} called in {callIn.ID} with {contractor} for {callIn.Favours} favours, {callIn.Standing} standing and {price} thalers");
        Tell(holder, Loc.GetString("wg-contract-callin-done", ("name", name),
            ("contractor", Loc.GetString(_proto.Index(callIn.Contractor).Name))));
        _dirty = true;
        return null;
    }

    /// <summary>Hands over a call-in's items, lent, named or bound as set, each marked to resell for nothing.</summary>
    private string? GiveCallIn(WGContractHolder holder, EntityUid mob, string contractor, WGContractCallInGive give)
    {
        var at = Transform(mob).Coordinates;
        var name = Loc.GetString(_proto.Index<WGContractorPrototype>(contractor).Name);
        foreach (var item in give.Items)
        {
            foreach (var spawned in SpawnCallInItems(item, at))
            {
                if (item.Name is { } rename)
                    _meta.SetEntityName(spawned, Loc.GetString(rename, ("contractor", name)));
                if (item.Description is { } describe)
                    _meta.SetEntityDescription(spawned, Loc.GetString(describe, ("contractor", name)));
                if (item.Bind && TryComp<WGContractChitComponent>(spawned, out var chit))
                {
                    chit.Contractor = contractor;
                    chit.Holder = holder;
                }

                if (TryComp<WGContractRecallBeaconComponent>(spawned, out var beacon))
                    beacon.Contractor = contractor;

                if (item.LoanMinutes > 0)
                    Lend(spawned, item.LoanMinutes);

                _hands.PickupOrDrop(mob, spawned);
            }
        }

        return null;
    }

    /// <summary>Takes scrip of one faction from the caller's hands and hands them another's.</summary>
    private string? ExchangeCallIn(EntityUid mob, WGContractCallInExchange exchange)
    {
        var target = _proto.Index(exchange.To).TryComp<StackComponent>(out var toStack, EntityManager.ComponentFactory)
            ? toStack.StackTypeId
            : null;
        foreach (var held in _hands.EnumerateHeld(mob))
        {
            if (!TryComp<StackComponent>(held, out var stack) || stack.StackTypeId == target
                || !exchange.From.Any(from => from.Id == stack.StackTypeId) || stack.Count < exchange.Take)
                continue;

            // Scrip handed over by a favour resells for nothing, and what it is exchanged for resells for no more.
            var taken = _pricing.GetPrice(held, includeContents: false) * exchange.Take / stack.Count;
            var bargain = HasComp<WGBargainComponent>(held);
            _stacks.Use(held, exchange.Take, stack);
            var given = _stacks.SpawnMultiple(exchange.To.Id, exchange.Give, Transform(mob).Coordinates).ToList();
            var worth = given.Sum(paid => _pricing.GetPrice(paid));
            foreach (var paid in given)
            {
                if (bargain && worth > 0)
                {
                    var price = _pricing.GetPrice(paid);
                    _shipServices.MarkBargainGoods(paid, price, price * Math.Min(1.0, taken / worth));
                }

                _hands.PickupOrDrop(mob, paid);
            }

            return null;
        }

        return Loc.GetString("wg-contract-callin-exchange-none", ("count", exchange.Take));
    }

    /// <summary>Sends a friendly wing to escort the caller's ship, which must be a ship in open space.</summary>
    private string? EscortCallIn(WGContractHolder holder, EntityUid mob, WGContractCallInEscort escort)
    {
        // A bought ship is usually a station of its own, so only a contractor's station is turned down.
        if (Transform(mob).GridUid is not { } ship || !FlyableShip(ship) || WorldGround(mob) != null
            || !_proto.TryIndex(escort.Encounter, out var encounter))
            return Loc.GetString("wg-contract-callin-escort-no-ship");

        var at = _transform.GetMapCoordinates(ship);
        var origin = new MapCoordinates(at.Position + _random.NextAngle().ToVec() * escort.Distance, at.MapId);
        // The wing escorts the caller's ship, not whichever crewed ship is nearest where it arrives.
        if (!_encounters.TrySpawn(encounter, origin, out _, offBudget: true, prey: ship))
            return Loc.GetString("wg-contract-callin-escort-no-ship");

        Tell(holder, Loc.GetString("wg-contract-callin-escort-coming", ("ship", Name(ship))));
        return null;
    }

    /// <summary>Tells the caller the best sales in the sector right now, as the Market app would show them.</summary>
    private string? MarketTipCallIn(WGContractHolder holder, EntityUid mob, WGContractCallInMarketTip tip)
    {
        var best = _marketApp.BestSales(mob, tip.Count);
        if (best.Count == 0)
            return Loc.GetString("wg-contract-callin-tip-none");

        Tell(holder, Loc.GetString("wg-contract-callin-tip", ("count", best.Count)));
        foreach (var (good, station, amount) in best)
        {
            Tell(holder, Loc.GetString("wg-contract-callin-tip-line", ("good", good), ("station", station), ("pay", amount)));
        }

        return null;
    }

    /// <summary>Lets the caller take more capped goods (luxuries) from each station's vendors, for a while or the shift.</summary>
    private string? ImportLicenceCallIn(WGContractHolder holder, EntityUid mob, WGContractCallInImportLicence licence)
    {
        var until = licence.Minutes > 0 ? _timing.CurTime + TimeSpan.FromMinutes(licence.Minutes) : TimeSpan.MaxValue;
        _market.GrantBuyerCapBonus(mob, licence.Extra, until);
        Tell(holder, Loc.GetString("wg-contract-callin-licence-granted", ("count", licence.Extra)));
        return null;
    }

    /// <summary>Lends the caller a shuttle, docked at the station they stand on.</summary>
    private string? LoanerCallIn(WGContractHolder holder, EntityUid mob, WGContractCallInLoaner loaner)
    {
        if (_station.GetOwningStation(mob) is not { } station || !HasComp<Content.Shared.Station.Components.StationDataComponent>(station)
            || !_proto.TryIndex<Content.Shared._NF.Shipyard.Prototypes.VesselPrototype>(loaner.Vessel, out var vessel)
            || !_shipyard.TryPurchaseShuttle(station, vessel.ShuttlePath, out var shuttle))
            return Loc.GetString("wg-contract-callin-loaner-none");

        var loan = EnsureComp<WGContractLoanerComponent>(shuttle.Value);
        loan.Until = _timing.CurTime + TimeSpan.FromMinutes(loaner.Minutes);
        loan.Holder = holder;
        loan.Station = station;
        // A loaner's contents don't resell, and whatever is carried off goes back with it.
        var aboard = Transform(shuttle.Value).ChildEnumerator;
        while (aboard.MoveNext(out var fitting))
        {
            _shipServices.MarkBargainGoods(fitting, _pricing.GetPrice(fitting), 0);
            loan.Fittings.Add(fitting);
            CollectLentParts(fitting, loan.Fittings);
        }

        // The grid still has its file's name, so the loan takes the hull's: the borrower has to tell it from other ships.
        _meta.SetEntityName(shuttle.Value, Loc.GetString("wg-contract-loan-name", ("name", vessel.Name)));
        // With no free dock it is left floating nearby.
        var line = IsDocked(shuttle.Value) ? "wg-contract-callin-loaner-docked" : "wg-contract-callin-loaner-adrift";
        Tell(holder, Loc.GetString(line, ("ship", Name(shuttle.Value)), ("station", StationName(station)),
            ("minutes", (int) loaner.Minutes)));
        _shipDirections.SendShipDirectionMessage(mob, shuttle.Value);
        _adminLog.Add(LogType.Action, LogImpact.Medium, $"{ToPrettyString(mob):player} borrowed the loaner {ToPrettyString(shuttle.Value)}");
        return null;
    }

    /// <summary>Whether any of a grid's docking ports is docked.</summary>
    private bool IsDocked(EntityUid grid)
    {
        var parts = Transform(grid).ChildEnumerator;
        while (parts.MoveNext(out var part))
        {
            if (TryComp<DockingComponent>(part, out var dock) && dock.DockedWith != null)
                return true;
        }

        return false;
    }

    /// <summary>How long past its time a loaner waits for its people to leave before it is taken back regardless.</summary>
    private static readonly TimeSpan LoanerGrace = TimeSpan.FromMinutes(15);

    /// <summary>Returns overdue loaners once empty; past the grace, anyone aboard is set down at the lending station.</summary>
    private void UpdateLoaners(TimeSpan now)
    {
        var loaners = EntityQueryEnumerator<WGContractLoanerComponent>();
        while (loaners.MoveNext(out var grid, out var loan))
        {
            if (now < loan.Until)
                continue;

            var aboard = new List<EntityUid>();
            var minds = EntityQueryEnumerator<Content.Shared.Mind.Components.MindContainerComponent, TransformComponent>();
            while (minds.MoveNext(out var body, out var mind, out var xform))
            {
                // Observers drifting over it don't hold it back, and aren't set down anywhere.
                if (mind.HasMind && xform.GridUid == grid && !HasComp<Content.Shared.Ghost.GhostComponent>(body))
                    aboard.Add(body);
            }

            if (aboard.Count > 0 && now < loan.Until + LoanerGrace)
            {
                if (!loan.Warned)
                    Tell(loan.Holder, Loc.GetString("wg-contract-callin-loaner-due", ("ship", Name(grid))));
                loan.Warned = true;
                continue;
            }

            // Every body goes ashore, out of containers first, so none is deleted with the ship.
            var mobs = EntityQueryEnumerator<Content.Shared.Mobs.Components.MobStateComponent, TransformComponent>();
            while (mobs.MoveNext(out var body, out _, out var xform))
            {
                if (xform.GridUid == grid && !aboard.Contains(body) && !HasComp<Content.Shared.Ghost.GhostComponent>(body)
                    && HasComp<Content.Shared.Mind.Components.MindContainerComponent>(body))
                    aboard.Add(body);
            }

            if (aboard.Count > 0)
            {
                var landing = loan.Station is { } lent && !TerminatingOrDeleted(lent) ? Anchor(lent) : null;
                foreach (var body in aboard)
                {
                    for (var depth = 0; depth < 4 && _containers.IsEntityInContainer(body); depth++)
                    {
                        _containers.TryRemoveFromContainer(body, force: true);
                    }

                    if (landing is { } at)
                    {
                        _transform.SetCoordinates(body, at);
                        _transform.AttachToGridOrMap(body);
                    }
                    else
                    {
                        // No station to land at: leave them where the ship was rather than delete them with it.
                        _transform.SetParent(body, Transform(grid).ParentUid);
                    }

                    _popup.PopupEntity(Loc.GetString("wg-contract-callin-loaner-taken", ("ship", Name(grid))), body, body);
                    _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(body):player} was set down off the overdue loaner {ToPrettyString(grid)}");
                }
            }

            // Fittings carried off the ship go back too, leaving behind whatever was put in them since.
            foreach (var fitting in loan.Fittings)
            {
                if (TerminatingOrDeleted(fitting) || Transform(fitting).GridUid == grid)
                    continue;

                LeaveBehind(fitting, loan.Fittings, _transform.GetMoverCoordinates(fitting));
                QueueDel(fitting);
            }

            Tell(loan.Holder, Loc.GetString("wg-contract-callin-loaner-gone", ("ship", Name(grid))));
            QueueDel(grid);
        }
    }

    /// <summary>Marks every open warrant on the world the caller stands on, and tells them where each is.</summary>
    private string? WarrantsCallIn(WGContractHolder holder, EntityUid mob)
    {
        if (WorldGround(mob) is not { } ground)
            return Loc.GetString("wg-contract-callin-warrants-no-world");

        var targets = _warrants.RevealOn(ground);
        if (targets.Count == 0)
            return Loc.GetString("wg-contract-callin-warrants-none");

        Tell(holder, Loc.GetString("wg-contract-callin-warrants-found", ("count", targets.Count)));
        foreach (var (name, x, y) in targets)
        {
            Tell(holder, Loc.GetString("wg-contract-callin-warrants-line", ("name", name), ("x", x), ("y", y)));
        }

        return null;
    }

    /// <summary>One line of what a call-in hands over: a stack of its amount, or that many of a single thing.</summary>
    private List<EntityUid> SpawnCallInItems(WGContractCallInItem item, EntityCoordinates at)
    {
        var spawned = _proto.Index(item.Id).TryComp<StackComponent>(out _, EntityManager.ComponentFactory)
            ? _stacks.SpawnMultiple(item.Id.Id, item.Amount, at).ToList()
            : Enumerable.Range(0, Math.Max(1, item.Amount)).Select(_ => SpawnAttachedTo(item.Id, at)).ToList();
        foreach (var uid in spawned)
        {
            _shipServices.MarkBargainGoods(uid, _pricing.GetPrice(uid), 0);
        }

        return spawned;
    }

    /// <summary>Lends something for a while: it says so, and goes back to the lender when the time is up.</summary>
    private void Lend(EntityUid item, float minutes)
    {
        var loan = EnsureComp<WGContractLoanComponent>(item);
        loan.Until = _timing.CurTime + TimeSpan.FromMinutes(minutes);
        loan.Parts.Clear();
        CollectLentParts(item, loan.Parts);
        EnsureComp<TimedDespawnComponent>(item).Lifetime = minutes * 60f;
        _meta.SetEntityName(item, Loc.GetString("wg-contract-loan-name", ("name", Name(item))));
    }

    /// <summary>Everything in a lent thing's containers, however deep, as it was lent.</summary>
    private void CollectLentParts(EntityUid uid, HashSet<EntityUid> parts)
    {
        _lazyParts.Make(uid);
        if (!TryComp<ContainerManagerComponent>(uid, out var manager))
            return;

        foreach (var container in manager.Containers.Values)
        {
            foreach (var contained in container.ContainedEntities)
            {
                if (parts.Add(contained))
                    CollectLentParts(contained, parts);
            }
        }
    }

    /// <summary>A lent thing going back leaves behind what was put in it since, such as cargo on a trolley or its rider.</summary>
    private void OnLoanReturned(Entity<WGContractLoanComponent> ent, ref TimedDespawnEvent args)
    {
        LeaveBehind(ent.Owner, ent.Comp.Parts, _transform.GetMoverCoordinates(ent.Owner));
    }

    /// <summary>A lent item that goes takes its parts with it, wherever they were moved.</summary>
    private void OnLoanGone(Entity<WGContractLoanComponent> ent, ref ComponentShutdown args)
    {
        foreach (var part in ent.Comp.Parts)
        {
            if (TerminatingOrDeleted(part) || InsideOf(part, ent.Owner))
                continue;

            LeaveBehind(part, ent.Comp.Parts, _transform.GetMoverCoordinates(part));
            QueueDel(part);
        }
    }

    /// <summary>Whether something sits anywhere inside another, however deep.</summary>
    private bool InsideOf(EntityUid uid, EntityUid owner)
    {
        var parent = Transform(uid).ParentUid;
        while (parent.IsValid())
        {
            if (parent == owner)
                return true;

            if (!TryComp(parent, out TransformComponent? xform))
                break;

            parent = xform.ParentUid;
        }

        return false;
    }

    private void LeaveBehind(EntityUid uid, HashSet<EntityUid> parts, EntityCoordinates at)
    {
        if (!TryComp<ContainerManagerComponent>(uid, out var manager))
            return;

        foreach (var container in manager.Containers.Values.ToList())
        {
            foreach (var contained in container.ContainedEntities.ToList())
            {
                if (parts.Contains(contained))
                    LeaveBehind(contained, parts, at);
                else
                    _containers.Remove(contained, container, force: true, destination: at);
            }
        }
    }

    private void OnLoanExamined(Entity<WGContractLoanComponent> ent, ref ExaminedEvent args)
    {
        var left = ent.Comp.Until - _timing.CurTime;
        args.PushMarkup(Loc.GetString("wg-contract-loan-examine", ("minutes", Math.Max(1, (int) Math.Ceiling(left.TotalMinutes)))));
    }

    /// <summary>A lent flatpack's machine is lent for what time the flatpack had left.</summary>
    private void OnLoanUnpacked(Entity<WGContractLoanComponent> ent, ref WGFlatpackUnpackedEvent args)
    {
        var left = (float) (ent.Comp.Until - _timing.CurTime).TotalMinutes;
        Lend(args.Spawned, Math.Max(1f, left));
    }

    /// <summary>Lands a supply pod on clear ground a few tiles from a caller standing on a world.</summary>
    private string? DropCallIn(WGContractHolder holder, EntityUid mob, WGContractCallInDropPod drop)
    {
        var xform = Transform(mob);
        if (WorldGround(mob) is not { } ground || xform.GridUid != ground || !TryComp<MapGridComponent>(ground, out var grid))
            return Loc.GetString("wg-contract-callin-not-on-world");

        var centre = _map.TileIndicesFor(ground, grid, xform.Coordinates);
        TryComp<BiomeComponent>(ground, out var biome);
        for (var attempt = 0; attempt < DropPodTries; attempt++)
        {
            var offset = _random.NextAngle().ToVec() * _random.NextFloat(CallInPodMin, CallInPodMax);
            var tile = centre + new Vector2i((int) MathF.Round(offset.X), (int) MathF.Round(offset.Y));
            if (tile == centre || !IsClearTile(ground, grid, tile) || biome != null && _biome.WgIsWater((ground, biome), tile))
                continue;

            var at = _map.GridTileToLocal(ground, grid, tile);
            var pod = SpawnAttachedTo(DropPod, at);
            _audio.PlayPvs(DropPodSound, pod);
            foreach (var item in drop.Items)
            {
                SpawnCallInItems(item, at);
            }

            Tell(holder, Loc.GetString("wg-contract-callin-pod-landing", ("x", tile.X), ("y", tile.Y)));
            return null;
        }

        return Loc.GetString("wg-contract-callin-no-room");
    }

    /// <summary>Has the contractor post new work at once, held for the caller for a while.</summary>
    private string? PostCallIn(WGContractHolder holder, string contractor, WGContractCallInPost post)
    {
        var now = _timing.CurTime;
        // Only work the caller's rank lets them take, since it is held for them alone.
        if (BoardStation() is not { } board
            || RollOffer(_proto.Index<WGContractorPrototype>(contractor), ContractorHomes(), board, _players.PlayerCount, now,
                maxTier: RankWith(holder, contractor).Tier) is not { } offer)
            return Loc.GetString("wg-contract-callin-no-work");

        offer.HeldFor = holder;
        offer.HeldUntil = now + TimeSpan.FromMinutes(post.HoldMinutes);
        if (offer.Deadline < offer.HeldUntil)
            offer.Deadline = offer.HeldUntil;

        _contracts[offer.Id] = offer;
        Tell(holder, Loc.GetString("wg-contract-callin-posted", ("title", Title(offer)), ("minutes", post.HoldMinutes)));
        return null;
    }

    /// <summary>Raises the pay of the caller's live contract for the contractor, once per contract.</summary>
    private string? RaiseCallIn(WGContractHolder holder, string contractor, WGContractCallInRaise raise)
    {
        var live = _contracts.Values.FirstOrDefault(c => Holds(holder, c) && !c.Raised && _proto.Index(c.Prototype).Contractor == contractor);
        if (live == null)
            return Loc.GetString("wg-contract-callin-no-live");

        live.PayFactor *= 1f + raise.Share;
        live.RaiseFactor = 1f + raise.Share;
        live.Raised = true;
        Tell(holder, Loc.GetString("wg-contract-callin-raised", ("title", Title(live)), ("percent", Percent(raise.Share))));
        return null;
    }

    /// <summary>Has the contractor name the caller on the cargo channel.</summary>
    private string? CommendCallIn(WGContractHolder holder, string contractor)
    {
        _market.Radio(Loc.GetString("wg-contract-callin-commend-radio", ("contractor", Loc.GetString(_proto.Index<WGContractorPrototype>(contractor).Name)),
            ("name", ShownName(holder.Character))));
        return null;
    }

    /// <summary>Shows the caller the hidden markets in their Market app, for a while or until the shift ends.</summary>
    private string? HiddenMarketCallIn(WGContractHolder holder, EntityUid mob, WGContractCallInHiddenMarket look)
    {
        var until = look.Minutes > 0 ? _timing.CurTime + TimeSpan.FromMinutes(look.Minutes) : TimeSpan.MaxValue;
        _marketApp.GrantUndergroundLook(mob, until);
        Tell(holder, Loc.GetString("wg-contract-callin-hidden-market-granted", ("minutes", (int) look.Minutes)));
        return null;
    }

    /// <summary>The Favours tab: every call-in of every contractor the viewer may deal with, and why any is out of reach.</summary>
    private void ViewCallIns(WGContractBoardState state, WGContractHolder holder, EntityUid viewer)
    {
        var company = CompOrNull<CompanyComponent>(viewer)?.CompanyName.Id;
        foreach (var callIn in _proto.EnumeratePrototypes<WGContractCallInPrototype>()
                     .OrderBy(c => _proto.Index(c.Contractor).Order).ThenBy(c => c.Order).ThenBy(c => c.ID))
        {
            var contractor = _proto.Index(callIn.Contractor);
            if (contractor.Companies.Count > 0 && (company == null || !contractor.Companies.Any(c => c.Id == company)))
                continue;

            state.CallIns.Add(new WGContractCallInView(callIn.ID, contractor.ID, Loc.GetString(callIn.Name), Loc.GetString(callIn.Description),
                callIn.Favours, callIn.Standing, CallInLocked(holder, viewer, callIn), _callIns.GetValueOrDefault((holder, callIn.ID)), callIn.PerShift)
            {
                Rank = callIn.From > 0 ? Loc.GetString(RankName(RankOf(callIn.From))) : null,
                Thalers = CallInPrice(holder, callIn),
            });
        }
    }
}
