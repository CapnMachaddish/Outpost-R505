using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Server._NF.Bank;
using Content.Server._WG.Contracts;
using Content.Server._WG.Encounters.Systems;
using Content.Server._WG.Newbie;
using Content.Server.Administration.Logs;
using Content.Server.CartridgeLoader;
using Content.Server.CrewManifest;
using Content.Server.Crescent.Chat;
using Content.Server.Popups;
using Content.Server.Preferences.Managers;
using Content.Server.Radio.EntitySystems;
using Content.Shared._Mono.Company;
using Content.Shared._Mono.Ships.Components;
using Content.Shared._Mono.Traits.Physical;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.Newbie;
using Content.Shared._WG.RoundSetup;
using Content.Shared._WG.VgContracts;
using Content.Shared.CartridgeLoader;
using Content.Shared.CCVar;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Mobs.Systems;
using Content.Shared.Preferences;
using Content.Shared.Radio;
using Content.Shared.Roles;
using Content.Shared.Roles.Jobs;
using Content.Shared.Shuttles.Components;
using Robust.Server.GameObjects;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.VgContracts;

/// <summary>
/// The Viper Group's contract book. A client posts work, a Viper signs it, and money moves from one bank to the
/// other on the agreed terms. Secured funds stay in the client account until verified.
/// </summary>
public sealed partial class WGVgContractSystem : EntitySystem
{
    [Dependency] private WGContractSystem _holders = default!;
    [Dependency] private WGPlayerShipSystem _ships = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private WGNewbieTagSystem _newbie = default!;
    [Dependency] private BankSystem _bank = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IServerPreferencesManager _prefs = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private RadioSystem _radio = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedJobSystem _jobs = default!;
    [Dependency] private CartridgeLoaderSystem _cartridgeLoader = default!;
    [Dependency] private CrewManifestSystem _manifest = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    public static readonly ProtoId<CompanyPrototype> ViperCompany = "TheViperGroup";

    /// <summary>How long a client has to pay for finished work before the Vipers may mark them.</summary>
    public static readonly TimeSpan Grace = TimeSpan.FromMinutes(5);

    private readonly Dictionary<int, WGVgContract> _contracts = new();
    private int _nextId = 1;
    private int _closings;

    /// <summary>Money that has reached the Vipers this round, less what drops paid back.</summary>
    private readonly Dictionary<NetUserId, Queue<TimeSpan>> _posts = new();
    private readonly Dictionary<NetUserId, Queue<TimeSpan>> _lookups = new();
    private long _take;
    private TimeSpan _nextCheck;

    public IEnumerable<WGVgContract> All => _contracts.Values;

    /// <summary>What the Group has taken in this round.</summary>
    public long Earned => _take;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        SubscribeLocalEvent<WGContractHolderRenamedEvent>(OnHolderRenamed);
        InitializeDispatch();
        InitializeObjectives();
        InitializeUi();
    }

    /// <summary>A renamed character's body goes on under the new name, so its contracts, accounts and mark follow it.</summary>
    private void OnHolderRenamed(ref WGContractHolderRenamedEvent ev)
    {
        var (from, to) = (ev.From, ev.To);
        foreach (var contract in _contracts.Values)
        {
            if (contract.Client == from)
                contract.Client = to;
            if (contract.Signer == from)
                contract.Signer = to;
            if (contract.Assigned == from)
                contract.Assigned = to;
            if (contract.Accounts.Remove(from, out var account))
                contract.Accounts[to] = account;

            var crew = contract.Crew.IndexOf(from);
            if (crew >= 0 && contract.Crew.Contains(to))
                contract.Crew.RemoveAt(crew);
            else if (crew >= 0)
                contract.Crew[crew] = to;

            foreach (var target in contract.Targets)
            {
                if (target.Person == from)
                    target.Person = to;
            }
        }

        if (_betrayers.Remove(from, out var marked))
            _betrayers[to] = marked;

        PushAll();
    }

    /// <summary>
    /// The book is emptied before the old round's entities are deleted, so a ship deleted with the round finds no
    /// contract to finish.
    /// </summary>
    private void OnRoundRestart(RoundRestartCleanupEvent ev)
    {
        _bank.ClearViperHolds();
        _posts.Clear();
        _lookups.Clear();
        foreach (var panel in _panels.ToArray())
            panel.Close();
        _contracts.Clear();
        _nextCheck = TimeSpan.Zero;
        _betrayers.Clear();
        _lastSaid.Clear();
        _nextId = 1;
        _closings = 0;
        _take = 0;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextCheck)
            return;

        _nextCheck = _timing.CurTime + TimeSpan.FromSeconds(1);
        foreach (var panel in _panels.ToArray())
        {
            if (!panel.InRange())
                panel.Close();
        }
        if (_contracts.Count == 0)
            return;

        ExpireContracts(_shift.Active);
        CheckObjectives();
        KeepBetrayersMarked();
    }

    public WGVgContract? Get(int id) => _contracts.GetValueOrDefault(id);

    /// <summary>Whether a body is a played member of the Viper Group. Ships carry the company too, hence the mind.</summary>
    public bool IsViper(EntityUid mob)
    {
        return TryComp<CompanyComponent>(mob, out var company) && company.CompanyName == ViperCompany
            && _holders.HolderOf(mob) != null;
    }

    /// <summary>The body a character is played in now. Never a ghost.</summary>
    private EntityUid? Body(WGContractHolder holder)
    {
        return _holders.MobOf(holder) is { } mob && !HasComp<GhostComponent>(mob) ? mob : null;
    }

    /// <summary>
    /// Whether a contract is kept from a Viper: a cull that names them. The rest of the Group sees it, and the one
    /// it is on is told no more than any other target.
    /// </summary>
    private static bool Hidden(WGVgContract contract, WGContractHolder viper)
    {
        return contract.Kind == WGVgContractKind.Cull && contract.Client != viper
            && contract.Targets.Any(t => t.Person == viper);
    }

    private bool TryLive(int id, [NotNullWhen(true)] out WGVgContract? contract)
    {
        return _contracts.TryGetValue(id, out contract) && contract.Live && !contract.Saving
            && (contract.Status == WGVgContractStatus.Owed || CanWork(contract));
    }

    private bool CanWork(WGVgContract contract) => !_shift.Active && contract.Expires > _timing.CurTime;

    private string NoContract => Loc.GetString("wg-vg-contracts-error-gone");

    /// <summary>Puts a new contract on the book. Returns why not, or null. Nothing is charged.</summary>
    public string? Post(EntityUid mob, WGVgContractPostMessage form, out WGVgContract? posted)
    {
        posted = null;
        if (_holders.HolderOf(mob) is not { } client)
            return Loc.GetString("wg-vg-contracts-error-no-character");

        if (_shift.Active)
            return Loc.GetString("wg-vg-contracts-error-shift");

        if (!_posts.TryGetValue(client.User, out var posts))
            _posts[client.User] = posts = new Queue<TimeSpan>();
        while (posts.TryPeek(out var postedAt) && postedAt + TimeSpan.FromMinutes(1) <= _timing.CurTime)
            posts.Dequeue();
        if (posts.Count >= 6)
            return Loc.GetString("wg-vg-contracts-error-post-limit");
        if (form.Kind != WGVgContractKind.Custom)
        {
            if (!_lookups.TryGetValue(client.User, out var lookups))
                _lookups[client.User] = lookups = new Queue<TimeSpan>();
            while (lookups.TryPeek(out var lookup) && lookup + TimeSpan.FromMinutes(1) <= _timing.CurTime)
                lookups.Dequeue();
            if (lookups.Count >= 16)
                return Loc.GetString("wg-vg-contracts-error-post-limit");
            lookups.Enqueue(_timing.CurTime);
        }

        if (_betrayers.ContainsKey(client))
            return Loc.GetString("wg-vg-contracts-error-betrayer");

        if (!Enum.IsDefined(form.Kind) || !Enum.IsDefined(form.PayMode))
            return NoContract;

        if (_contracts.Values.Count(c => c.Live && c.Client == client) >= WGVgContractRules.MaxLive)
            return Loc.GetString("wg-vg-contracts-error-too-many", ("max", WGVgContractRules.MaxLive));

        if (form.Price < WGVgContractRules.MinPrice || form.Price > WGVgContractRules.MaxPrice)
        {
            return Loc.GetString("wg-vg-contracts-error-price", ("min", WGVgContractRules.MinPrice),
                ("max", WGVgContractRules.MaxPrice));
        }

        // A bank hold protects new players from advances and debt flags.
        if (IsNew(client.User) && form.PayMode != WGVgPayMode.Secured)
            return Loc.GetString("wg-vg-contracts-error-new-player-pay");

        var contract = new WGVgContract
        {
            Expires = _timing.CurTime + OfferLifetime,
            Kind = form.Kind,
            PayMode = form.PayMode,
            Client = client,
            Price = form.Price,
            Details = Clean(form.Details, WGVgContractRules.MaxDetails),
        };

        var error = form.Kind switch
        {
            WGVgContractKind.Custom => FillCustom(contract, form),
            WGVgContractKind.Hull => FillShips(contract, form),
            _ => FillPeople(contract, form),
        };
        if (error != null)
            return error;

        var required = SigningCost(contract, contract.Price);
        if (!BindAccount(contract, client) || !CanCover(client, required))
            return Loc.GetString("wg-vg-contracts-error-cover", ("amount", required));

        posts.Enqueue(_timing.CurTime);
        contract.Id = _nextId++;
        _contracts[contract.Id] = contract;
        posted = contract;
        _adminLog.Add(LogType.Action, LogImpact.Medium,
            $"{ToPrettyString(mob):player} posted Viper contract #{contract.Id} ({contract.Kind}, {contract.PayMode}, {contract.Price}): {Summary(contract)}");
        NotifyVipers(contract,
            Loc.GetString("wg-vg-contracts-notify-posted", ("id", contract.Id), ("price", contract.Price)));
        PushAll();
        return null;
    }

    private string? FillCustom(WGVgContract contract, WGVgContractPostMessage form)
    {
        contract.Title = Clean(form.Title, WGVgContractRules.MaxTitle);
        return contract.Title.Length == 0 ? Loc.GetString("wg-vg-contracts-error-title") : null;
    }

    private string? FillPeople(WGVgContract contract, WGVgContractPostMessage form)
    {
        if (form.People.Count == 0 || form.People.Count > WGVgContractRules.MaxTargets)
            return Loc.GetString("wg-vg-contracts-error-target-count", ("max", WGVgContractRules.MaxTargets));

        foreach (var sent in form.People)
        {
            var name = Clean(sent, WGVgContractRules.MaxName);
            if (FindCharacter(name) is not { } found)
                return Loc.GetString("wg-vg-contracts-error-no-person", ("name", name));

            if (contract.Targets.Any(t => t.Person == found))
                return Loc.GetString("wg-vg-contracts-error-repeat", ("name", found.Character));

            if (contract.Kind == WGVgContractKind.Cull)
            {
                if (found == contract.Client)
                    return Loc.GetString("wg-vg-contracts-error-self");

                if (!Eligible(found))
                    return Loc.GetString("wg-vg-contracts-error-new-player-target", ("name", found.Character));

                if (Body(found) is { } body && _mobState.IsDead(body))
                    return Loc.GetString("wg-vg-contracts-error-dead", ("name", found.Character));
            }

            contract.Targets.Add(new WGVgTarget { Name = found.Character, Person = found });
        }

        return null;
    }

    private string? FillShips(WGVgContract contract, WGVgContractPostMessage form)
    {
        if (form.Ships.Count == 0 || form.Ships.Count > WGVgContractRules.MaxTargets)
            return Loc.GetString("wg-vg-contracts-error-target-count", ("max", WGVgContractRules.MaxTargets));

        foreach (var sent in form.Ships)
        {
            var name = Clean(sent, WGVgContractRules.MaxName);
            EntityUid? ship = null;
            var grids = EntityQueryEnumerator<MapGridComponent>();
            while (grids.MoveNext(out var grid, out _))
            {
                if (!string.Equals(Name(grid), name, StringComparison.OrdinalIgnoreCase) || !Listed(grid))
                    continue;

                if (ship != null)
                    return Loc.GetString("wg-vg-contracts-error-no-ship");
                ship = grid;
            }

            if (ship == null || HasComp<WGNewbieShipComponent>(ship.Value))
                return Loc.GetString("wg-vg-contracts-error-no-ship");

            if (contract.Targets.Any(t => t.Ship == ship))
                return Loc.GetString("wg-vg-contracts-error-repeat", ("name", name));

            contract.Targets.Add(new WGVgTarget { Name = Name(ship.Value), Ship = ship });
        }

        return null;
    }

    /// <summary>
    /// The character of that name in this round, whatever the case it was sent in. Read from minds, so someone
    /// dead, out of their body or disconnected can still be named. An observer who never took a body cannot.
    /// </summary>
    private WGContractHolder? FindCharacter(string name)
    {
        if (name.Length == 0)
            return null;

        WGContractHolder? match = null;
        var minds = EntityQueryEnumerator<MindComponent>();
        while (minds.MoveNext(out var mindId, out var mind))
        {
            if (Character(mindId, mind) is not { } found || !string.Equals(found.Character, name, StringComparison.OrdinalIgnoreCase))
                continue;
            if (match != null && match != found)
                return null;
            match = found;
        }

        return match;
    }

    /// <summary>The character a mind plays in this round, if it has a player and is in a body or holds a job.</summary>
    private WGContractHolder? Character(EntityUid mindId, MindComponent mind)
    {
        if (mind.UserId is not { } user || mind.CharacterName is not { } character)
            return null;

        var inBody = mind.OwnedEntity is { } owned && !HasComp<GhostComponent>(owned);
        return inBody || _jobs.MindTryGetJobId(mindId, out _) ? new WGContractHolder(user, character) : null;
    }

    /// <summary>Whether a player carries the new player tag. The tag on a body comes and goes with its player, so the player is asked.</summary>
    private bool IsNew(NetUserId user)
    {
        return !_players.TryGetSessionById(user, out var session) || !_newbie.TryGetTagged(session, out var tagged) || tagged;
    }

    /// <summary>
    /// Whether a grid can be put on a hull contract: a ship someone flies, with a deed or a hull number, that
    /// shows its name on radar. A ship running dark stays off the list, or the list would give it away.
    /// </summary>
    public bool Listed(EntityUid grid)
    {
        if (!HasComp<MapGridComponent>(grid) || TerminatingOrDeleted(grid)
            || !HasComp<ShuttleDeedComponent>(grid) && !HasComp<VesselComponent>(grid)
            || !_ships.IsPlayerShip(grid))
            return false;

        return !TryComp<IFFComponent>(grid, out var iff)
            || (iff.Flags & (IFFFlags.HideLabel | IFFFlags.HideLabelAlways | IFFFlags.Hide)) == 0;
    }

    /// <summary>Offer only names that can resolve to one target. Posting checks the current state again.</summary>
    private List<string> TargetChoices(WGContractHolder viewer, WGVgContractKind kind)
    {
        var choices = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        if (kind == WGVgContractKind.Hull)
        {
            var grids = EntityQueryEnumerator<MapGridComponent>();
            while (grids.MoveNext(out var grid, out _))
            {
                if (!Listed(grid))
                    continue;

                var name = Name(grid);
                choices[name] = !choices.ContainsKey(name) && !HasComp<WGNewbieShipComponent>(grid);
            }
        }
        else if (kind is WGVgContractKind.Cull or WGVgContractKind.Extraction)
        {
            var visible = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (_cfg.GetCVar(CCVars.CrewManifestUnsecure) && _manifest.GetCrewManifest() is { } manifest)
            {
                foreach (var entry in manifest.Entries)
                    visible.Add(entry.Name);
            }

            var minds = EntityQueryEnumerator<MindComponent>();
            while (minds.MoveNext(out var id, out var mind))
            {
                if (Character(id, mind) is not { } person)
                    continue;

                var name = person.Character;
                var listed = person == viewer || visible.Contains(name) && _jobs.MindTryGetJobId(id, out _);
                choices[name] = !choices.ContainsKey(name) && listed && (kind == WGVgContractKind.Extraction
                    || person != viewer && Eligible(person) && Body(person) is { } body && !_mobState.IsDead(body));
            }
        }

        return choices.Where(p => p.Value && p.Key.Length > 0 && Clean(p.Key, WGVgContractRules.MaxName) == p.Key)
            .Select(p => p.Key).OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>The client takes an unsigned contract off the book.</summary>
    public string? Withdraw(EntityUid mob, int id)
    {
        if (!TryLive(id, out var contract) || _holders.HolderOf(mob) != contract.Client)
            return NoContract;

        if (contract.Status != WGVgContractStatus.Open)
            return Loc.GetString("wg-vg-contracts-error-signed");

        Close(contract, WGVgCloseReason.Withdrawn);
        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(mob):player} withdrew Viper contract #{id}");
        PushAll();
        return null;
    }

    /// <summary>
    /// A reported job can be disputed. Only the client or an admin can release its final payment.
    /// </summary>
    public string? Cancel(EntityUid mob, int id)
    {
        if (!TryLive(id, out var contract) || _holders.HolderOf(mob) != contract.Client)
            return NoContract;

        if (contract.Kind != WGVgContractKind.Custom)
            return Loc.GetString("wg-vg-contracts-error-signed");

        switch (contract.Status)
        {
            case WGVgContractStatus.Open:
                Close(contract, WGVgCloseReason.Withdrawn);
                break;
            case WGVgContractStatus.Active:
                Close(contract, WGVgCloseReason.Cancelled);
                break;
            case WGVgContractStatus.Awaiting:
                contract.Status = WGVgContractStatus.Disputed;
                break;
            default:
                return NoContract;
        }

        _adminLog.Add(LogType.Action, LogImpact.Medium,
            $"{ToPrettyString(mob):player} cancelled Viper contract #{id}, now {contract.Status} with {contract.Due} due");
        NotifyVipers(contract, Loc.GetString(contract.Status == WGVgContractStatus.Disputed ? "wg-vg-contracts-notify-disputed" : "wg-vg-contracts-notify-cancelled", ("id", id)));
        PushAll();
        return null;
    }

    /// <summary>A Viper names the Group's price on an open contract.</summary>
    public string? Quote(EntityUid mob, int id, int amount)
    {
        if (!IsViper(mob))
            return Loc.GetString("wg-vg-contracts-error-not-viper");

        if (!TryLive(id, out var contract) || contract.Status != WGVgContractStatus.Open
            || _holders.HolderOf(mob) is not { } viper || Hidden(contract, viper))
            return NoContract;

        if (viper == contract.Client || contract.Assigned is { } lead && lead != viper)
            return NoContract;

        if (amount < WGVgContractRules.MinPrice || amount > WGVgContractRules.MaxPrice)
        {
            return Loc.GetString("wg-vg-contracts-error-price", ("min", WGVgContractRules.MinPrice),
                ("max", WGVgContractRules.MaxPrice));
        }

        contract.Revision++;
        contract.Quote = amount == contract.Price ? 0 : amount;
        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(mob):player} quoted {amount} on Viper contract #{id}");
        Notify(contract.Client, Loc.GetString("wg-vg-contracts-notify-quote", ("id", id), ("price", amount)));
        PushAll();
        return null;
    }

    /// <summary>The client takes the Vipers' price.</summary>
    public string? Agree(EntityUid mob, int id, int expected, int revision)
    {
        if (!TryLive(id, out var contract) || _holders.HolderOf(mob) != contract.Client
            || contract.Status != WGVgContractStatus.Open || contract.Quote == 0)
            return NoContract;

        if (expected != contract.Quote || revision != contract.Revision)
            return Loc.GetString("wg-vg-contracts-error-stale");

        var before = SigningCost(contract, expected);
        if (!CanCover(contract.Client, before, contract))
            return Loc.GetString("wg-vg-contracts-error-cover", ("amount", before));

        contract.Revision++;
        contract.Price = contract.Quote;
        contract.Quote = 0;
        _adminLog.Add(LogType.Action, LogImpact.Low,
            $"{ToPrettyString(mob):player} agreed to {contract.Price} on Viper contract #{id}");
        NotifyVipers(contract, Loc.GetString("wg-vg-contracts-notify-agreed", ("id", id), ("price", contract.Price)));
        PushAll();
        return null;
    }

    /// <summary>
    /// A Viper signs. The part paid before moves from the client to them at once, and if it cannot the signing is
    /// refused. From here the terms are fixed.
    /// </summary>
    public string? Accept(EntityUid mob, int id)
    {
        if (!IsViper(mob) || _holders.HolderOf(mob) is not { } viper)
            return Loc.GetString("wg-vg-contracts-error-not-viper");

        if (!TryLive(id, out var contract) || contract.Status != WGVgContractStatus.Open)
            return NoContract;

        if (_shift.Active || contract.Expires <= _timing.CurTime)
            return NoContract;

        if (IsNew(contract.Client.User) && contract.PayMode != WGVgPayMode.Secured)
            return Loc.GetString("wg-vg-contracts-error-new-player-pay");
        if (contract.Assigned is { } assigned && assigned != viper && !Hidden(contract, viper))
            return Loc.GetString("wg-vg-contracts-error-assigned");

        if (contract.Client == viper)
            return Loc.GetString("wg-vg-contracts-error-own");

        if (Hidden(contract, viper))
            return NoContract;

        if (contract.Kind == WGVgContractKind.Cull)
        {
            // Asked again at the signing: a target may have been away, and so untagged, when the contract was posted.
            foreach (var target in contract.Targets)
            {
                if (target.Person is { } person && !Eligible(person))
                    return Loc.GetString("wg-vg-contracts-error-new-player-target", ("name", target.Name));
            }

            // A cull cannot charge for a death before signing.
            if (contract.Targets.Any(t => t.Person is { } person && (Body(person) is not { } body || _mobState.IsDead(body))))
                return Loc.GetString("wg-vg-contracts-error-all-dead");
        }

        // Check the ship again before taking an advance.
        if (contract.Kind == WGVgContractKind.Hull)
        {
            var revision = contract.Revision;
            StrikeLostShips(contract);
            if (contract.Revision != revision)
                return Loc.GetString("wg-vg-contracts-error-stale");
            if (contract.Targets.Any(t => t.State == WGVgTargetState.Pending && t.Ship is { } grid && HasComp<WGNewbieShipComponent>(grid)))
                return Loc.GetString("wg-vg-contracts-error-no-ship");
            if (!contract.Live)
                return Loc.GetString("wg-vg-contracts-error-targets-gone");
        }

        // Nobody is rescued from the place they are to be brought to.
        if (contract.Kind == WGVgContractKind.Extraction
            && contract.Targets.All(t => t.Person is { } person && Body(person) is { } body && OnCentral(body)))
            return Loc.GetString("wg-vg-contracts-error-already-there");

        if (contract.Targets.Any(t => t.State == WGVgTargetState.Gone))
            return Loc.GetString("wg-vg-contracts-error-targets-gone");

        var crew = Signers(contract, viper);
        foreach (var prior in contract.Accounts.Keys.Where(h => h != contract.Client).ToArray())
            contract.Accounts.Remove(prior);
        if (!crew.All(member => BindAccount(contract, member)
                && contract.Accounts[member].Persistent == contract.Accounts[contract.Client].Persistent))
            return Loc.GetString("wg-vg-contracts-error-no-viper");

        if (contract.PayMode == WGVgPayMode.Secured)
        {
            if (!CanCover(contract.Client, contract.Price, contract))
                return Loc.GetString("wg-vg-contracts-error-client-cannot-pay", ("amount", contract.Price));
            Hold(contract, contract.Price);
        }

        var name = Ranked(mob, viper);
        var error = Loc.GetString("wg-vg-contracts-error-client-cannot-pay", ("amount", contract.Price));
        return BeginTransfer(contract, contract.Client, new[] { viper }, contract.Before, 0,
            () => Sign(contract, viper, crew, name), error);
    }

    private void Sign(WGVgContract contract, WGContractHolder viper, List<WGContractHolder> crew, string name)
    {
        var id = contract.Id;
        contract.Status = WGVgContractStatus.Active;
        contract.Signer = viper;
        contract.SignedAt = _timing.CurTime;
        contract.Expires = contract.SignedAt + WorkLifetime;
        contract.Crew = crew;
        contract.SignerName = name;
        contract.Paid = contract.Before;
        contract.Quote = 0;
        _take += contract.Before;
        foreach (var target in contract.Targets)
        {
            target.Body = null;
            target.Away = false;
            target.Participated = false;
            target.SeenActive = false;
            target.DarkSince = null;
        }

        _adminLog.Add(LogType.Action, LogImpact.Medium,
            $"{viper.Character} ({viper.User}) signed Viper contract #{id} for {contract.Price} and was paid {contract.Before}: {Summary(contract)}");
        Notify(contract.Client,
            Loc.GetString("wg-vg-contracts-notify-signed", ("id", id), ("viper", contract.SignerName)));
        CheckObjectives();
        Settle(contract);
        PushAll();
    }

    /// <summary>
    /// The signer gives a contract up and pays back the part paid before for every target not done. With nothing
    /// done it goes back on the book for another Viper.
    /// </summary>
    public string? Drop(EntityUid mob, int id)
    {
        if (!TryLive(id, out var contract) || contract.Status != WGVgContractStatus.Active
            || _holders.HolderOf(mob) is not { } viper || contract.Signer != viper)
            return Loc.GetString("wg-vg-contracts-error-not-signer");

        var count = contract.Targets.Count;
        var repay = count == 0 ? contract.Before : 0;
        for (var i = 0; i < count; i++)
        {
            if (contract.Targets[i].State != WGVgTargetState.Done)
                repay += WGVgContractRules.Share(contract.Before, i, count);
        }

        var request = BeginTransfer(contract, viper, new[] { contract.Client }, repay, 0,
            () => FinishDrop(contract, viper, repay), Loc.GetString("wg-vg-contracts-error-cannot-repay", ("amount", repay)));
        contract.Dropping = contract.Saving;
        return request;
    }

    private void FinishDrop(WGVgContract contract, WGContractHolder viper, int repay)
    {
        var id = contract.Id;
        contract.Paid -= repay;
        _take -= repay;
        _adminLog.Add(LogType.Action, LogImpact.Medium,
            $"{viper.Character} ({viper.User}) dropped Viper contract #{id} and paid back {repay}");

        Hold(contract, contract.Due);
        if (CanWork(contract) && contract.Targets.All(t => t.State == WGVgTargetState.Pending))
        {
            contract.Status = WGVgContractStatus.Open;
            foreach (var member in contract.Crew)
                contract.Accounts.Remove(member);
            contract.Crew.Clear();
            contract.Assigned = null;
            contract.Revision++;
            contract.Expires = _timing.CurTime + OfferLifetime;
            contract.Signer = null;
            contract.SignerName = string.Empty;
        }
        else
        {
            foreach (var target in contract.Targets.Where(t => t.State is WGVgTargetState.Pending or WGVgTargetState.Review))
            {
                target.State = WGVgTargetState.Gone;
            }

            if (contract.Due > 0)
                contract.Status = WGVgContractStatus.Owed;
            else
                Close(contract, WGVgCloseReason.Dropped);
        }

        Notify(contract.Client, Loc.GetString("wg-vg-contracts-notify-dropped", ("id", id), ("amount", repay)));
        PushAll();
    }

    /// <summary>The signer reports a custom job done. With nothing left to pay it closes there.</summary>
    public string? JobDone(EntityUid mob, int id)
    {
        if (!TryLive(id, out var contract) || contract.Status != WGVgContractStatus.Active
            || contract.Kind != WGVgContractKind.Custom || _holders.HolderOf(mob) is not { } viper || contract.Signer != viper)
            return Loc.GetString("wg-vg-contracts-error-not-signer");

        _adminLog.Add(LogType.Action, LogImpact.Medium, $"{ToPrettyString(mob):player} reported Viper contract #{id} done");
        if (contract.Rest == 0)
        {
            Close(contract, WGVgCloseReason.Paid);
        }
        else
        {
            contract.Status = WGVgContractStatus.Awaiting;
            contract.JobDoneAt = _timing.CurTime;
        }

        Notify(contract.Client,
            Loc.GetString("wg-vg-contracts-notify-job-done", ("id", id), ("amount", contract.Rest)));
        PushAll();
        return null;
    }

    /// <summary>Confirmed work can be collected even if the transfer has to wait.</summary>
    public string? Confirm(EntityUid mob, int id)
    {
        if (!TryLive(id, out var contract) || contract.Status is not (WGVgContractStatus.Awaiting or WGVgContractStatus.Disputed)
            || _holders.HolderOf(mob) != contract.Client)
            return NoContract;

        return ConfirmWork(contract);
    }

    /// <summary>Admin arbitration never takes an advance twice.</summary>
    internal bool ResolveDispute(int id, bool approve, string admin)
    {
        if (!TryLive(id, out var contract) || contract.Status is not (WGVgContractStatus.Disputed or WGVgContractStatus.Awaiting))
            return false;

        _adminLog.Add(LogType.AdminCommands, LogImpact.High,
            $"{admin} resolved Viper contract #{id}, payment approved: {approve}");
        if (approve)
            ConfirmWork(contract);
        else
        {
            Close(contract, WGVgCloseReason.Cancelled);
            NotifyVipers(contract, Loc.GetString("wg-vg-contracts-notify-dismissed", ("id", id)));
            PushAll();
        }

        Notify(contract.Client, Loc.GetString(approve ? "wg-vg-contracts-notify-approved" : "wg-vg-contracts-notify-dismissed", ("id", id)));
        return true;
    }

    private string? ConfirmWork(WGVgContract contract)
    {
        contract.Status = WGVgContractStatus.Owed;
        contract.Due = contract.Rest;
        contract.DueSince = _timing.CurTime;
        var error = Disburse(contract, contract.Due);
        if (error != null)
            NotifyVipers(contract, Loc.GetString("wg-vg-contracts-notify-owed", ("id", contract.Id), ("amount", contract.Due)));
        PushAll();
        return error;
    }

    /// <summary>Retry the outstanding balance to the original signing crew.</summary>
    public string? Pay(EntityUid mob, int id)
    {
        if (Get(id) is not { Live: true, Saving: false, Due: > 0 } contract || _holders.HolderOf(mob) != contract.Client)
            return NoContract;

        return Disburse(contract, contract.Due);
    }

    /// <summary>A Viper has what a contract has due taken from the client's bank. It goes where the client's own payment would.</summary>
    public string? Collect(EntityUid mob, int id)
    {
        if (!IsViper(mob) || _holders.HolderOf(mob) is not { } viper)
            return Loc.GetString("wg-vg-contracts-error-not-viper");

        if (!TryLive(id, out var contract) || contract.Due <= 0 || contract.Client == viper || Hidden(contract, viper))
            return NoContract;

        return Disburse(contract, contract.Due);
    }

    /// <summary>Only the amount in this batch was paid. Other objectives may have finished during the write.</summary>
    private void Settled(WGVgContract contract, int amount, WGVgTarget? target)
    {
        if (contract.Reserved > 0)
            Hold(contract, contract.Reserved - amount);
        contract.Paid += amount;
        _take += amount;
        contract.Due -= amount;
        if (contract.Due == 0)
            contract.DueSince = null;
        _adminLog.Add(LogType.Action, LogImpact.Medium,
            $"Settled {amount} due on Viper contract #{contract.Id}");
        Settle(contract);
        ClearIfSquare(contract.Client);
        var note = target == null
            ? Loc.GetString("wg-vg-contracts-notify-paid", ("id", contract.Id), ("amount", amount))
            : Loc.GetString("wg-vg-contracts-notify-target-paid", ("id", contract.Id), ("name", target.Name), ("amount", amount));
        Notify(contract.Client, note);
        NotifyVipers(contract, note);
        PushAll();
    }

    /// <summary>A target is done: its share of the rest moves, or is owed if it cannot.</summary>
    private void TargetDone(WGVgContract contract, WGVgTarget target)
    {
        if (target.State != WGVgTargetState.Pending || contract.Status != WGVgContractStatus.Active)
            return;

        target.State = WGVgTargetState.Done;
        var share = WGVgContractRules.Share(contract.Rest, contract.Targets.IndexOf(target), contract.Targets.Count);
        if (share > 0)
        {
            contract.Due += share;
            contract.DueSince ??= _timing.CurTime;
            if (contract.Saving)
                contract.Queued += share;
            else if (Disburse(contract, share, target) != null)
            {
                var note = Loc.GetString("wg-vg-contracts-notify-target-owed", ("id", contract.Id),
                    ("name", target.Name), ("amount", share));
                Notify(contract.Client, note);
                NotifyVipers(contract, note);
            }
        }

        _adminLog.Add(LogType.Action, LogImpact.Medium,
            $"Viper contract #{contract.Id}: {target.Name} completed for {share}");
        Settle(contract);
        PushAll();
    }

    /// <summary>A target can no longer be done. It leaves the list and its share is never owed.</summary>
    private void TargetGone(WGVgContract contract, WGVgTarget target)
    {
        if (target.State is not (WGVgTargetState.Pending or WGVgTargetState.Review))
            return;

        ReleaseShare(contract, target);
        target.State = WGVgTargetState.Gone;
        _adminLog.Add(LogType.Action, LogImpact.Low, $"Viper contract #{contract.Id}: {target.Name} is gone");
        if (contract.Status == WGVgContractStatus.Active)
            Settle(contract);
        else
            contract.Revision++;

        PushAll();
    }

    /// <summary>Whether nothing is left to do on a contract but pay for it.</summary>
    private static bool WorkOver(WGVgContract contract)
    {
        return contract.Kind == WGVgContractKind.Custom
            ? contract.Status == WGVgContractStatus.Owed
            : contract.Targets.All(t => t.State is WGVgTargetState.Done or WGVgTargetState.Gone);
    }

    /// <summary>Closes a contract whose work is over, or leaves it owed while money is due.</summary>
    private void Settle(WGVgContract contract)
    {
        if (contract.Status is not (WGVgContractStatus.Active or WGVgContractStatus.Owed) || !WorkOver(contract))
            return;

        if (contract.Due > 0)
        {
            contract.Status = WGVgContractStatus.Owed;
            return;
        }

        var worked = contract.Kind == WGVgContractKind.Custom || contract.Targets.Any(t => t.State == WGVgTargetState.Done);
        Close(contract, worked ? WGVgCloseReason.Paid : WGVgCloseReason.Gone);
    }

    private void Close(WGVgContract contract, WGVgCloseReason reason)
    {
        Hold(contract, 0);
        contract.Status = WGVgContractStatus.Closed;
        contract.Closed = reason;
        contract.ClosedOrder = ++_closings;
        contract.Quote = 0;
        _adminLog.Add(LogType.Action, LogImpact.Low,
            $"Viper contract #{contract.Id} closed ({reason}) with {contract.Paid} of {contract.Price} paid");
    }

    /// <summary>Only confirmed, unsecured debts can lead to a mark.</summary>
    public TimeSpan? MarkAt(WGVgContract contract)
    {
        return contract.Live && contract.PayMode != WGVgPayMode.Secured && contract.Due > 0 && contract.DueSince is { } since
            ? since + Grace
            : null;
    }

    /// <summary>A Viper's rank and name as a contract shows them.</summary>
    private string Ranked(EntityUid mob, WGContractHolder viper)
    {
        return TryComp<ChatRankComponent>(mob, out var rank)
            ? Loc.GetString("wg-vg-contracts-ranked", ("rank", Loc.GetString(rank.Rank)), ("name", viper.Character))
            : viper.Character;
    }

    /// <summary>What a contract is about, for the admin log.</summary>
    private static string Summary(WGVgContract contract)
    {
        return contract.Kind == WGVgContractKind.Custom
            ? $"{contract.Title} / {contract.Details}"
            : $"{string.Join(", ", contract.Targets.Select(t => t.Name))} / {contract.Details}";
    }

    /// <summary>Typed text with its ends trimmed, its control characters removed and its length capped.</summary>
    private static string Clean(string? text, int max)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;

        var clean = new string(text.Where(c => !char.IsControl(c)).ToArray()).Trim();
        return clean.Length > max ? clean[..max].TrimEnd() : clean;
    }

    /// <summary>A live job binds its participants to character slots, even after a profile rename.</summary>
    internal bool UsesSlot(NetUserId user, int slot) => _bank.ViperPaymentPending(user) || _bank.ViperHold(user, slot) > 0
        || _contracts.Values.Any(c => c.Live && c.Accounts.Any(a => a.Key.User == user && a.Value.Slot == slot
            && (a.Key == c.Client || c.Saving || c.Crew.Contains(a.Key))));

    private bool BindAccount(WGVgContract contract, WGContractHolder holder)
    {
        if (contract.Accounts.ContainsKey(holder))
            return true;
        if (!_players.TryGetSessionById(holder.User, out var session)
            || !_prefs.TryGetCachedPreferences(holder.User, out var prefs)
            || prefs.SelectedCharacter is not HumanoidCharacterProfile profile || profile.Name != holder.Character)
            return false;

        contract.Accounts[holder] = (prefs.SelectedCharacterIndex, session.Channel.AuthType.HasStaticUserId());
        return true;
    }

    /// <summary>Check spendable funds in the selected slot, including existing reservations.</summary>
    public bool CanCover(WGContractHolder holder, int amount, WGVgContract? contract = null)
    {
        if (amount <= 0)
            return true;
        if (!_players.TryGetSessionById(holder.User, out var session)
            || !_prefs.TryGetCachedPreferences(holder.User, out var prefs)
            || prefs.SelectedCharacter is not HumanoidCharacterProfile profile
            || _bank.ViperPaymentPending(holder.User) || HasComp<IronmanComponent>(session.AttachedEntity))
            return false;

        var slot = prefs.SelectedCharacterIndex;
        if (contract != null && contract.Accounts.TryGetValue(holder, out var bound)
            ? bound.Slot != slot : profile.Name != holder.Character)
            return false;

        return profile.BankBalance - _bank.ViperHold(holder.User, slot) >= amount;
    }

    // Each contract's thread between its client and the Vipers, and the PDA notices that go with the book.

    /// <summary>The shortest time between two lines from one player.</summary>
    public static readonly TimeSpan SayDelay = TimeSpan.FromSeconds(1);

    /// <summary>Lines kept for each contract.</summary>
    public const int ThreadLength = 100;

    private const int NoticeLength = 60;

    private readonly Dictionary<NetUserId, TimeSpan> _lastSaid = new();

    /// <summary>Whether a body may read a contract: its client, or any Viper it is not kept from.</summary>
    private bool CanSee(EntityUid mob, WGVgContract contract)
    {
        return _holders.HolderOf(mob) is { } holder
            && (contract.Client == holder || IsViper(mob) && !Hidden(contract, holder));
    }

    /// <summary>Adds a line to a contract's thread. Only its client and the Vipers may, and each line is logged.</summary>
    public string? Say(EntityUid mob, int id, string text)
    {
        if (_holders.HolderOf(mob) is not { } speaker || !TryLive(id, out var contract) || !CanSee(mob, contract))
            return NoContract;

        var line = Clean(text, WGVgContractRules.MaxMessage);
        if (line.Length == 0)
            return null;

        var now = _timing.CurTime;
        if (_lastSaid.TryGetValue(speaker.User, out var last) && now - last < SayDelay)
            return Loc.GetString("wg-vg-contracts-error-slow");

        _lastSaid[speaker.User] = now;

        // A Viper who posted the contract speaks on it as its client.
        var fromVipers = contract.Client != speaker;
        var sender = fromVipers ? Ranked(mob, speaker) : speaker.Character;
        contract.Thread.Add(new WGVgMessage(speaker.User, sender, fromVipers, line, now));
        if (contract.Thread.Count > ThreadLength)
        {
            contract.Thread.RemoveAt(0);
            contract.ClientSeen = Math.Max(0, contract.ClientSeen - 1);
            contract.VipersSeen = Math.Max(0, contract.VipersSeen - 1);
        }

        if (fromVipers)
            contract.VipersSeen = contract.Thread.Count;
        else
            contract.ClientSeen = contract.Thread.Count;

        _adminLog.Add(LogType.Chat, LogImpact.Low,
            $"{ToPrettyString(mob):user} wrote on Viper contract #{id} ({(fromVipers ? "Viper" : "client")}): {line}");

        var title = Loc.GetString("wg-vg-contracts-notify-message", ("id", id), ("sender", sender));
        var body = line.Length > NoticeLength ? line[..NoticeLength] + "..." : line;
        if (fromVipers)
            Notify(contract.Client, body, title);
        else if (contract.Signer is { } signer)
            Notify(signer, body, title);
        else
            NotifyVipers(contract, body, title);

        PushAll();
        return null;
    }

    /// <summary>A notice on every PDA with the app that the character carries, under the app's own title unless one is given.</summary>
    private void Notify(WGContractHolder who, string body, string? title = null)
    {
        title ??= Loc.GetString("wg-vg-contracts-notify-title");
        var apps = EntityQueryEnumerator<WGVgContractsCartridgeComponent, CartridgeComponent>();
        while (apps.MoveNext(out _, out _, out var cartridge))
        {
            if (cartridge.LoaderUid is { } loader && _holders.HolderOf(LoaderViewer(loader)) == who)
                _cartridgeLoader.SendNotification(loader, title, body);
        }
    }

    /// <summary>A notice about a contract on the PDA of every Viper who may read it.</summary>
    private void NotifyVipers(WGVgContract contract, string body, string? title = null)
    {
        title ??= Loc.GetString("wg-vg-contracts-notify-title");
        foreach (var loader in ViperPdas(contract))
        {
            _cartridgeLoader.SendNotification(loader, title, body);
        }
    }

    /// <summary>The PDAs with the app whose carrier is a Viper who may read the contract.</summary>
    internal List<EntityUid> ViperPdas(WGVgContract contract)
    {
        var pdas = new List<EntityUid>();
        var apps = EntityQueryEnumerator<WGVgContractsCartridgeComponent, CartridgeComponent>();
        while (apps.MoveNext(out _, out _, out var cartridge))
        {
            if (cartridge.LoaderUid is not { } loader)
                continue;

            var viewer = LoaderViewer(loader);
            if (IsViper(viewer) && CanSee(viewer, contract))
                pdas.Add(loader);
        }

        return pdas;
    }

    // Clients who left finished work unpaid: marking them, calling it on the Vipers' channel, and lifting the mark.

    public static readonly ProtoId<RadioChannelPrototype> ViperChannel = "Viper";

    /// <summary>Marked clients and when each was marked. The mark is the character's for the round, whatever body they wear.</summary>
    private readonly Dictionary<WGContractHolder, TimeSpan> _betrayers = new();

    public bool IsBetrayer(WGContractHolder client) => _betrayers.ContainsKey(client);

    /// <summary>Everything a client owes the Vipers across their contracts.</summary>
    public int Debt(WGContractHolder client)
    {
        return _contracts.Values.Where(c => c.Live && c.Client == client).Sum(c => c.Due);
    }

    /// <summary>
    /// Marks a confirmed overdue account and announces it on Viper radio.
    /// </summary>
    public string? Mark(EntityUid mob, int id)
    {
        if (!IsViper(mob) || _holders.HolderOf(mob) is not { } viper)
            return Loc.GetString("wg-vg-contracts-error-not-viper");

        if (!TryLive(id, out var contract) || contract.Client == viper || Hidden(contract, viper) || MarkAt(contract) is not { } from)
            return Loc.GetString("wg-vg-contracts-error-nothing-owed");

        var now = _timing.CurTime;
        if (now < from)
            return Loc.GetString("wg-vg-contracts-error-grace", ("seconds", (int) Math.Ceiling((from - now).TotalSeconds)));

        if (_betrayers.ContainsKey(contract.Client))
            return Loc.GetString("wg-vg-contracts-error-marked");

        _betrayers[contract.Client] = now;
        KeepBetrayersMarked();
        var debt = Debt(contract.Client);
        _radio.SendRadioMessage(mob,
            Loc.GetString("wg-vg-contracts-radio-betrayer", ("name", contract.Client.Character), ("debt", debt)),
            ViperChannel, mob);
        _adminLog.Add(LogType.Action, LogImpact.High,
            $"{ToPrettyString(mob):player} marked {contract.Client.Character} ({contract.Client.User}) a contract betrayer over Viper contract #{id}, {debt} owed");
        Notify(contract.Client, Loc.GetString("wg-vg-contracts-notify-marked", ("debt", debt)));
        PushAll();
        return null;
    }

    /// <summary>A Viper forgives a marked client: every debt of theirs is struck and the mark comes off.</summary>
    public string? Pardon(EntityUid mob, int id)
    {
        if (!IsViper(mob) || ViperRank(mob) < 2 || _holders.HolderOf(mob) is not { } officer)
            return Loc.GetString("wg-vg-contracts-error-officer");

        if (!_contracts.TryGetValue(id, out var named) || named.Client == officer || Hidden(named, officer) || !_betrayers.ContainsKey(named.Client))
            return Loc.GetString("wg-vg-contracts-error-not-marked");

        var client = named.Client;
        if (_contracts.Values.Any(c => c.Client == client && c.Saving))
            return NoContract;
        var forgiven = 0;
        foreach (var contract in _contracts.Values.Where(c => c.Live && c.Client == client && c.Due > 0).ToList())
        {
            forgiven += contract.Due;
            Hold(contract, contract.Reserved - Math.Min(contract.Reserved, contract.Due));
            contract.Due = 0;
            contract.DueSince = null;
            if (WorkOver(contract))
                Close(contract, WGVgCloseReason.Pardoned);
        }

        _betrayers.Remove(client);
        KeepBetrayersMarked();
        _adminLog.Add(LogType.Action, LogImpact.Medium,
            $"{ToPrettyString(mob):player} pardoned contract betrayer {client.Character} ({client.User}) and forgave {forgiven}");
        Notify(client, Loc.GetString("wg-vg-contracts-notify-pardoned"));
        PushAll();
        return null;
    }

    /// <summary>Lifts a client's mark once they owe nothing.</summary>
    private void ClearIfSquare(WGContractHolder client)
    {
        if (!_betrayers.ContainsKey(client) || Debt(client) > 0)
            return;

        _betrayers.Remove(client);
        KeepBetrayersMarked();
        _adminLog.Add(LogType.Action, LogImpact.Medium,
            $"{client.Character} ({client.User}) paid their Viper debt and is no longer a contract betrayer");
    }

    /// <summary>Puts the mark on each marked character's present body and takes it off every other.</summary>
    private void KeepBetrayersMarked()
    {
        var bodies = new HashSet<EntityUid>();
        foreach (var client in _betrayers.Keys)
        {
            if (Body(client) is not { } body)
                continue;

            EnsureComp<WGVgBetrayerComponent>(body);
            bodies.Add(body);
        }

        var marked = EntityQueryEnumerator<WGVgBetrayerComponent>();
        while (marked.MoveNext(out var uid, out _))
        {
            if (!bodies.Contains(uid))
                RemCompDeferred<WGVgBetrayerComponent>(uid);
        }
    }

    /// <summary>A Viper's rank by their job: infanteer 1, lieutenant 2, commander 3, and 0 for a body with no Viper job.</summary>
    private int ViperRank(EntityUid mob)
    {
        if (!_mind.TryGetMind(mob, out var mind, out _) || !_jobs.MindTryGetJobId(mind, out var job) || job is not { } id)
            return 0;

        return Math.Max(0, WGFactionCrewPolicy.Rank(WGCrewFaction.VG, id.Id));
    }

    // The PDA app: what each viewer is shown, their buttons, and putting the app on a Viper's PDA.

    public static readonly EntProtoId Cartridge = "WGVgContractsCartridge";

    /// <summary>How many of a client's own contracts the app lists, newest first.</summary>
    private const int MineLength = 20;

    private void InitializeUi()
    {
        SubscribeLocalEvent<WGVgContractsCartridgeComponent, CartridgeUiReadyEvent>(OnUiReady);
        SubscribeLocalEvent<WGVgContractsCartridgeComponent, CartridgeMessageEvent>(OnMessage);
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnSpawned);
    }

    /// <summary>A Viper's job comes with the app. Everyone else downloads it from the store.</summary>
    private void OnSpawned(PlayerSpawnCompleteEvent ev)
    {
        if (ev.JobId is { } job && _proto.TryIndex<JobPrototype>(job, out var proto) && proto.AssignedCompany == ViperCompany)
            InstallFor(ev.Mob);
    }

    /// <summary>Installs the app on the PDA a body wears, or on a cyborg's built-in one. Returns whether it did.</summary>
    public bool InstallFor(EntityUid mob)
    {
        EntityUid? device = null;
        if (HasComp<CartridgeLoaderComponent>(mob))
            device = mob;
        else if (_inventory.TryGetSlotEntity(mob, "id", out var worn) && HasComp<CartridgeLoaderComponent>(worn))
            device = worn;

        if (device is not { } loader || _cartridgeLoader.HasProgram<WGVgContractsCartridgeComponent>(loader, installedOnly: true))
            return false;

        return _cartridgeLoader.InstallProgram(loader, Cartridge);
    }

    private void OnUiReady(Entity<WGVgContractsCartridgeComponent> ent, ref CartridgeUiReadyEvent args)
    {
        // The PDA waits for a screen state from its program. This one is empty, and the book follows in private.
        _cartridgeLoader.UpdateCartridgeUiState(args.Loader, new WGVgContractsUiState());
        Push(args.Loader, ent);
    }

    private void OnMessage(Entity<WGVgContractsCartridgeComponent> ent, ref CartridgeMessageEvent args)
    {
        var loader = GetEntity(args.LoaderUid);
        var actor = args.Actor;
        // Only the PDA's carrier acts through it.
        if (LoaderViewer(loader) != actor || !TryComp<CartridgeComponent>(ent.Owner, out var cart) || cart.LoaderUid != loader)
            return;

        HandleRequest(actor, args, ref ent.Comp.Open, false);
        Push(loader, ent, (args as WGVgBrowseMessage)?.Kind);
    }

    /// <summary>Use the actual session's body for all actions, including board requests.</summary>
    internal void HandleRequest(EntityUid actor, CartridgeMessageEvent args, ref int open, bool dispatch)
    {
        string? error;
        switch (args)
        {
            case WGVgBrowseMessage:
                open = 0;
                return;
            case WGVgContractPostMessage post:
                error = Post(actor, post, out _);
                break;
            case WGVgContractActionMessage { Action: WGVgContractAction.View } view:
                open = Get(view.Id) is { } shown && CanSee(actor, shown) ? view.Id : 0;
                return;
            case WGVgContractActionMessage action:
                error = action.Action switch
                {
                    WGVgContractAction.Assign when dispatch && Get(action.Id)?.Revision == action.Revision => Assign(actor, action.Id, action.Text),
                    WGVgContractAction.Withdraw => Withdraw(actor, action.Id),
                    WGVgContractAction.Cancel => Cancel(actor, action.Id),
                    WGVgContractAction.Quote => Quote(actor, action.Id, action.Amount),
                    WGVgContractAction.Agree => Agree(actor, action.Id, action.Amount, action.Revision),
                    WGVgContractAction.Accept => Get(action.Id) is { } offer && offer.Price == action.Amount && offer.Revision == action.Revision
                        ? Accept(actor, action.Id)
                        : Loc.GetString("wg-vg-contracts-error-stale"),
                    WGVgContractAction.ApproveTarget => Review(actor, action.Id, action.Amount, true),
                    WGVgContractAction.RejectTarget => Review(actor, action.Id, action.Amount, false),
                    WGVgContractAction.Drop => Drop(actor, action.Id),
                    WGVgContractAction.JobDone => JobDone(actor, action.Id),
                    WGVgContractAction.Confirm => Confirm(actor, action.Id),
                    WGVgContractAction.Pay => Pay(actor, action.Id),
                    WGVgContractAction.Collect => Collect(actor, action.Id),
                    WGVgContractAction.Mark => Mark(actor, action.Id),
                    WGVgContractAction.Pardon => Pardon(actor, action.Id),
                    WGVgContractAction.Say => Say(actor, action.Id, action.Text),
                    _ => null,
                };
                break;
            default:
                return;
        }

        if (error != null)
            _popup.PopupEntity(error, actor, actor);
    }

    /// <summary>Whose book a PDA shows: a cyborg's built-in one is the cyborg, any other its carrier.</summary>
    private EntityUid LoaderViewer(EntityUid loader)
    {
        return _holders.HolderOf(loader) != null ? loader : Transform(loader).ParentUid;
    }

    /// <summary>
    /// Sends the carrier their book, to their own connection and to nobody else. Nothing of it is left on the
    /// PDA, so a PDA that changes hands has nothing to give away.
    /// </summary>
    private void Push(EntityUid loader, Entity<WGVgContractsCartridgeComponent> ent, WGVgContractKind? browse = null)
    {
        var viewer = LoaderViewer(loader);
        if (!TryComp<ActorComponent>(viewer, out var actor))
            return;

        RaiseNetworkEvent(new WGVgContractsBookEvent(DeliveredBook(viewer, ent.Comp.Open, browse)), actor.PlayerSession);
    }

    /// <summary>Only a thread actually sent to its viewer counts as read.</summary>
    internal WGVgContractsBook DeliveredBook(EntityUid viewer, int open, WGVgContractKind? browse = null)
    {
        var book = Book(viewer, open);
        if (browse is WGVgContractKind.Cull or WGVgContractKind.Extraction or WGVgContractKind.Hull
            && book.CanPost && !book.Betrayer && _holders.HolderOf(viewer) is { } client)
        {
            book.ChoicesFor = browse;
            book.Choices = TargetChoices(client, browse.Value);
        }

        if (book.Open != 0 && _contracts.TryGetValue(book.Open, out var shown) && _holders.HolderOf(viewer) is { } reader)
        {
            if (shown.Client == reader)
                shown.ClientSeen = shown.Thread.Count;
            else
                shown.VipersSeen = shown.Thread.Count;

            foreach (var row in book.Mine.Concat(book.Board).Concat(book.History).Where(c => c.Id == book.Open))
                row.Unread = false;
        }

        return book;
    }

    /// <summary>Sends every PDA that has the app on screen its carrier's book.</summary>
    private void PushAll()
    {
        foreach (var panel in _panels)
            panel.StateDirty();
        var apps = EntityQueryEnumerator<WGVgContractsCartridgeComponent, CartridgeComponent>();
        while (apps.MoveNext(out var uid, out var app, out var cartridge))
        {
            if (cartridge.LoaderUid is not { } loader || !TryComp<CartridgeLoaderComponent>(loader, out var loaderComp)
                || loaderComp.ActiveProgram != uid || !_ui.IsUiOpen(loader, loaderComp.UiKey))
                continue;

            Push(loader, (uid, app));
        }
    }

    /// <summary>The book for one viewer: their own contracts, and for a Viper every live one. Nobody else gets a line.</summary>
    public WGVgContractsBook Book(EntityUid viewer, int open = 0)
    {
        var book = new WGVgContractsBook();
        if (_holders.HolderOf(viewer) is not { } holder)
            return book;

        var viper = IsViper(viewer);
        book.CanPost = !_shift.Active;
        book.CanPardon = viper && ViperRank(viewer) >= 2;
        book.IsViper = viper;
        book.Betrayer = _betrayers.ContainsKey(holder);
        book.SecuredOnly = IsNew(holder.User);
        // The newest come first. A live contract is kept however old, so nothing its client must still act on is cut.
        book.Mine = _contracts.Values.Where(c => c.Client == holder)
            .OrderByDescending(c => c.Live)
            .ThenByDescending(c => c.Id)
            .Take(MineLength)
            .OrderByDescending(c => c.Id)
            .Select(c => ViewOf(c, holder))
            .ToList();

        if (viper)
        {
            book.Board = _contracts.Values.Where(c => c.Live && !Hidden(c, holder))
                .OrderBy(c => c.Status)
                .ThenBy(c => c.Id)
                .Select(c => ViewOf(c, holder))
                .ToList();
            book.Betrayers = _betrayers.Keys
                .Select(client => new WGVgBetrayerView
                {
                    Name = client.Character,
                    Debt = Debt(client),
                    Contract = _contracts.Values.FirstOrDefault(c => c.Live && c.Client == client && c.Due > 0)?.Id ?? 0,
                })
                .OrderBy(row => row.Name)
                .ToList();
            book.Take = Earned;
            // The Group's closed work, except a cull that names the viewer.
            book.History = _contracts.Values.Where(c => !c.Live && !Hidden(c, holder))
                .OrderByDescending(c => c.ClosedOrder)
                .Take(WGVgContractRules.HistoryLength)
                .Select(c => ViewOf(c, holder))
                .ToList();
        }

        if (open == 0 || !_contracts.TryGetValue(open, out var shown) || !CanSee(viewer, shown))
            return book;

        var detail = book.Mine.Concat(book.Board).Concat(book.History).FirstOrDefault(c => c.Id == open);
        if (detail == null)
            return book;
        var other = shown.Client == holder ? shown.Signer : shown.Client;
        if (other is { } party)
        {
            foreach (var previous in _contracts.Values)
            {
                if (previous == shown || Hidden(previous, holder) || (shown.Client == holder ? previous.Signer != party : previous.Client != party))
                    continue;
                if (previous.Closed == WGVgCloseReason.Paid)
                    detail.Completed++;
                if (shown.Client == holder ? previous.Closed == WGVgCloseReason.Dropped : previous.Due > 0)
                    detail.Defaults++;
            }
        }

        book.Open = open;
        book.Thread = shown.Thread
            .Select(m => new WGVgMessageView { Sender = m.Sender, FromVipers = m.FromVipers, Text = m.Text, At = m.At })
            .ToList();
        return book;
    }

    private WGVgContractView ViewOf(WGVgContract contract, WGContractHolder viewer)
    {
        var mine = contract.Client == viewer;
        return new WGVgContractView
        {
            Id = contract.Id,
            Kind = contract.Kind,
            Status = contract.Status,
            Closed = contract.Closed,
            PayMode = contract.PayMode,
            Client = contract.Client.Character,
            Signer = contract.SignerName,
            Title = contract.Title,
            Details = contract.Details,
            Targets = contract.Targets.Select(t => new WGVgTargetView { Name = t.Name, State = t.State }).ToList(),
            Price = contract.Price,
            Paid = contract.Paid,
            Due = contract.Due,
            Quote = contract.Quote,
            Revision = contract.Revision,
            Reserved = contract.Reserved,
            Crew = string.Join(", ", contract.Crew.Select(m => m.Character)),
            Assigned = contract.Assigned?.Character ?? string.Empty,
            Mine = mine,
            Signed = contract.Signer == viewer,
            MarkAt = MarkAt(contract),
            Unread = (mine ? contract.ClientSeen : contract.VipersSeen) < contract.Thread.Count,
        };
    }
}
