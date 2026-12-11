using System.Linq;
using Content.Server._NF.Bank;
using Content.Server._WG.Encounters;
using Content.Server._WG.Encounters.Systems;
using Content.Server._WG.NpcCrew.Systems;
using Content.Server.Administration.Logs;
using Content.Server.Cargo.Systems;
using Content.Server.Chat.Managers;
using Content.Server.Popups;
using Content.Server.Station.Systems;
using Content.Shared._Mono.Company;
using Content.Shared._WG.Contracts;
using Content.Shared.Chat;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Maps;
using Content.Shared.Mind;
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

    /// <summary>Standing points needed for each rank, lowest first: Hostile, Distrusted, Applicant and up.</summary>
    public static readonly int[] RankThresholds = [int.MinValue, -5, 0, 1, 3, 6, 10];

    private static readonly string[] RankNames =
    [
        "wg-contract-rank-hostile", "wg-contract-rank-distrusted", "wg-contract-rank-applicant", "wg-contract-rank-junior",
        "wg-contract-rank-member", "wg-contract-rank-experienced", "wg-contract-rank-senior",
    ];

    /// <summary>Standing never goes beyond these.</summary>
    public const int MinStanding = -20;
    public const int MaxStanding = 40;

    /// <summary>How long a contractor waits to post again after an offer leaves the board.</summary>
    private static readonly TimeSpan RefillDelay = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan OfferLifetimeMin = TimeSpan.FromMinutes(20);
    private static readonly TimeSpan OfferLifetimeMax = TimeSpan.FromMinutes(35);
    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan OfferInterval = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan UiInterval = TimeSpan.FromSeconds(5);

    /// <summary>Ended contracts kept for each holder's history.</summary>
    private const int HistoryLength = 12;

    private readonly Dictionary<int, WGContract> _contracts = new();
    private readonly Dictionary<WGContractHolder, Dictionary<string, int>> _standing = new();
    private readonly Dictionary<WGContractHolder, int> _owed = new();
    private readonly Dictionary<WGContractHolder, List<WGContract>> _history = new();
    private readonly Dictionary<string, TimeSpan> _nextOffer = new();
    private int _nextId = 1;
    private TimeSpan _nextCheck;
    private TimeSpan _nextOffers;
    private TimeSpan _nextUi;
    private bool _dirty;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        InitializeObjectives();
        InitializeUi();
        InitializePersistence();
        InitializeDropPods();
    }

    private void OnRoundRestart(RoundRestartCleanupEvent ev)
    {
        _contracts.Clear();
        _standing.Clear();
        _loaded.Clear();
        _loading.Clear();
        _generation++;
        _owed.Clear();
        _history.Clear();
        _nextOffer.Clear();
        _departures.Clear();
        _nextId = 1;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        if (now >= _nextCheck)
        {
            _nextCheck = now + CheckInterval;
            CheckActive(now);
        }

        if (now >= _nextOffers)
        {
            _nextOffers = now + OfferInterval;
            RefreshOffers(now);
        }

        if (_dirty || now >= _nextUi)
        {
            _nextUi = now + UiInterval;
            _dirty = false;
            UpdateMarkers();
            PushAll();
        }
    }

    /// <summary>Every contract this round, offered, live or ended.</summary>
    public IEnumerable<WGContract> All => _contracts.Values;

    public WGContract? Get(int id) => _contracts.GetValueOrDefault(id);

    /// <summary>The character a mob is played as, if it has a player and a name. Never a ghost.</summary>
    public WGContractHolder? HolderOf(EntityUid mob)
    {
        if (HasComp<Content.Shared.Ghost.GhostComponent>(mob)
            || !_mind.TryGetMind(mob, out _, out var mind) || mind.UserId is not { } user || mind.CharacterName is not { } name)
            return null;

        return new WGContractHolder(user, name);
    }

    /// <summary>The mob a holder plays now, if they are in the round as that character.</summary>
    public EntityUid? MobOf(WGContractHolder holder)
    {
        if (!_mind.TryGetMind(holder.User, out var mind) || mind.Value.Comp.CharacterName != holder.Character)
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

    public static int RankOf(int points)
    {
        var rank = 0;
        for (var i = 0; i < RankThresholds.Length; i++)
        {
            if (points >= RankThresholds[i])
                rank = i;
        }

        return rank;
    }

    /// <summary>The rank a tier needs: Distrusted for tier 1, Applicant for 2, one more per tier.</summary>
    public static int RankForTier(int tier) => Math.Clamp(tier, 1, RankThresholds.Length - 2);

    public static string RankName(int rank) => RankNames[Math.Clamp(rank, 0, RankNames.Length - 1)];

    /// <summary>Moves a character's standing with a contractor and saves it.</summary>
    private void AddStanding(WGContractHolder holder, string contractor, int points)
    {
        if (points == 0)
            return;

        var standing = _standing.GetOrNew(holder);
        standing[contractor] = Math.Clamp(standing.GetValueOrDefault(contractor) + points, MinStanding, MaxStanding);
        if (_loaded.Contains(holder))
            SaveStanding(holder, contractor);
        else
            _ = LoadStanding(holder); // A failed or missed load: merge this change with the stored row and save it.
    }

    /// <summary>Why a character cannot take an offer, or null if they can. The mob is checked for company membership.</summary>
    public string? Locked(WGContractHolder? holder, WGContract contract, EntityUid? mob = null, (int Size, int Slots, int Held)? crew = null)
    {
        if (holder is not { } who)
            return Loc.GetString("wg-contract-locked-no-character");

        var proto = _proto.Index(contract.Prototype);
        var contractor = _proto.Index(proto.Contractor);
        if (!OfferedTo(contract, who.User))
            return Loc.GetString("wg-contract-error-gone");

        if (contractor.Companies.Count > 0
            && (mob is not { } body || CompOrNull<CompanyComponent>(body)?.CompanyName.Id is not { } company
                || !contractor.Companies.Any(c => c.Id == company)))
            return Loc.GetString("wg-contract-locked-company", ("contractor", Loc.GetString(contractor.Name)));

        var rank = RankOf(Standing(who, proto.Contractor));
        if (rank == 0)
            return Loc.GetString("wg-contract-locked-hostile", ("contractor", Loc.GetString(contractor.Name)));

        var needed = RankForTier(proto.Tier);
        if (rank < needed)
            return Loc.GetString("wg-contract-locked-rank", ("rank", Loc.GetString(RankName(needed))));

        var (size, slots, held) = crew ?? CrewSlots(who.User);
        if (size < proto.MinCrew)
            return Loc.GetString("wg-contract-locked-crew", ("needed", proto.MinCrew), ("size", size));

        if (proto.Requires.Count > 0 && (mob is { } carrier ? Missing(carrier, proto) : proto.Requires) is { Count: > 0 } missing)
            return Loc.GetString("wg-contract-locked-requires", ("items", string.Join(", ", missing.Select(r => Loc.GetString(r.Name)))));

        if (held >= slots)
            return Loc.GetString("wg-contract-locked-full", ("max", slots));

        // Kept on the board while every site is taken, rather than lost when it fails to start.
        if (proto.Objective.Planet is { } planet && proto.Objective is not (WGContractSweep or WGContractSupply) && !SiteOpen(contract, planet))
            return Loc.GetString("wg-contract-locked-no-site");

        return null;
    }

    /// <summary>Accepts an offer for the character a mob plays, at a board. Returns why not, or null once accepted.</summary>
    public string? TryAccept(EntityUid mob, int id, EntityUid board)
    {
        if (HolderOf(mob) is not { } holder)
            return Loc.GetString("wg-contract-locked-no-character");

        // Only at a board its contractor posts on, since cargo spawns beside the board.
        if (!_contracts.TryGetValue(id, out var contract) || contract.Status != WGContractStatus.Offered
            || !BoardPosts(board, contract))
            return Loc.GetString("wg-contract-error-gone");

        if (Locked(holder, contract, mob) is { } locked)
            return locked;

        if (!FieldSiteOpen(board, contract))
            return Loc.GetString("wg-contract-locked-no-site");

        if (contract.Deposit > 0 && !_bank.TryBankWithdraw(mob, contract.Deposit))
            return Loc.GetString("wg-contract-error-deposit", ("deposit", contract.Deposit));

        return Begin(mob, holder, contract, board);
    }

    /// <summary>Gives an offer to the character a mob plays with no checks and no deposit, for admins and tests.</summary>
    public bool ForceAccept(EntityUid mob, int id, EntityUid board)
    {
        if (HolderOf(mob) is not { } holder || !_contracts.TryGetValue(id, out var contract)
            || contract.Status != WGContractStatus.Offered)
            return false;

        contract.Deposit = 0;
        return Begin(mob, holder, contract, board) == null;
    }

    /// <summary>Makes an offer live for its holder and puts its objective in the world. Returns why not, or null.</summary>
    private string? Begin(EntityUid mob, WGContractHolder holder, WGContract contract, EntityUid board)
    {
        var now = _timing.CurTime;
        var offerDeadline = contract.Deadline;
        // A start that rolls another world must not leave the offer pointing there when it fails.
        var offerGround = contract.PlanetGround;
        var offerWorld = contract.PlanetWorld;
        contract.Status = WGContractStatus.Active;
        contract.User = holder.User;
        contract.Character = holder.Character;
        contract.Company = CompOrNull<CompanyComponent>(mob)?.CompanyName.Id;
        contract.Accepted = now;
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
                _bank.TryBankDeposit(mob, contract.Deposit);

            // A courier run can fail after spawning some of its packages.
            Cleanup(contract);
            contract.Status = WGContractStatus.Offered;
            contract.User = null;
            contract.Character = string.Empty;
            contract.Company = null;

            // A planetside offer whose sites are all taken stays up for when one comes free.
            if (_proto.Index(contract.Prototype).Objective.Planet != null)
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

        // Read before a parcel is handed over: where the cargo was just left, which a PDA taker may be far from.
        contract.Pickup = contract.Items.Select(item => _station.GetOwningStation(item)).FirstOrDefault(station => station != null);
        if (contract.Items.FirstOrDefault() is { Valid: true } parcel && HasComp<WGContractParcelComponent>(parcel))
            HandParcel(parcel, mob);

        _nextOffer[_proto.Index(contract.Prototype).Contractor] = now + RefillDelay;
        _adminLog.Add(LogType.Action, LogImpact.Low,
            $"{ToPrettyString(mob):player} accepted contract #{contract.Id} {contract.Prototype} for {contract.Reward}, deposit {contract.Deposit}, "
            + $"cargo at {(contract.Pickup is { } pickup ? ToPrettyString(pickup) : "none")}");
        Tell(holder, Loc.GetString("wg-contract-accepted", ("title", Title(contract)), ("deadline", (int) contract.Duration.TotalMinutes)));
        if (contract.Pickup is { } cargo && contract.Items.Any(item => !HasComp<WGContractParcelComponent>(item)))
            Tell(holder, Loc.GetString("wg-contract-accepted-cargo", ("station", StationName(cargo))));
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

        var holder = new WGContractHolder(user, contract.Character);
        var proto = _proto.Index(contract.Prototype);
        // Read before End clears the contract's items and gives its site back.
        contract.Reward += ArtifactBonus(contract);
        var site = (contract.PlanetGround, contract.PlanetWorld, contract.PlanetSite ?? SweepEndSite(contract));
        End(contract, WGContractStatus.Completed);

        var crew = PaidCrew(holder);
        var pool = CrewPool((int) Math.Round(contract.Reward * contract.PayFactor), proto, crew.Count);
        // A crew that shrank below the minimum is paid the minimum crew's shares; the missing members' go unpaid.
        var shares = Shares(proto, crew.Count);
        var share = pool / shares;
        var remainder = pool - share * shares;
        foreach (var member in crew)
        {
            var earned = share + (member == holder ? remainder : 0);
            var cut = CompanyCut(member, earned);
            var pay = earned - cut + (member == holder ? contract.Deposit : 0);
            var paid = Pay(member, pay);
            if (paid)
                _companies.PayCut(SessionOf(member), cut, "contract");
            else if (cut > 0)
            {
                // Owed pay is held whole; the company only takes from pay that lands.
                _owed[member] += cut;
                pay += cut;
                cut = 0;
            }
            AddStanding(member, proto.Contractor, proto.Tier >= 3 ? 2 : 1);
            foreach (var (rival, cost) in proto.Harms)
            {
                AddStanding(member, rival, -cost);
            }

            Tell(member, Loc.GetString(paid ? "wg-contract-completed" : "wg-contract-completed-owed",
                ("title", Title(contract)), ("pay", pay), ("crew", crew.Count), ("cut", cut)));
        }

        if (proto.Credits > 0 && proto.CreditEntity is { } credits && MobOf(holder) is { } mob)
            GiveCredits(mob, credits, proto.Credits);

        PostFollowUp(holder, proto, site);

        _adminLog.Add(LogType.Action, LogImpact.Low,
            $"Contract #{contract.Id} {contract.Prototype} completed by {holder.Character} ({user}): {pool} split {shares} ways among {crew.Count}, deposit {contract.Deposit} returned");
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
            Pay(holder, contract.Deposit);

        Tell(holder, Loc.GetString("wg-contract-void", ("title", Title(contract)), ("reason", Loc.GetString(reason)),
            ("deposit", contract.Deposit)));
        _adminLog.Add(LogType.Action, LogImpact.Low,
            $"Contract #{contract.Id} {contract.Prototype} held by {holder.Character} ({user}) was called off: {reason}, deposit {contract.Deposit} returned");
    }

    /// <summary>Closes a live contract, clears what it put in the world and files it in its holder's history.</summary>
    private void End(WGContract contract, WGContractStatus status)
    {
        contract.Status = status;
        contract.Ended = _timing.CurTime;
        if (contract.User is { } user)
        {
            var holder = new WGContractHolder(user, contract.Character);
            if (status is WGContractStatus.Failed or WGContractStatus.Abandoned)
                AddStanding(holder, _proto.Index(contract.Prototype).Contractor, -1);

            var history = _history.GetOrNew(holder);
            history.Insert(0, contract);
            if (history.Count > HistoryLength)
                history.RemoveAt(history.Count - 1);
        }

        Cleanup(contract);
        _contracts.Remove(contract.Id);
        _dirty = true;
    }

    /// <summary>Pays a holder into their bank, or owes it to them until they can be paid.</summary>
    private bool Pay(WGContractHolder holder, int amount)
    {
        if (amount <= 0)
            return true;

        if (MobOf(holder) is { } mob && _bank.TryBankDeposit(mob, amount))
            return true;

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

    /// <summary>Pays what a holder is owed, if they can be paid now.</summary>
    private void PayOwed(WGContractHolder holder)
    {
        if (!_owed.TryGetValue(holder, out var owed) || MobOf(holder) is not { } mob || !_bank.TryBankDeposit(mob, owed))
            return;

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

            CheckObjective(contract);
            if (contract.Status == WGContractStatus.Active && now >= contract.Deadline)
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

            if (now < contract.Deadline && !TerminatingOrDeleted(contract.Home) && !QuarryLost(contract))
            {
                PriceHunt(contract);
                continue;
            }

            // A follow-up never held a board slot, so its expiry doesn't hold the contractor back.
            if (contract.ReservedFor != null)
            {
                ReleaseHeld(contract);
                _contracts.Remove(contract.Id);
            }
            else
                RemoveOffer(contract);
        }

        if (BoardStation() is not { } board)
            return;

        var homes = ContractorHomes();
        var players = _players.PlayerCount;
        foreach (var contractor in _proto.EnumeratePrototypes<WGContractorPrototype>())
        {
            if (!homes.ContainsKey(contractor.ID) || now < _nextOffer.GetValueOrDefault(contractor.ID))
                continue;

            var posted = _contracts.Values.Count(c => c.Status == WGContractStatus.Offered && c.ReservedFor == null
                                                      && _proto.Index(c.Prototype).Contractor == contractor.ID);
            if (posted >= contractor.Offers)
                continue;

            if (RollOffer(contractor, homes, board, players, now) is { } offer)
            {
                Log.Debug($"Posted contract #{offer.Id} {offer.Prototype} for {offer.Reward}.");
                _contracts[offer.Id] = offer;
                _dirty = true;
            }
        }
    }

    private void RemoveOffer(WGContract contract)
    {
        _contracts.Remove(contract.Id);
        _nextOffer[_proto.Index(contract.Prototype).Contractor] = _timing.CurTime + RefillDelay;
        _dirty = true;
    }

    /// <summary>Rolls one offer for a contractor from its templates that fit the round, or null if none do.</summary>
    private WGContract? RollOffer(WGContractorPrototype contractor, Dictionary<string, EntityUid> homes, EntityUid board, int players,
        TimeSpan now)
    {
        var posted = _contracts.Values.Where(c => c.Status == WGContractStatus.Offered).Select(c => c.Prototype.Id).ToHashSet();
        var templates = _proto.EnumeratePrototypes<WGContractPrototype>()
            // Weight 0 marks a chain link, posted only as a follow-up.
            .Where(t => t.Contractor == contractor.ID && t.Weight > 0 && t.MinPlayers <= players && PresetAllows(t))
            .ToList();
        // Repeat a template only when nothing else fits.
        var fresh = templates.Where(t => !posted.Contains(t.ID)).ToList();
        if (fresh.Count > 0)
            templates = fresh;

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

        if (!TryRoll(contract, template, homes, board))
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
