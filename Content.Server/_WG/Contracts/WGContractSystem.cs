using System.Linq;
using Content.Server._NF.Bank;
using Content.Server._WG.BankLedger;
using Content.Server._WG.Encounters;
using Content.Server._WG.Encounters.Systems;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server.Administration.Logs;
using Content.Server.Cargo.Systems;
using Content.Server.Chat.Managers;
using Content.Server.Popups;
using Content.Server.Station.Events;
using Content.Server.Station.Systems;
using Content.Shared._Mono.Company;
using Content.Shared._WG.BankLedger;
using Content.Shared._WG.Contracts;
using Content.Shared.Chat;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Maps;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Storage.Components;
using Robust.Server.GameObjects;
using Robust.Server.Player;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._WG.Contracts;

/// <summary>Posts contract offers, runs accepted contracts and pays them out; see the module README.</summary>
public sealed partial class WGContractSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private BankSystem _bank = default!;
    [Dependency] private WGBankLedgerSystem _bankLedger = default!;
    [Dependency] private StationSystem _station = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private PricingSystem _pricing = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private MapLoaderSystem _mapLoader = default!;
    [Dependency] private WGEncounterSystem _encounters = default!;
    [Dependency] private WGCrewObjectiveSystem _crewObjectives = default!;
    [Dependency] private Content.Server.Materials.MaterialStorageSystem _materials = default!;
    [Dependency] private Content.Server._WG.Companies.WGCompanySystem _companies = default!;

    /// <summary>What a faction station keeps delivered goods its silo won't take in.</summary>
    private static readonly EntProtoId ReceivingCrate = "WGContractReceivingCrate";

    /// <summary>How long a contractor waits to post again after an offer leaves the board.</summary>
    private static readonly TimeSpan RefillDelay = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan OfferLifetimeMin = TimeSpan.FromMinutes(20);
    private static readonly TimeSpan OfferLifetimeMax = TimeSpan.FromMinutes(35);
    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan OfferInterval = TimeSpan.FromSeconds(10);

    /// <summary>How long a contractor waits to try again when the round could give none of the offers it rolled.</summary>
    private static readonly TimeSpan OfferRetry = TimeSpan.FromSeconds(60);

    /// <summary>Ticks over which a pass looks at every character's stories.</summary>
    private const int ChapterTicks = 150;
    private static readonly TimeSpan UiInterval = TimeSpan.FromSeconds(5);

    /// <summary>Ended contracts kept for each holder's history.</summary>
    private const int HistoryLength = 12;

    private readonly Dictionary<int, WGContract> _contracts = new();
    private readonly Dictionary<WGContractHolder, Dictionary<string, int>> _standing = new();
    private readonly Dictionary<WGContractHolder, int> _owed = new();
    private readonly Dictionary<WGContractHolder, List<WGContract>> _history = new();
    private readonly Dictionary<string, TimeSpan> _nextOffer = new();

    /// <summary>When a contractor whose last roll gave no offer tries again. Apart from refills, which hold a first look.</summary>
    private readonly Dictionary<string, TimeSpan> _offerRetry = new();
    private int _nextId = 1;
    private TimeSpan _nextCheck;
    private TimeSpan _nextOffers;
    private TimeSpan _nextUi;
    private bool _dirty;

    /// <summary>Contractors and characters the current offer pass has yet to look at, a few a tick.</summary>
    private readonly Queue<string> _offerQueue = new();
    private readonly Queue<WGContractHolder> _chapterQueue = new();
    private int _chapterBatch = 1;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        // Station startup can populate the cache before the map name and grids are assigned.
        SubscribeLocalEvent<StationRenamedEvent>(_ => _homes = null);
        SubscribeLocalEvent<StationPostInitEvent>((ref StationPostInitEvent _) => _homes = null);
        InitializeUnderground();
        InitializeBlackwire();
        InitializeObjectives();
        InitializeUi();
        InitializePersistence();
        InitializeDropPods();
        InitializeFavours();
        InitializePrices();
        InitializeCallIns();
        InitializeShops();
        InitializeSectorStories();
        InitializeErrands();
        SubscribeLocalEvent<MobStateChangedEvent>(OnCrewDied);
    }

    private void OnRoundRestart(RoundRestartCleanupEvent ev)
    {
        _contacts.Clear();
        _lastDropGrid = null;
        foreach (var wire in _wires.Values)
        {
            if (wire.Hold.Savings > 0 && !wire.Saving)
                _coins.ReleaseSavings(wire.Owner.User, paid: false);
        }
        _wires.Clear();
        _skimmed.Clear();
        _repeats.Clear();
        _privateOffers.Clear();
        _contracts.Clear();
        _standing.Clear();
        _loaded.Clear();
        _loading.Clear();
        _retainersPaid.Clear();
        _renamed.Clear();
        _generation++;
        // Before owed pay is banked, so a share paid to someone away from their body is banked with it.
        SettleSectorStories();
        SettleOwed();
        _owed.Clear();
        _unmended.Clear();
        _history.Clear();
        _repairOffers.Clear();
        _ledger.Clear();
        _streaks.Clear();
        _favours.Clear();
        _peaks.Clear();
        _callIns.Clear();
        _shortHanded = null;
        _saleDay = null;
        _shortHandedPicked = false;
        _newcomersPaid.Clear();
        _homes = null;
        _viewReads.Clear();
        _sectorStories.Clear();
        _sectorFinished.Clear();
        _shortHandedHelped.Clear();
        _mapContext = null;
        _pushes.Clear();
        _pushing.Clear();
        _nextOffer.Clear();
        _offerRetry.Clear();
        _offerQueue.Clear();
        _chapterQueue.Clear();
        _departures.Clear();
        ClearStories();
        _nextId = 1;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now >= _nextCheck)
        {
            _nextCheck = now + CheckInterval;
            UpdateWires(now);
            ReleaseDispatches(now);
            CheckActive(now);
            UpdateRecalls(now);
            UpdateLoaners(now);
        }

        if (now >= _nextOffers)
        {
            _nextOffers = now + OfferInterval;
            RefreshOffers(now);
        }

        StepOffers(now);

        if (_dirty || now >= _nextUi)
        {
            _nextUi = now + UiInterval;
            _dirty = false;
            UpdateMarkers();
            PushAll();
        }

        StepPushes();
    }

    /// <summary>Every contract this round, offered, live or ended.</summary>
    public IEnumerable<WGContract> All => _contracts.Values;

    public WGContract? Get(int id) => _contracts.GetValueOrDefault(id);

    /// <summary>The character a mob is played as, if it has a player and a name. Never a ghost.</summary>
    public WGContractHolder? HolderOf(EntityUid mob)
    {
        if (HasComp<Content.Shared.Ghost.GhostComponent>(mob)
            || !_mind.TryGetMind(mob, out var mindId, out var mind) || mind.UserId is not { } user || mind.CharacterName is not { } name)
            return null;

        return new WGContractHolder(user, CurrentName(mindId, name));
    }

    /// <summary>The mob a holder plays now, if they are in the round as that character.</summary>
    public EntityUid? MobOf(WGContractHolder holder)
    {
        if (!_mind.TryGetMind(holder.User, out var mind) || mind.Value.Comp.CharacterName is not { } name
            || CurrentName(mind.Value.Owner, name) != holder.Character)
            return null;

        return mind.Value.Comp.OwnedEntity;
    }

    public IEnumerable<WGContract> ActiveFor(WGContractHolder holder)
    {
        return _contracts.Values.Where(c => c.Status == WGContractStatus.Active && c.User == holder.User && c.Character == holder.Character);
    }

    /// <summary>Pay earned by a holder that has not reached their bank yet.</summary>
    public int Owed(WGContractHolder holder) => _owed.GetValueOrDefault(holder);

    public int Standing(WGContractHolder holder, string contractor)
    {
        return _standing.TryGetValue(holder, out var standing) ? standing.GetValueOrDefault(contractor) : 0;
    }

    /// <summary>Why a character cannot take an offer, or null if they can. The mob is checked for company membership.</summary>
    public string? Locked(WGContractHolder? holder, WGContract contract, EntityUid? mob = null, (int Size, int Slots, int Held)? crew = null)
    {
        var reason = Eligibility(holder, contract, mob, crew);
        if (reason == null && contract.JudgeUntil > _timing.CurTime && (mob is not { } officer || !OnDuty(officer))
            && JudgePriority(contract, _timing.CurTime))
            return Loc.GetString("wg-bench-priority", ("seconds", (int) Math.Ceiling((contract.JudgeUntil - _timing.CurTime).TotalSeconds)));

        return reason;
    }

    private string? Eligibility(WGContractHolder? holder, WGContract contract, EntityUid? mob, (int Size, int Slots, int Held)? crew = null)
    {
        if (holder is not { } who)
            return Loc.GetString("wg-contract-locked-no-character");

        var proto = _proto.Index(contract.Prototype);
        var contractor = _proto.Index(proto.Contractor);
        if ((proto.Contractor == Fixer || proto.ID == Introduction) && (mob == null || !IsIndependent(mob.Value)))
            return Loc.GetString("wg-hollow-vagrants");
        if (proto.Contractor == Fixer && ActiveForCrew(who.User).Any(PrivateJob))
            return Loc.GetString("wg-hollow-busy");
        if (proto.Objective is WGContractResponse && (contract.Prototype == WireRecovery
                ? !CanRecoverWire(contract, who.User)
                : Opponent(contract) is not { } target || Conflicted(who.User, target)))
            return Loc.GetString("wg-hollow-conflict");
        if (!OfferedTo(contract, who))
            return Loc.GetString("wg-contract-error-gone");

        if (HeldElsewhere(who, contract) is { } heldBy)
            return heldBy;

        if (contractor.Companies.Count > 0
            && (mob is not { } body || CompOrNull<CompanyComponent>(body)?.CompanyName.Id is not { } company
                || !contractor.Companies.Any(c => c.Id == company)))
            return Loc.GetString("wg-contract-locked-company", ("contractor", Loc.GetString(contractor.Name)));

        var rank = RankOf(Standing(who, proto.Contractor));
        if (Rank(rank).Tier <= 0)
            return Loc.GetString("wg-contract-locked-hostile", ("contractor", Loc.GetString(contractor.Name)));

        // A sector event's work is for anyone the contractor will deal with, and a chain's next step for the crew that
        // began it, whatever their tier.
        var needed = RankForTier(proto.Tier);
        if (rank < needed && !IsSectorCopy(contract) && !contract.FollowUp)
            return Loc.GetString("wg-contract-locked-rank", ("rank", RankLabel(contractor.ID, needed)));

        if (proto.Contractor == Fixer)
        {
            if (proto.ID == Commission && !Rank(rank).FirstLook)
                return Loc.GetString("wg-hollow-inner-only");
            if (RepeatRestriction(who, proto) is { } blocked)
                return blocked;
            if (LostOpportunity(contract))
                return Loc.GetString("wg-hollow-opportunity-gone");
        }

        if (HeldForFirstLook(who, contract))
            return Loc.GetString("wg-contract-locked-first-look", ("contractor", Loc.GetString(contractor.Name)),
                ("rank", RankLabel(contractor.ID, FirstLookRank())));

        var (size, slots, held) = crew ?? CrewSlots(who.User);
        if (size < proto.MinCrew)
            return Loc.GetString("wg-contract-locked-crew", ("needed", proto.MinCrew), ("size", size));

        if (proto.Requires.Count > 0 && (mob is { } carrier ? Missing(carrier, proto) : proto.Requires) is { Count: > 0 } missing)
            return Loc.GetString("wg-contract-locked-requires", ("items", string.Join(", ", missing.Select(r => Loc.GetString(r.Name)))));

        if (proto.Contractor != Fixer && held >= slots)
            return Loc.GetString("wg-contract-locked-full", ("max", slots));

        // Kept on the board while every site is taken, rather than lost when it fails to start.
        if (Objective(contract).Planet is { } planet && Objective(contract) is not (WGContractSweep or WGContractSupply) && !SiteOpen(contract, planet))
            return Loc.GetString("wg-contract-locked-no-site");

        return null;
    }

    /// <summary>Accepts an offer for the character a mob plays, at a board. Returns why not, or null once accepted.</summary>
    public string? TryAccept(EntityUid mob, int id, EntityUid board)
    {
        if (SideRefusal() is { } refusal)
            return refusal;

        if (HolderOf(mob) is not { } holder)
            return Loc.GetString("wg-contract-locked-no-character");

        // Only at a board its contractor posts on, since cargo spawns beside the board.
        if (!_contracts.TryGetValue(id, out var contract) || contract.Status != WGContractStatus.Offered
            || !BoardPosts(board, contract))
            return Loc.GetString("wg-contract-error-gone");

        if (PrivateJob(contract) && !AtLedger(mob, board, contract.Home))
            return Loc.GetString("wg-hollow-in-person");

        if (Locked(holder, contract, mob) is { } locked)
            return locked;

        if (!FieldSiteOpen(board, contract))
            return Loc.GetString("wg-contract-locked-no-site");

        // A rank that waives deposits takes the job without one; the offer keeps it if the start fails.
        var deposit = contract.Deposit;
        if (DepositWaived(holder, contract))
            contract.Deposit = 0;

        if (contract.Deposit > 0)
        {
            using var ledgerReason = _bankLedger.Reason(WGBankLedgerKind.Contract, Title(contract));
            if (!_bank.TryBankWithdraw(mob, contract.Deposit))
                return Loc.GetString("wg-contract-error-deposit", ("deposit", contract.Deposit));
        }

        var error = Begin(mob, holder, contract, board);
        if (error != null)
            contract.Deposit = deposit;

        return error;
    }

    /// <summary>Gives an offer to the character a mob plays with no checks and no deposit, for admins and tests.</summary>
    public bool ForceAccept(EntityUid mob, int id, EntityUid board)
    {
        if (HolderOf(mob) is not { } holder || !_contracts.TryGetValue(id, out var contract)
            || contract.Status != WGContractStatus.Offered)
            return false;

        // A start that fails can leave the offer on the board, which keeps its deposit for whoever takes it next.
        var deposit = contract.Deposit;
        contract.Deposit = 0;
        if (Begin(mob, holder, contract, board) == null)
            return true;

        contract.Deposit = deposit;
        return false;
    }

    /// <summary>Makes an offer live for its holder and puts its objective in the world. Returns why not, or null.</summary>
    private string? Begin(EntityUid mob, WGContractHolder holder, WGContract contract, EntityUid board)
    {
        var now = _timing.CurTime;
        var offerDeadline = contract.Deadline;
        // A start that rolls another world must not leave the offer pointing there when it fails.
        var offerGround = contract.PlanetGround;
        var offerWorld = contract.PlanetWorld;
        // Read before it is live, when it would count as a job each crewmate already has.
        var privateCrew = PrivateJob(contract) ? PrivateCrew(holder, PaidCrew(holder), _proto.Index(contract.Prototype)) : null;
        contract.Status = WGContractStatus.Active;
        contract.User = holder.User;
        contract.Character = holder.Character;
        contract.Company = CompOrNull<CompanyComponent>(mob)?.CompanyName.Id;
        contract.Signatures = privateCrew?.ToHashSet();
        contract.SignedCrew = privateCrew == null ? null : _crews.CrewIdOf(holder.User);
        contract.Accepted = now;
        contract.StartBoard = board;
        contract.Deadline = now + contract.Duration;
        bool started;
        _starting = mob;
        try
        {
            started = TryStart(contract, board);
        }
        finally
        {
            _starting = null;
        }

        if (!started)
        {
            Log.Warning($"Contract #{contract.Id} {contract.Prototype} could not start for {ToPrettyString(mob)} on map {Transform(mob).MapID}: "
                        + $"world {contract.PlanetWorld ?? "none"}, held site {contract.PreferredSite?.ToString() ?? "none"}.");
            _adminLog.Add(LogType.Action, LogImpact.Low,
                $"{ToPrettyString(mob):player} could not start contract #{contract.Id} {contract.Prototype}: world {contract.PlanetWorld ?? "none"}, held site {contract.PreferredSite?.ToString() ?? "none"}");
            if (contract.Deposit > 0)
            {
                using var ledgerReason = _bankLedger.Reason(WGBankLedgerKind.Contract, Title(contract));
                _bank.TryBankDeposit(mob, contract.Deposit);
            }

            // A courier run can fail after spawning some of its packages.
            Cleanup(contract);
            contract.Status = WGContractStatus.Offered;
            contract.Signatures = null;
            contract.SignedCrew = null;
            contract.User = null;
            contract.Character = string.Empty;
            contract.Company = null;

            // A planetside offer whose sites are all taken stays up for when one comes free.
            if (Objective(contract).Planet != null)
            {
                contract.Deadline = offerDeadline;
                contract.Site = null;
                contract.SiteBounds = null;
                contract.PlanetGround = offerGround;
                contract.PlanetWorld = offerWorld;
                // Cleanup let a chain link's held site go; it keeps it while it stays on the board.
                RestoreHeld(contract);
                _dirty = true;
                return Loc.GetString("wg-contract-error-no-site");
            }

            RemoveOffer(contract);
            return Loc.GetString("wg-contract-error-start");
        }

        StartDepth(contract);
        if (contract.Signatures != null)
        {
            TellPrivateCrew(contract, holder);
            foreach (var member in contract.Signatures)
            {
                if (MobOf(member) is { } body)
                    RecordWantedSigner(contract, member, body);
            }
            if (Objective(contract) is WGContractRecovery or WGContractFence or WGContractSupply)
                contract.DeadDrop = PickDeadDrop();
            PostResponse(contract);
        }
        else if (WireFor(contract) is { } wire)
        {
            contract.Deadline = wire.Expires;
            Tell(Current(wire.Reader), Loc.GetString("wg-wire-contested"));
            Tell(holder, Loc.GetString("wg-hollow-response-risk"));
        }
        else if (Opponent(contract) is { } source)
        {
            contract.Deadline = source.Deadline;
            foreach (var signer in source.Signatures!)
                Tell(signer, Loc.GetString("wg-hollow-contested"));
            foreach (var body in CrewBodies(contract))
            {
                if (HolderOf(body) is { } responder)
                    Tell(responder, Loc.GetString("wg-hollow-response-risk"));
            }
        }

        // Read before a parcel is handed over: where the cargo was just left, which a PDA taker may be far from.
        contract.Pickup = contract.Items.Select(item => _station.GetOwningStation(item)).FirstOrDefault(station => station != null);
        if (contract.Items.FirstOrDefault() is { Valid: true } parcel && HasComp<WGContractParcelComponent>(parcel))
            HandParcel(parcel, mob);

        // Only an offer that held one of the contractor's places holds back the next, as in RemoveOffer.
        if (contract.ReservedFor == null && contract.Story == null && !contract.AdminPosted && Objective(contract) is not WGContractResponse)
            _nextOffer[_proto.Index(contract.Prototype).Contractor] = now + RefillDelay;

        _adminLog.Add(LogType.Action, LogImpact.Low,
            $"{ToPrettyString(mob):player} accepted contract #{contract.Id} {contract.Prototype} for {contract.Reward}, deposit {contract.Deposit}, "
            + $"cargo at {(contract.Pickup is { } pickup ? ToPrettyString(pickup) : "none")}");
        Tell(holder, Loc.GetString("wg-contract-accepted", ("title", Title(contract)), ("deadline", (int) contract.Duration.TotalMinutes)));
        if (ErrandStarted(contract) is { } errand)
            Tell(holder, errand);
        else if (CargoSpot(contract, mob) is { } spot)
            Tell(holder, spot);
        _dirty = true;
        return null;
    }

    /// <summary>Gives up a live contract. The deposit is lost and standing falls.</summary>
    public bool TryAbandon(WGContractHolder holder, int id)
    {
        if (!_contracts.TryGetValue(id, out var contract) || contract.Status != WGContractStatus.Active
            || contract.User != holder.User || contract.Character != holder.Character)
            return false;

        End(contract, WGContractStatus.Abandoned);
        Tell(holder, Loc.GetString("wg-contract-abandoned", ("title", Title(contract))));
        return true;
    }

    /// <summary>Splits the pay, grown by any crew bonus, among the crew less each member's company cut; returns the deposit and credits to the holder; moves standing.</summary>
    private void Complete(WGContract contract)
    {
        if (contract.Status != WGContractStatus.Active || contract.User is not { } user)
            return;

        // A staged contract with stages left moves on instead, once the check that finished this one is through.
        if (StagesLeft(contract))
        {
            contract.StageDone = true;
            return;
        }

        var holder = new WGContractHolder(user, contract.Character);
        var proto = _proto.Index(contract.Prototype);
        // Read before End clears the contract's items and gives its site back.
        var artifact = ArtifactBonus(contract);
        var site = (contract.PlanetGround, contract.PlanetWorld, contract.PlanetSite ?? SweepEndSite(contract));
        var depth = SettleDepth(contract, proto);
        // Bonuses and twists add their share of the whole reward, even on a staged contract's last stage.
        var amount = (int) Math.Round((contract.Reward * (FinalShare(contract) + depth) + artifact * (1f + depth)) * contract.PayFactor);
        contract.Reward += artifact;
        End(contract, WGContractStatus.Completed);

        var (pool, shares, crewCount) = PayOut(contract, holder, proto, amount, final: true);
        if (BonusSummary(contract, proto) is { } bonuses)
            Tell(holder, bonuses);

        // A client sold out to its rival gives neither its credits nor its next job.
        if (!contract.SoldToRival)
        {
            if (proto.Credits > 0 && proto.CreditEntity is { } credits)
                Award(holder, credits, proto.Credits);
            if (proto.Prize is { } prize)
                Award(holder, prize);

            PostFollowUp(holder, proto, site);
        }

        AdvanceStory(holder, contract);

        _adminLog.Add(LogType.Action, LogImpact.Low,
            $"Contract #{contract.Id} {contract.Prototype} completed by {holder.Character} ({user}): {pool} split {shares} ways among {crewCount}, deposit {contract.Deposit} returned");
    }

    /// <summary>Splits pay among the crew less company cuts, plus rank bonuses; on completion also returns the deposit and moves standing.</summary>
    private (int Pool, int Shares, int Crew) PayOut(WGContract contract, WGContractHolder holder, WGContractPrototype proto, int amount, bool final)
    {
        var crew = contract.Signatures?.ToList() ?? PaidCrew(holder);
        var pool = CrewPool(amount, proto, crew.Count);
        // A crew that shrank below the minimum is paid the minimum crew's shares; the missing members' go unpaid.
        var shares = Shares(proto, crew.Count);
        var share = pool / shares;
        var remainder = pool - share * shares;
        // Read before anyone's standing moves, so a newcomer who ranks up on this job still counts for their mentor.
        var newcomers = final ? crew.Where(m => IsNewcomer(m, proto.Contractor)).ToList() : new List<WGContractHolder>();
        foreach (var member in crew)
        {
            var firstJob = newcomers.Contains(member) && _newcomersPaid.Add(member);
            var wanted = final && contract.WantedSigners?.Contains(member) == true;
            var (earned, newcomerPay, wantedPay) = CalculatePay(proto, share + (member == holder ? remainder : 0),
                RankWith(member, proto.Contractor), Regular(member, proto.Contractor), firstJob, wanted);
            if (firstJob)
                Tell(member, Loc.GetString("wg-contract-newcomer-pay", ("percent", Percent(Table.NewcomerPay)), ("pay", newcomerPay)));
            if (wanted && proto.CreditEntity is { } currency)
            {
                pool += wantedPay;
                Award(member, currency, proto.Tier - 2);
            }

            var cut = CompanyCut(member, earned);
            var pay = earned - cut + (final && member == holder ? contract.Deposit : 0);
            var paid = Pay(member, pay, Title(contract));
            if (paid)
                _companies.PayCut(SessionOf(member), cut, "contract");
            else if (cut > 0)
            {
                // Owed pay is held whole; the company only takes from pay that lands.
                _owed[member] += cut;
                pay += cut;
                cut = 0;
            }

            if (!final)
            {
                Tell(member, Loc.GetString(paid ? "wg-contract-stage-paid" : "wg-contract-stage-paid-owed",
                    ("title", Title(contract)), ("stage", contract.Stage + 1), ("pay", pay), ("crew", crew.Count), ("cut", cut)));
                continue;
            }

            SettleUnderground(contract, member, earned);
            SettleStanding(member, contract, proto, newcomers);
            Tell(member, Loc.GetString(paid ? "wg-contract-completed" : "wg-contract-completed-owed",
                ("title", Title(contract)), ("pay", pay), ("crew", crew.Count), ("cut", cut)));
            if (paid)
                OfferRepairs(contract, member, earned - cut);
        }

        return (pool, shares, crew.Count);
    }

    /// <summary>Ends a live contract that failed: the deposit is lost and standing falls.</summary>
    private void Fail(WGContract contract, string reason)
    {
        if (contract.Status != WGContractStatus.Active || contract.User is not { } user)
            return;

        var holder = new WGContractHolder(user, contract.Character);
        End(contract, WGContractStatus.Failed);
        Tell(holder, Loc.GetString("wg-contract-failed", ("title", Title(contract)), ("reason", Loc.GetString(reason))));
        _adminLog.Add(LogType.Action, LogImpact.Low,
            $"Contract #{contract.Id} {contract.Prototype} held by {holder.Character} ({user}) failed: {reason}, deposit {contract.Deposit} lost");
    }

    /// <summary>Calls off a live contract through no fault of its holder and returns the deposit.</summary>
    private void Void(WGContract contract, string reason)
    {
        if (contract.Status != WGContractStatus.Active || contract.User is not { } user)
            return;

        var holder = new WGContractHolder(user, contract.Character);
        End(contract, WGContractStatus.Void);
        if (contract.Deposit > 0)
            Pay(holder, contract.Deposit, Title(contract));

        Tell(holder, Loc.GetString("wg-contract-void", ("title", Title(contract)), ("reason", Loc.GetString(reason)),
            ("deposit", contract.Deposit)));
        _adminLog.Add(LogType.Action, LogImpact.Low,
            $"Contract #{contract.Id} {contract.Prototype} held by {holder.Character} ({user}) was called off: {reason}, deposit {contract.Deposit} returned");
    }

    /// <summary>Closes a live contract, clears what it put in the world and files it in its holder's history.</summary>
    private void End(WGContract contract, WGContractStatus status)
    {
        if (contract.Signatures != null && status != WGContractStatus.Void)
            ObserveCrime(contract);
        contract.Status = status;
        CloseContest(contract);
        if (contract.Signatures != null && (status is WGContractStatus.Abandoned or WGContractStatus.Failed
            || status == WGContractStatus.Void && contract.FreighterDestroyed))
            ChargeUnfinished(contract);
        contract.Ended = _timing.CurTime;
        if (contract.Signatures is { } signed && status != WGContractStatus.Void)
        {
            foreach (var member in signed)
                _repeats[(member, contract.Prototype.Id)] = contract.Ended + RepeatDelay;
        }

        if (contract.User is { } user)
        {
            var holder = new WGContractHolder(user, contract.Character);
            if (status is WGContractStatus.Failed or WGContractStatus.Abandoned)
                AddStanding(holder, _proto.Index(contract.Prototype).Contractor, -Table.Loss,
                    Loc.GetString(status == WGContractStatus.Failed ? "wg-contract-ledger-failed" : "wg-contract-ledger-abandoned",
                        ("title", Title(contract))));

            var history = _history.GetOrNew(holder);
            history.Insert(0, contract);
            if (history.Count > HistoryLength)
                history.RemoveAt(history.Count - 1);
        }

        Cleanup(contract);
        _contracts.Remove(contract.Id);
        _dirty = true;

        // A chapter that was not finished waits on the board again; a finished one is moved on by Complete.
        if (contract.Story != null && status != WGContractStatus.Completed
            && contract.ReservedFor is { } reserved && contract.ReservedCharacter is { } character)
            PostChapters(new WGContractHolder(reserved, character));
    }

    /// <summary>Pays a holder into their bank for the titled contract, or owes it to them until they can be paid.</summary>
    private bool Pay(WGContractHolder holder, int amount, string title)
    {
        if (amount <= 0)
            return true;

        using (_bankLedger.Reason(WGBankLedgerKind.Contract, title))
        {
            if (MobOf(holder) is { } mob && !PaidInCash(mob) && _bank.TryBankDeposit(mob, amount))
                return true;
        }

        _owed[holder] = _owed.GetValueOrDefault(holder) + amount;
        return false;
    }

    /// <summary>The holder's company's share of contract earnings; 0 unless they are playing that character now.</summary>
    private int CompanyCut(WGContractHolder holder, int earned)
    {
        return MobOf(holder) is null ? 0 : _companies.CutFor(SessionOf(holder), earned);
    }

    private ICommonSession? SessionOf(WGContractHolder holder)
    {
        return _players.TryGetSessionById(holder.User, out var session) ? session : null;
    }

    /// <summary>
    /// Pays what a holder is owed, and hands over items they earned while away, if they can be paid now. An Ironman is
    /// paid in cash, only where there is cash to be had: <paramref name="cash"/>.
    /// </summary>
    private void PayOwed(WGContractHolder holder, bool cash = false)
    {
        GiveOwedItems(holder);
        if (!_owed.TryGetValue(holder, out var owed) || MobOf(holder) is not { } mob)
            return;

        if (PaidInCash(mob))
        {
            if (cash && owed > 0)
                PayCash(holder, mob, owed);
            return;
        }

        using (_bankLedger.Reason(WGBankLedgerKind.Contract, Loc.GetString("wg-bank-ledger-note-contract-owed")))
        {
            if (!_bank.TryBankDeposit(mob, owed))
                return;
        }

        _owed.Remove(holder);
        Tell(holder, Loc.GetString("wg-contract-owed-paid", ("pay", owed)));
    }

    /// <summary>A server message to the holder, if they are playing that character now.</summary>
    private void Tell(WGContractHolder holder, string message)
    {
        if (MobOf(holder) is null || !_players.TryGetSessionById(holder.User, out var session))
            return;

        var wrapped = Loc.GetString("wg-contract-message-wrap", ("message", message));
        _chat.ChatMessageToOne(ChatChannel.Server, message, wrapped, default, false, session.Channel, colorOverride: Color.FromHex("#9fd3e0"));
    }

    private void CheckActive(TimeSpan now)
    {
        foreach (var contract in _contracts.Values.ToList())
        {
            if (contract.Status != WGContractStatus.Active)
                continue;

            if (contract.Signatures != null)
                ObserveCrime(contract);
            CheckDepth(contract);
            if (contract.StageDone)
                NextStage(contract);

            if (contract.Status != WGContractStatus.Active)
                continue;

            UpdateSearch(contract);
            CheckObjective(contract);
            if (contract.StageDone)
                NextStage(contract);

            if (contract.Status != WGContractStatus.Active || now < contract.Deadline)
                continue;

            // A response runs out with the job it answers. That job fails first, which settles the response.
            if (Objective(contract) is WGContractResponse && Opponent(contract) is { } source && now >= source.Deadline)
                Fail(source, "wg-contract-reason-expired");
            Fail(contract, "wg-contract-reason-expired");
        }

        UpdateDepartures(now);
    }

    private void RefreshOffers(TimeSpan now)
    {
        foreach (var contract in _contracts.Values.ToList())
        {
            if (contract.Status != WGContractStatus.Offered)
                continue;

            if (now < contract.Deadline && !TerminatingOrDeleted(contract.Home) && !QuarryLost(contract) && !LostOpportunity(contract))
            {
                PriceHunt(contract);
                continue;
            }

            // A follow-up never held a board slot, so its expiry doesn't hold the contractor back.
            if (contract.ReservedFor != null)
            {
                ReleaseHeld(contract);
                _contracts.Remove(contract.Id);
                _dirty = true;
            }
            else
                RemoveOffer(contract);
        }

        if (BoardStation() is null)
            return;

        PickShortHanded(ContractorHomes());
        if (_offerQueue.Count == 0)
        {
            foreach (var contractor in _proto.EnumeratePrototypes<WGContractorPrototype>())
                _offerQueue.Enqueue(contractor.ID);
        }

        QueueChapters();
        TopUpSectorStories(now);
    }

    /// <summary>
    /// Carries the offer pass on: one contractor a tick, then a few characters' stories a tick. All of it in one tick
    /// took about 90 ms with 110 players in.
    /// </summary>
    private void StepOffers(TimeSpan now)
    {
        if (_offerQueue.TryDequeue(out var id))
        {
            if (_proto.TryIndex<WGContractorPrototype>(id, out var contractor))
                FillOffers(contractor, now);
            return;
        }

        for (var i = 0; i < _chapterBatch && _chapterQueue.TryDequeue(out var holder); i++)
            PostChapters(holder);
    }

    /// <summary>Posts one offer for a contractor with room for it on the board.</summary>
    private void FillOffers(WGContractorPrototype contractor, TimeSpan now)
    {
        if (now < _nextOffer.GetValueOrDefault(contractor.ID) || now < _offerRetry.GetValueOrDefault(contractor.ID)
            || BoardStation() is not { } board)
            return;

        var homes = ContractorHomes();
        if (!homes.ContainsKey(contractor.ID))
            return;

        // Stories, sector events and admin offers don't count against a contractor's offers.
        var posted = _contracts.Values.Count(c => c.Status == WGContractStatus.Offered && c.ReservedFor == null && c.Story == null
                                                  && !c.AdminPosted && Objective(c) is not WGContractResponse && _proto.Index(c.Prototype).Contractor == contractor.ID);
        if (posted >= contractor.Offers)
            return;

        if (RollOffer(contractor, homes, board, _players.PlayerCount, now) is not { } offer)
        {
            // Each failed roll searched the sector for a site, so it isn't repeated every pass.
            _offerRetry[contractor.ID] = now + OfferRetry;
            return;
        }

        StartFirstLook(offer, contractor.ID, now);
        Log.Debug($"Posted contract #{offer.Id} {offer.Prototype} for {offer.Reward}.");
        _contracts[offer.Id] = offer;
        _dirty = true;
    }

    private void RemoveOffer(WGContract contract)
    {
        _contracts.Remove(contract.Id);
        // Only an offer that held one of the contractor's places holds back the next.
        if (contract.ReservedFor == null && contract.Story == null && !contract.AdminPosted)
            _nextOffer[_proto.Index(contract.Prototype).Contractor] = _timing.CurTime + RefillDelay;
        _dirty = true;
    }

    /// <summary>Rolls one offer for a contractor, avoiding <paramref name="except"/> where possible and staying under <paramref name="maxTier"/>.</summary>
    private WGContract? RollOffer(WGContractorPrototype contractor, Dictionary<string, EntityUid> homes, EntityUid board, int players,
        TimeSpan now, ProtoId<WGContractPrototype>? except = null, int? maxTier = null)
    {
        var posted = _contracts.Values.Where(c => c.Status == WGContractStatus.Offered && (contractor.ID != Fixer || c.ReservedFor == null))
            .Select(c => c.Prototype.Id).ToHashSet();
        var templates = _proto.EnumeratePrototypes<WGContractPrototype>()
            // Weight 0 marks a chain link, posted only as a follow-up.
            .Where(t => t.Contractor == contractor.ID && t.Weight > 0 && t.MinPlayers <= players && PresetAllows(t)
                        && (maxTier is not { } tier || t.Tier <= tier))
            .ToList();
        if (contractor.ID == Fixer && except is { } replaced)
            templates.RemoveAll(t => t.ID == replaced.Id);

        // Keep a first job in circulation and rotate only one premium offer at a time.
        if (contractor.ID == Fixer)
        {
            var tiers = posted.Select(id => _proto.Index<WGContractPrototype>(id))
                .Where(t => t.Contractor == Fixer).Select(t => t.Tier).ToHashSet();
            if (tiers.Contains(5))
                templates.RemoveAll(t => t.Tier == 5);

            // Keep two different starter jobs available while the repeat timer runs.
            var starters = templates.Count(t => t.Tier == 1 && posted.Contains(t.ID));
            foreach (var tier in new[] { 1, 2, 5, 3, 4 })
            {
                if (tier == 1 ? starters >= 2 : tiers.Contains(tier))
                    continue;

                var options = templates.Where(t => t.Tier == tier && !posted.Contains(t.ID)).ToList();
                while (options.Count > 0)
                {
                    var option = PickWeighted(options);
                    if (Build(option, homes, board, now) is { } offer)
                        return offer;

                    options.Remove(option);
                    templates.Remove(option);
                }
            }
        }

        // Repeat a template only when nothing else fits.
        var fresh = templates.Where(t => !posted.Contains(t.ID)).ToList();
        if (fresh.Count > 0)
            templates = fresh;

        if (except is { } skip && templates.Any(t => t.ID != skip.Id))
            templates.RemoveAll(t => t.ID == skip.Id);

        for (var attempt = 0; attempt < 4 && templates.Count > 0; attempt++)
        {
            var template = PickWeighted(templates);
            templates.Remove(template);
            if (Build(template, homes, board, now) is { } contract)
                return contract;
        }

        return null;
    }

    /// <summary>Posts an offer from a template now, for admins and tests; null if the round can't give it.</summary>
    public WGContract? PostOffer(ProtoId<WGContractPrototype> id)
    {
        if (!_proto.TryIndex(id, out var template) || BoardStation() is not { } board
            || Build(template, ContractorHomes(), board, _timing.CurTime) is not { } contract)
            return null;

        _contracts[contract.Id] = contract;
        _dirty = true;
        return contract;
    }

    /// <summary>
    /// An offer from a template with its ends, counts and pay fixed, or null if the round cannot give it. A chain link
    /// passes the site its last link held, so a planetside roll keeps it.
    /// </summary>
    private WGContract? Build(WGContractPrototype template, Dictionary<string, EntityUid> homes, EntityUid board, TimeSpan now,
        (EntityUid Ground, string World, int Index)? held = null)
    {
        if (!homes.TryGetValue(template.Contractor, out var home))
            return null;

        var contract = new WGContract
        {
            Id = _nextId,
            Prototype = template.ID,
            Home = home,
            Reward = _random.Next(template.Reward.X, Math.Max(template.Reward.X, template.Reward.Y) + 1),
            Deposit = template.Deposit,
            Duration = TimeSpan.FromMinutes(template.Minutes),
            Deadline = now + OfferLifetimeMin + (OfferLifetimeMax - OfferLifetimeMin) * _random.NextDouble(),
        };

        if (held is { } site)
        {
            contract.PlanetGround = site.Ground;
            contract.PlanetWorld = site.World;
            contract.PreferredSite = site.Index;
        }

        if (!TryRoll(contract, template, homes, board) || !RollArea(contract, template))
            return null;

        // Fixed with the rest of the pay, so the board shows what the job pays.
        contract.Reward = (int) Math.Round(contract.Reward * HazardPay(contract) / 50.0) * 50;
        _nextId++;
        return contract;
    }

    private WGContractPrototype PickWeighted(List<WGContractPrototype> templates)
    {
        var total = templates.Sum(t => Math.Max(0f, t.Weight));
        var roll = _random.NextFloat() * total;
        foreach (var template in templates)
        {
            roll -= Math.Max(0f, template.Weight);
            if (roll <= 0f)
                return template;
        }

        return templates[^1];
    }
}
