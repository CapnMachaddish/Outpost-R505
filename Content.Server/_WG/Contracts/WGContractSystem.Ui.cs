using System.Linq;
using Content.Server._WG.TradeGoods.Systems;
using Content.Server.CartridgeLoader;
using Content.Shared._Mono.Company;
using Content.Shared._WG.Contracts;
using Content.Shared.CartridgeLoader;
using Content.Shared.Clothing.Components;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Server.GameObjects;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Contracts;

/// <summary>The board's window and the Contracts PDA app: what each viewer is shown, and their buttons.</summary>
public sealed partial class WGContractSystem
{
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private CartridgeLoaderSystem _cartridgeLoader = default!;

    public static readonly Robust.Shared.Prototypes.EntProtoId ContractsCartridge = "WGContractsCartridge";

    private void InitializeUi()
    {
        SubscribeLocalEvent<Content.Shared._NF.Shipyard.Components.ShipyardConsoleComponent, WGRookHullRequest>(OnRookHullRequest);
        SubscribeLocalEvent<WGContractBoardComponent, BoundUIOpenedEvent>(OnBoardOpened);
        SubscribeLocalEvent<WGContractBoardComponent, WGContractRefreshMessage>(OnRefresh);
        SubscribeLocalEvent<WGContractBoardComponent, WGContractAcceptMessage>(OnAccept);
        SubscribeLocalEvent<WGContractBoardComponent, WGContractAbandonMessage>(OnBoardAbandon);
        SubscribeLocalEvent<WGContractBoardComponent, WGContractFavourMessage>(OnBoardFavour);
        SubscribeLocalEvent<WGContractBoardComponent, WGContractCallInMessage>(OnBoardCallIn);
        SubscribeLocalEvent<WGContractCartridgeComponent, CartridgeUiReadyEvent>(OnCartridgeReady);
        SubscribeLocalEvent<WGContractCartridgeComponent, CartridgeMessageEvent>(OnCartridgeMessage);
        SubscribeLocalEvent<WGPdaProgramsEvent>(OnPdaPrograms);
    }

    private void OnPdaPrograms(ref WGPdaProgramsEvent ev)
    {
        ev.Programs.Add(ContractsCartridge);
    }

    private void OnBoardOpened(Entity<WGContractBoardComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (HolderOf(args.Actor) is { } holder)
        {
            PayOwed(holder, cash: true);
            if (ent.Comp.Board == HollowBoard && IsIndependent(args.Actor))
                _contacts.Add(holder);
        }

        SendBoard(ent, args.Actor);
    }

    /// <summary>How soon one viewer may ask a board to resend everything; each answer builds their whole state.</summary>
    private static readonly TimeSpan RefreshCooldown = TimeSpan.FromSeconds(0.25);

    /// <summary>When each viewer last asked a board to refresh.</summary>
    private readonly Dictionary<EntityUid, TimeSpan> _lastRefresh = new();

    /// <summary>The least time between reads a board view starts for one character, so a failing database isn't asked on every push.</summary>
    private static readonly TimeSpan ViewReadCooldown = TimeSpan.FromSeconds(10);

    /// <summary>When a board view may next start reading each character's record.</summary>
    private readonly Dictionary<WGContractHolder, TimeSpan> _viewReads = new();

    private void OnRefresh(Entity<WGContractBoardComponent> ent, ref WGContractRefreshMessage args)
    {
        // Board refresh asks are answered at most four times a second.
        var now = _timing.CurTime;
        if (_lastRefresh.TryGetValue(args.Actor, out var last) && now - last < RefreshCooldown)
            return;

        if (_lastRefresh.Count > 512)
            _lastRefresh.Clear();
        _lastRefresh[args.Actor] = now;
        SendBoard(ent, args.Actor);
    }

    private void OnAccept(Entity<WGContractBoardComponent> ent, ref WGContractAcceptMessage args)
    {
        if (TryAccept(args.Actor, args.Id, ent) is { } error)
            _popup.PopupEntity(error, ent, args.Actor);

        SendBoard(ent, args.Actor);
    }

    private void OnBoardAbandon(Entity<WGContractBoardComponent> ent, ref WGContractAbandonMessage args)
    {
        if (HolderOf(args.Actor) is { } holder)
            TryAbandon(holder, args.Id);

        SendBoard(ent, args.Actor);
    }

    private void OnBoardFavour(Entity<WGContractBoardComponent> ent, ref WGContractFavourMessage args)
    {
        if (TryFavour(args.Actor, args.Favour, args.Id, args.Contractor, args.Target, ent) is { } error)
            _popup.PopupEntity(error, ent, args.Actor);

        SendBoard(ent, args.Actor);
    }

    private void OnBoardCallIn(Entity<WGContractBoardComponent> ent, ref WGContractCallInMessage args)
    {
        if (TryCallIn(args.Actor, args.Id) is { } error)
            _popup.PopupEntity(error, ent, args.Actor);

        SendBoard(ent, args.Actor);
    }

    private void OnCartridgeReady(Entity<WGContractCartridgeComponent> ent, ref CartridgeUiReadyEvent args)
    {
        var holder = LoaderViewer(args.Loader);
        if (HolderOf(holder) is { } who)
            PayOwed(who);

        SendApp(args.Loader, holder);
    }

    private void OnCartridgeMessage(Entity<WGContractCartridgeComponent> ent, ref CartridgeMessageEvent args)
    {
        var loader = GetEntity(args.LoaderUid);
        // Only the PDA's carrier may take or abandon from it.
        if (LoaderViewer(loader) != args.Actor || HolderOf(args.Actor) is not { } holder)
            return;

        switch (args)
        {
            case WGContractCartridgeAbandonMessage abandon:
                TryAbandon(holder, abandon.Id);
                break;
            case WGContractCartridgeFavourMessage favour:
                if (TryFavour(args.Actor, favour.Favour, favour.Id, favour.Contractor, favour.Target) is { } refused)
                    _popup.PopupEntity(refused, args.Actor, args.Actor);
                break;
            case WGContractCartridgeCallInMessage callIn:
                if (TryCallIn(args.Actor, callIn.Id) is { } unanswered)
                    _popup.PopupEntity(unanswered, args.Actor, args.Actor);
                break;
            case WGContractCartridgeAcceptMessage accept:
                if (BoardFor(accept.Id, args.Actor) is not { } board)
                    _popup.PopupEntity(Loc.GetString("wg-contract-error-no-board"), args.Actor, args.Actor);
                else if (TryAccept(args.Actor, accept.Id, board) is { } error)
                    _popup.PopupEntity(error, args.Actor, args.Actor);
                break;
            default:
                return;
        }

        SendApp(loader, args.Actor);
    }

    /// <summary>
    /// The board an offer taken from a PDA hands its cargo out at, of those its contractor posts on: the nearest on
    /// the station the taker stands on, else the one at the heart of its station, as a station with several boards
    /// (Central's plaza and dock arms) would otherwise hand it out at whichever came first.
    /// </summary>
    public EntityUid? BoardFor(int id, EntityUid mob)
    {
        if (!_contracts.TryGetValue(id, out var contract))
            return null;

        if (PrivateJob(contract))
            return null;

        // A planetside offer taken on its own world is handed out at that world's board, if it has one.
        if (FieldWorld(contract) is { } ground && WorldGround(mob) == ground && FieldBoard(mob, ground) is { } field)
            return field;

        var tag = _proto.Index(_proto.Index(contract.Prototype).Contractor).Board;
        var here = _station.GetOwningStation(mob);
        var from = _transform.GetWorldPosition(mob);
        EntityUid? best = null;
        var bestScore = (true, float.MaxValue);
        // All entities: a station nobody is near is in stasis, its board paused with it.
        var boards = AllEntityQuery<WGContractBoardComponent, TransformComponent>();
        while (boards.MoveNext(out var uid, out var comp, out var xform))
        {
            if (comp.Board != tag || xform.GridUid == null)
                continue;

            var at = _transform.GetWorldPosition(xform);
            var station = _station.GetOwningStation(uid, xform);
            // A board where the taker stands beats any elsewhere.
            var onHere = here != null && station == here;
            var distance = onHere ? (at - from).Length()
                : station is { } home && StationCentre(home) is { } centre ? (at - centre).Length() : float.MaxValue / 2;
            var score = (!onHere, distance);
            if (score.CompareTo(bestScore) < 0)
            {
                bestScore = score;
                best = uid;
            }
        }

        return best;
    }

    /// <summary>Whose contracts a PDA shows: a cyborg's built-in one is the cyborg, any other its carrier.</summary>
    private EntityUid LoaderViewer(EntityUid loader)
    {
        return HasComp<BorgChassisComponent>(loader) && HolderOf(loader) != null ? loader : Transform(loader).ParentUid;
    }

    private void SendBoard(EntityUid board, EntityUid actor, Dictionary<string, EntityUid>? homes = null)
    {
        var tag = CompOrNull<WGContractBoardComponent>(board)?.Board ?? WGContractBoards.Central;
        _ui.ServerSendUiMessage(board, WGContractBoardUiKey.Key, new WGContractBoardStateMessage(State(actor, tag, homes, at: board)), actor);
    }

    private int _appSequence;

    /// <summary>Replicated loader state is visible nearby. Deliver the actual ledger to its carrier alone.</summary>
    private void SendApp(EntityUid loader, EntityUid viewer, Dictionary<string, EntityUid>? homes = null)
    {
        if (!TryComp<CartridgeLoaderComponent>(loader, out var cartridge)
            || !TryComp<Robust.Shared.Player.ActorComponent>(viewer, out var actor)
            || !_ui.GetActors(loader, cartridge.UiKey).Contains(viewer))
            return;

        var sequence = ++_appSequence;
        RaiseNetworkEvent(new WGContractPrivateState(sequence, State(viewer, homes: homes, pda: true)), actor.PlayerSession);
        _cartridgeLoader.UpdateCartridgeUiState(loader, new WGContractCartridgeUiState(sequence), loader: cartridge);
    }

    /// <summary>Milliseconds a tick may spend on <see cref="StepPushes"/>. At least one viewer is always sent theirs.</summary>
    private const double PushMs = 1;

    /// <summary>Who is still to be sent their state: a board and its reader, or a Contracts app.</summary>
    private readonly Queue<(EntityUid Ui, EntityUid? Reader)> _pushes = new();
    private readonly HashSet<(EntityUid Ui, EntityUid? Reader)> _pushing = new();
    private readonly System.Diagnostics.Stopwatch _pushWatch = new();

    /// <summary>Lines up every open board and Contracts app to be sent its viewer's state. One still waiting keeps its place.</summary>
    private void PushAll()
    {
        var boards = EntityQueryEnumerator<WGContractBoardComponent>();
        while (boards.MoveNext(out var board, out _))
        {
            foreach (var actor in _ui.GetActors(board, WGContractBoardUiKey.Key))
            {
                LineUp(board, actor);
            }
        }

        var cartridges = EntityQueryEnumerator<WGContractCartridgeComponent>();
        while (cartridges.MoveNext(out var uid, out _))
        {
            if (OpenOn(uid) != null)
                LineUp(uid, null);
        }

        return;

        void LineUp(EntityUid ui, EntityUid? reader)
        {
            if (_pushing.Add((ui, reader)))
                _pushes.Enqueue((ui, reader));
        }
    }

    /// <summary>Sends the state to those lined up, a few a tick: each one's is built for them alone.</summary>
    private void StepPushes()
    {
        if (_pushes.Count == 0)
            return;

        _pushWatch.Restart();
        var homes = ContractorHomes();
        while (_pushes.TryDequeue(out var next))
        {
            _pushing.Remove(next);
            if (next.Reader is { } reader)
            {
                if (_ui.IsUiOpen(next.Ui, WGContractBoardUiKey.Key, reader))
                    SendBoard(next.Ui, reader, homes);
            }
            else if (OpenOn(next.Ui) is { } loader)
            {
                SendApp(loader, LoaderViewer(loader), homes);
            }

            if (_pushWatch.Elapsed.TotalMilliseconds >= PushMs)
                return;
        }
    }

    /// <summary>The PDA a Contracts app is open on, if it is.</summary>
    private EntityUid? OpenOn(EntityUid app)
    {
        return CompOrNull<CartridgeComponent>(app)?.LoaderUid is { } loader && TryComp<CartridgeLoaderComponent>(loader, out var comp)
               && comp.ActiveProgram == app && _ui.IsUiOpen(loader, comp.UiKey)
            ? loader
            : null;
    }

    /// <summary>
    /// A viewer's board state: offers (one board's, or all; the PDA skips other factions'), crew contracts, history,
    /// standing. <paramref name="at"/> is the board being read, which a planetside board needs to know its world.
    /// </summary>
    public WGContractBoardState State(EntityUid viewer, string? board = null, Dictionary<string, EntityUid>? homes = null,
        bool pda = false, EntityUid? at = null)
    {
        var company = CompOrNull<CompanyComponent>(viewer)?.CompanyName.Id;
        var holder = HolderOf(viewer);
        // Whoever reads a board is loaded, if no spawn or attach did it.
        if (holder is { } reader && _timing.CurTime >= _viewReads.GetValueOrDefault(reader))
        {
            if (_viewReads.Count > 512)
                _viewReads.Clear();
            _viewReads[reader] = _timing.CurTime + ViewReadCooldown;
            EnsureLoaded(reader);
        }
        var state = new WGContractBoardState { CanHold = holder != null };
        homes ??= ContractorHomes();
        state.Map = MapContextFor(homes, company);
        state.ShortHanded = ShortHandedNote(homes);
        state.SaleDay = SaleDayNote(homes);
        if (at is { } read && _station.GetOwningStation(read) is { } stationOf)
            state.Location = StationName(stationOf);
        var crew = holder is { } h ? CrewSlots(h.User) : ((int, int, int)?) null;
        List<WGContractHolder>? wholeCrew = null;

        foreach (var contract in _contracts.Values.Where(c => c.Status == WGContractStatus.Offered).OrderBy(c => c.Id))
        {
            var contractor = _proto.Index(_proto.Index(contract.Prototype).Contractor);
            var listed = at is { } shown ? BoardPosts(shown, contract) : board == null || contractor.Board == board;
            if (contractor.ID == Fixer && (pda || board != HollowBoard || !IsIndependent(viewer)))
                continue;
            if (contract.Prototype == Introduction && !IsIndependent(viewer))
                continue;
            if (!listed || !OfferedTo(contract, holder)
                || pda && contractor.Companies.Count > 0 && !contractor.Companies.Any(c => c.Id == company))
                continue;

            var view = View(contract);
            view.Locked = Locked(holder, contract, viewer, crew);
            view.OnFoot = OnFoot(contract, viewer);
            view.Reserved = contract.ReservedFor != null && contract.Story == null;
            view.ShortHanded = contractor.ID == _shortHanded;
            SetPay(view, contract, crew?.Item1 ?? 1);
            if (holder is { } taker)
            {
                view.Perk = OfferPerk(taker, contract);
                if (DepositWaived(taker, contract))
                    view.Deposit = 0;

                // Swapping or holding is for open offers only: not a chapter, a follow-up, or one another's favour holds.
                if (contract.ReservedFor == null && contract.Story == null && Objective(contract) is not WGContractResponse && HeldElsewhere(taker, contract) == null)
                {
                    view.Favours = Favours(taker, contractor.ID);
                    view.NoSwap = contract.AdminPosted;
                }
                if (contract.HeldFor == taker && _timing.CurTime < contract.HeldUntil)
                {
                    view.HeldUntil = contract.HeldUntil;
                    view.Reserved = true;
                }
            }
            if (holder is { } applicant && contractor.ID == Fixer)
            {
                wholeCrew ??= PaidCrew(applicant);
                var privateCrew = PrivateCrew(applicant, wholeCrew, _proto.Index(contract.Prototype));
                SetPay(view, contract, privateCrew.Count);
                LedgerTerms(view, contract, applicant, viewer, privateCrew, wholeCrew);
            }
            state.Offers.Add(view);
        }

        if (holder is not { } who)
        {
            state.MaxActive = SlotsFor(1);
            state.NextSlotAt = NextSlotAt(1);
            return state;
        }

        if (pda || board == HollowBoard)
            state.Customs = _heat.CustomsStatus(viewer);
        state.CrewSize = CrewSize(who.User);
        state.Character = ShownName(who.Character);
        state.MaxActive = SlotsFor(state.CrewSize);
        state.NextSlotAt = NextSlotAt(state.CrewSize);
        foreach (var contract in ActiveForCrew(who.User).OrderBy(c => c.Deadline))
        {
            var view = View(contract);
            if (contract.Signatures != null && !contract.Signatures.Contains(who))
                continue;
            SetPay(view, contract, state.CrewSize);
            if (contract.Signatures != null)
            {
                state.MaxActive++;
                LedgerTerms(view, contract, who, viewer);
            }
            view.Perk = OfferPerk(who, contract);
            view.Mine = contract.User == who.User && contract.Character == who.Character;
            view.OnFoot = OnFoot(contract, viewer);
            view.Bearing = FootBearing(contract, viewer) ?? CargoSpot(contract, viewer);
            view.Extended = contract.Extended;
            if (view.Mine && Objective(contract) is not WGContractResponse)
                view.Favours = Favours(who, _proto.Index(contract.Prototype).Contractor);
            if (!view.Mine)
                view.Holder = ShownName(contract.Character);
            state.Active.Add(view);
        }
        if (_history.TryGetValue(who, out var history))
            state.History.AddRange(history.Select(View));
        ViewRepairs(state, who);

        state.Owed = _owed.GetValueOrDefault(who);
        foreach (var contractor in _proto.EnumeratePrototypes<WGContractorPrototype>().OrderBy(c => c.Order))
        {
            if (contractor.ID == Fixer && (!IsIndependent(viewer) || board != HollowBoard && !KnowsHollow(viewer)))
                continue;
            state.Standing.Add(StandingView(who, contractor, homes.ContainsKey(contractor.ID), homes, company));
        }

        if (state.Standing.Count > 0)
            state.Rank = state.Standing.MaxBy(s => s.Points)!.Rank;

        ViewStories(state, who);
        ViewCallIns(state, who, viewer);
        return state;
    }

    /// <summary>Whether a contract needs no ship from where the viewer stands: an errand, or work on the world they are on.</summary>
    private bool OnFoot(WGContract contract, EntityUid viewer)
    {
        return Objective(contract) is WGContractErrand or WGContractPests
               || FieldWorld(contract) is { } world && WorldGround(viewer) == world;
    }

    /// <summary>A contract as the UI shows it.</summary>
    public WGContractView View(WGContract contract)
    {
        var proto = _proto.Index(contract.Prototype);
        var contractor = _proto.Index(proto.Contractor);
        var view = new WGContractView
        {
            Id = contract.Id,
            Title = Title(contract),
            Briefing = contract.CustomBriefing ?? Loc.GetString(proto.Briefing, Args(contract)),
            Contractor = Loc.GetString(contractor.Name),
            ContractorColor = contractor.Color,
            Ledger = proto.Contractor == Fixer,
            Category = proto.Category,
            Tier = proto.Tier,
            Reward = contract.Reward,
            Deposit = contract.Deposit,
            Status = contract.Status,
            Duration = contract.Duration,
            Deadline = contract.Status is WGContractStatus.Offered or WGContractStatus.Active ? contract.Deadline : null,
            MinCrew = proto.MinCrew,
            Employer = Loc.GetString("wg-contract-employer", ("contractor", Loc.GetString(contractor.Name)),
                ("employer", Loc.GetString(contractor.Employer))),
            Requires = proto.Requires.Select(r => Loc.GetString(r.Name)).ToList(),
        };

        if (contract.Story is { } storyId && _proto.TryIndex<WGContractStoryPrototype>(storyId, out var story))
        {
            view.Story = Loc.GetString(story.Name);
            view.Chapter = contract.Chapter + 1;
            view.Chapters = story.Chapters.Count;
        }

        if (proto.CrewBonus > 0)
            view.CrewBonus = Loc.GetString("wg-contract-crew-bonus", ("percent", (int) Math.Round(proto.CrewBonus * 100)),
                ("past", Math.Max(1, proto.MinCrew)), ("most", MaxBonusCrew));

        foreach (var (rival, cost) in proto.Harms)
        {
            if (_proto.TryIndex(rival, out var rivalProto))
                view.Harms.Add(Loc.GetString("wg-contract-harms", ("contractor", Loc.GetString(rivalProto.Name)), ("points", cost)));
        }

        if (proto.Contractor == Fixer)
        {
            view.Briefing += "\n\n" + Loc.GetString(proto.Heat switch
            {
                >= 300000 => "wg-hollow-risk-high",
                >= 100000 => "wg-hollow-risk",
                _ => "wg-hollow-risk-low",
            });
            if (proto.Objective is WGContractBounty && proto.Tier == 5)
                view.Briefing += " " + Loc.GetString("wg-hollow-loud");
            if (contract.Status == WGContractStatus.Offered ? ResponseTo(contract) != null : Opponent(contract) != null)
            {
                var risk = Opponent(contract)?.Status switch
                {
                    WGContractStatus.Active => "wg-hollow-contested",
                    WGContractStatus.Offered => "wg-hollow-posted",
                    _ => "wg-hollow-disputed",
                };
                view.Briefing += "\n" + Loc.GetString(risk);
            }
            if (proto.Victim is { } client)
                view.Briefing += " " + Loc.GetString("wg-hollow-identified",
                    ("client", Loc.GetString(_proto.Index(client).Name)), ("points", proto.Tier * 25));
            if (proto.Tier >= 3)
                view.Briefing += " " + Loc.GetString("wg-hollow-wanted-rate", ("tc", proto.Tier - 2));
            if (proto.Objective is WGContractFence)
                view.Briefing += " " + Loc.GetString("wg-hollow-fence-risk");
            if (proto.Credits > 0)
                view.Credits = proto.Prize is { } prize
                    ? Loc.GetString("wg-hollow-prize", ("amount", proto.Credits), ("item", PrizeName(prize)))
                    : Loc.GetString("wg-hollow-credits", ("amount", proto.Credits));
        }
        else if (proto.Credits > 0 && proto.CreditEntity is { } creditEntity && _proto.TryIndex(creditEntity, out var credit))
            view.Credits = Loc.GetString("wg-contract-credits", ("amount", proto.Credits), ("credit", credit.Name));

        var active = contract.Status == WGContractStatus.Active;
        switch (Objective(contract))
        {
            case WGContractResponse:
                if (contract.Prototype != WireRecovery)
                    view.Briefing += "\n" + Loc.GetString("wg-hollow-response-risk") + " " + Loc.GetString("wg-hollow-jurisdiction");
                view.Site = WGContractSite.Space;
                view.Location = StationName(contract.Home);
                if (active)
                    view.Coordinates = ResponseLocation(contract)?.Position;
                if (contract.Prototype == WireRecovery)
                    view.Objectives.Add(new WGContractObjectiveView(Loc.GetString("wg-wire-return", ("home", view.Location)), false));
                else if (Opponent(contract) is { } source && Objective(source) is WGContractRecovery)
                    view.Objectives.Add(new WGContractObjectiveView(Loc.GetString("wg-hollow-return", ("home", view.Location)), false));
                else
                    view.Objectives.Add(new WGContractObjectiveView(Loc.GetString("wg-hollow-response-progress",
                        ("seconds", (int) contract.Progress.TotalSeconds), ("home", view.Location)), false));
                break;
            case WGContractFence:
                view.Site = WGContractSite.Station;
                view.Location = StationName(contract.Home);
                var freight = contract.FreightRun is { } run
                    ? Loc.GetString("wg-hollow-divert", ("ship", run), ("port", contract.FreightPort ?? string.Empty))
                    : Loc.GetString("wg-hollow-fence", ("done", contract.Delivered), ("count", contract.Count));
                view.Objectives.Add(new WGContractObjectiveView(freight, contract.Delivered >= contract.Count));
                break;
            case WGContractCourier courier:
                view.Site = WGContractSite.Station;
                view.Location = Loc.GetString("wg-contract-location-courier",
                    ("origin", (contract.Origin ?? contract.Pickup) is { } origin ? StationName(origin) : Loc.GetString("wg-contract-board-name")),
                    ("destination", StationName(contract.Destination)), ("km", Km(contract.Distance)));
                view.Objectives.Add(new WGContractObjectiveView(Loc.GetString(courier.HandDelivery ? "wg-hollow-handoff" : "wg-contract-objective-courier",
                    ("done", contract.Delivered), ("count", contract.Count), ("destination", StationName(contract.Destination))),
                    contract.Delivered >= contract.Count));
                // A board pickup is wherever the board it was taken at stands.
                if (active && (contract.Origin ?? contract.Pickup) is { } pickup
                    && contract.Items.FirstOrDefault(i => !TerminatingOrDeleted(i) && OnStation(i, pickup)) is { Valid: true } waiting)
                    view.Coordinates = _transform.GetWorldPosition(waiting);
                else if (active && proto.ID == Introduction && contract.Destination is { } cantina)
                    view.Coordinates = StationCentre(cantina);
                break;
            case WGContractSupply supply:
            {
                view.Site = WGContractSite.Station;
                view.Location = supply.Outpost && contract.TurnInGround is { } outpost && !TerminatingOrDeleted(outpost)
                    ? Loc.GetString("wg-contract-location-supply-outpost", ("world", Name(outpost)))
                    : Loc.GetString("wg-contract-location-supply", ("destination", StationName(contract.Destination)),
                        ("km", Km(contract.Distance)));
                var crate = contract.Items.FirstOrDefault();
                var have = active && crate.Valid && !TerminatingOrDeleted(crate) ? Packed(contract, crate) : null;
                for (var i = 0; i < contract.Goods.Count; i++)
                {
                    var (line, count) = contract.Goods[i];
                    var packed = have?[i] ?? 0;
                    view.Objectives.Add(new WGContractObjectiveView(Loc.GetString("wg-contract-objective-goods",
                        ("name", GoodsName(supply.Goods[line])), ("have", Math.Min(packed, count)), ("count", count),
                        ("active", active)), packed >= count));
                }

                view.Objectives.Add(new WGContractObjectiveView(supply.Planet != null && contract.PlanetGround is { } world
                    && !TerminatingOrDeleted(world)
                    ? Loc.GetString("wg-contract-objective-crate-planet", ("world", Name(world)), ("destination", StationName(contract.Destination)))
                    : Loc.GetString("wg-contract-objective-crate", ("destination", StationName(contract.Destination))), false));
                if (WaitingCargo(contract) is { } left)
                    view.Coordinates = _transform.GetWorldPosition(left);
                break;
            }
            case WGContractBounty:
                view.Site = WGContractSite.Space;
                view.Location = Loc.GetString(proto.Contractor == Fixer ? "wg-hollow-bounty-location" : "wg-contract-location-bounty",
                    ("home", StationName(contract.Home)), ("km", Km(contract.Distance)), ("active", active));
                if (active && TargetPosition(contract) is { } target)
                    view.Coordinates = target;
                view.Objectives.Add(new WGContractObjectiveView(Loc.GetString("wg-contract-objective-bounty",
                    ("target", TargetName(contract))), false));
                break;
            case WGContractRecovery recovery:
                view.Site = WGContractSite.Space;
                view.Location = Loc.GetString("wg-contract-location-recovery", ("home", StationName(contract.Home)),
                    ("km", Km(contract.Distance)), ("destination", StationName(contract.Destination)), ("active", active));
                if (active && contract.Site is { } site)
                    view.Coordinates = site.Position;
                var item = _proto.Index(recovery.Item).Name;
                if (Math.Max(1, contract.Count) > 1)
                {
                    view.Objectives.Add(new WGContractObjectiveView(Loc.GetString("wg-contract-objective-recover-many",
                        ("item", item), ("count", contract.Count), ("destination", StationName(contract.Destination)), ("planet", recovery.Planet != null),
                        ("done", contract.Delivered)), active && contract.Delivered >= contract.Count));
                    break;
                }

                var carried = active && contract.Items.FirstOrDefault() is { Valid: true } recovered && !TerminatingOrDeleted(recovered)
                              && OffSite(contract, recovered);
                view.Objectives.Add(new WGContractObjectiveView(Loc.GetString("wg-contract-objective-recover", ("item", item), ("planet", recovery.Planet != null)), carried));
                view.Objectives.Add(new WGContractObjectiveView(Loc.GetString("wg-contract-objective-return", ("item", item),
                    ("destination", StationName(contract.Destination))), false));
                break;
            case WGContractTow tow:
            {
                view.Site = WGContractSite.Space;
                view.Location = Loc.GetString("wg-contract-location-tow", ("home", StationName(contract.Home)),
                    ("km", Km(contract.Distance)), ("range", (int) tow.Range), ("active", active));
                if (active && contract.WreckGrid is { } hull && !TerminatingOrDeleted(hull))
                    view.Coordinates = _transform.GetWorldPosition(hull);
                else if (active && contract.Site is { } towSite)
                    view.Coordinates = towSite.Position;
                var gap = active ? TowGap(contract) : null;
                view.Objectives.Add(new WGContractObjectiveView(Loc.GetString("wg-contract-objective-tow",
                    ("destination", StationName(contract.Destination)), ("range", (int) tow.Range),
                    ("gap", gap is { } metres ? (int) metres : -1)), gap is { } close && close <= tow.Range));
                break;
            }
            case WGContractSurvey survey:
            {
                view.Site = WGContractSite.Space;
                view.Location = Loc.GetString("wg-contract-location-survey", ("home", StationName(contract.Home)),
                    ("km", Km(contract.Distance)), ("active", active));
                if (active && contract.Site is { } surveySite)
                    view.Coordinates = surveySite.Position;
                var scanned = contract.Scanned.Count;
                view.Objectives.Add(new WGContractObjectiveView(Loc.GetString("wg-contract-objective-survey",
                    ("done", scanned), ("count", contract.Count), ("planet", survey.Planet != null)), active && scanned >= contract.Count));
                break;
            }
            case WGContractEscort:
                view.Site = WGContractSite.Space;
                view.Location = Loc.GetString("wg-contract-location-escort", ("home", StationName(contract.Home)),
                    ("destination", StationName(contract.Destination)), ("km", Km(contract.Distance)), ("active", active));
                if (active && TargetPosition(contract) is { } escorted)
                    view.Coordinates = escorted;
                view.Objectives.Add(new WGContractObjectiveView(Loc.GetString("wg-contract-objective-escort-meet",
                    ("target", TargetName(contract))), active && EscortBegun(contract)));
                view.Objectives.Add(new WGContractObjectiveView(Loc.GetString("wg-contract-objective-escort",
                    ("target", TargetName(contract)), ("destination", StationName(contract.Destination))), false));
                break;
            default:
                if (!ViewErrand(contract, Objective(contract), view, active))
                    ViewOperation(contract, Objective(contract), view, active);
                break;
        }

        if (Objective(contract).Planet != null)
        {
            var (site, world) = PlanetNames(contract);
            view.Site = WGContractSite.Planet;
            view.Location = Loc.GetString("wg-contract-location-planet", ("site", site), ("world", world),
                ("active", active && contract.PlanetSite != null));
            if (Depth(contract) is { } depth)
                view.Briefing += "\n" + Loc.GetString("wg-contract-briefing-depth", ("depth", depth));
        }

        if (Objective(contract) is WGContractSweep { Planet: not null })
            view.Location = RoadLocation(contract, active);

        // A planetside supply has no site: its goods come from the world and go to its depots.
        if (Objective(contract) is WGContractSupply { Planet: not null } && contract.PlanetGround is { } ground && !TerminatingOrDeleted(ground))
            view.Location = Loc.GetString("wg-contract-location-supply-planet", ("world", Name(ground)));

        view.Map = MapView(contract, proto);
        view.Hazard = HazardPay(contract);
        ViewStages(contract, proto, view);
        // Last, as a target still being searched for hides its coordinates and shows its search circle instead.
        ViewDepth(contract, proto, view);
        return view;
    }

    /// <summary>Sets what a crew of a size would be paid for a contract: each one's share, how many share it and the pool.</summary>
    private void SetPay(WGContractView view, WGContract contract, int crewSize)
    {
        var proto = _proto.Index(contract.Prototype);
        if (contract.Signatures is { } signed)
            crewSize = signed.Count;
        var size = Shares(proto, crewSize);
        view.PayCrew = size;
        // With any raise called in, or what an extraction leaves of it.
        view.PayPool = CrewPool((int) Math.Round(contract.Reward * contract.PayFactor), proto, size);
        view.PayEach = view.PayPool / size;
        view.Share = Share(contract, crewSize);
    }

    /// <summary>What a crew of a size would be paid for a contract and each one's share, or null for a lone contractor on solo work.</summary>
    private string? Share(WGContract contract, int crewSize)
    {
        var proto = _proto.Index(contract.Prototype);
        if (crewSize <= 1 && proto.MinCrew <= 1)
            return null;

        var size = Shares(proto, crewSize);
        var pool = CrewPool(contract.Reward, proto, size);
        return Loc.GetString("wg-contract-share", ("size", size), ("pool", pool), ("each", pool / size));
    }

    public string Title(WGContract contract)
    {
        return contract.CustomTitle ?? Loc.GetString(_proto.Index(contract.Prototype).Title, Args(contract));
    }

    /// <summary>The arguments every title and briefing takes.</summary>
    private (string, object)[] Args(WGContract contract)
    {
        var proto = _proto.Index(contract.Prototype);
        var goods = Objective(contract) is WGContractSupply supply
            ? string.Join(", ", contract.Goods.Select(g => Loc.GetString("wg-contract-goods-entry", ("count", g.Count),
                ("name", GoodsName(supply.Goods[g.Line])))))
            : string.Empty;
        return
        [
            ("contractor", Loc.GetString(_proto.Index(proto.Contractor).Name)),
            ("home", StationName(contract.Home)),
            ("origin", (contract.Origin ?? contract.Pickup) is { } origin ? StationName(origin) : Loc.GetString("wg-contract-board-name")),
            ("destination", StationName(contract.Destination)),
            ("count", contract.Count),
            ("goods", goods),
            ("target", TargetName(contract)),
            ("km", Km(contract.Distance)),
        ];
    }

    /// <summary>A prize's name, saying so if it is chameleon clothing, which is otherwise named like what it copies.</summary>
    private string PrizeName(EntProtoId prize)
    {
        var proto = _proto.Index(prize);
        return proto.HasComp<ChameleonClothingComponent>(EntityManager.ComponentFactory)
            ? Loc.GetString("wg-hollow-prize-chameleon", ("item", proto.Name))
            : proto.Name;
    }

    private static string Km(float metres) => (metres / 1000f).ToString("0.0");

    /// <summary>The bounty's target: the live encounter's name, else the encounter's own with its designation left blank.</summary>
    private string TargetName(WGContract contract)
    {
        if (contract.EncounterEntity is { } encounter && !TerminatingOrDeleted(encounter))
            return Name(encounter);

        return contract.Encounter is { } id && _proto.TryIndex(id, out var proto)
            ? Loc.GetString(proto.Name, ("designation", Loc.GetString("wg-contract-designation-unknown")))
            : string.Empty;
    }

    /// <summary>Whether an escort's ships have met their escort and set off.</summary>
    private bool EscortBegun(WGContract contract)
    {
        return contract.EncounterEntity is { } encounter
               && TryComp<Encounters.Components.WGEncounterComponent>(encounter, out var comp) && comp.Begun;
    }

    /// <summary>Where a bounty's first ship is now, else where it was placed.</summary>
    private System.Numerics.Vector2? TargetPosition(WGContract contract)
    {
        if (contract.EncounterEntity is { } encounter
            && TryComp<Encounters.Components.WGEncounterComponent>(encounter, out var comp))
        {
            foreach (var ship in comp.Ships.Values)
            {
                if (!TerminatingOrDeleted(ship.Grid))
                    return _transform.GetWorldPosition(ship.Grid);
            }
        }

        return contract.Site?.Position;
    }
}
