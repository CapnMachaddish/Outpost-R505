using Content.Server._Mono.MonoCoins;
using Content.Server._NF.Bank;
using Content.Server._NF.CryoSleep;
using Content.Server._NF.Shipyard.Systems;
using Content.Server._WG.Contracts;
using Content.Server._WG.SafetyDepositBox;
using Content.Server._WG.Savings;
using Content.Server._WG.ScratchTickets;
using Content.Server._WG.ShipAi;
using Content.Server._WG.Shipyard;
using Content.Server._WG.StationRoles;
using Content.Server._WG.VehicleShop;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Systems;
using Content.Server.EUI;
using Content.Server.GameTicking;
using Content.Server.Popups;
using Content.Server.RoundEnd;
using Content.Server.Stack;
using Content.Shared._Mono.Traits.Physical;
using Content.Shared._NF.Bank.Components;
using Content.Shared._WG.SafetyDepositBox.BUI;
using Content.Shared._WG.SafetyDepositBox.Components;
using Content.Shared._WG.ScratchTickets;
using Content.Shared._WG.ShiftEnd;
using Content.Shared.Actions;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Mobs.Systems;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Stacks;
using Robust.Server.Player;
using Robust.Shared.Containers;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._WG.ShiftEnd;

/// <summary>
/// The emergency shift end: an admin calls it, the round-end countdown starts, wages and contract deposits are settled,
/// and every player in a body gets a panel to cash out from anywhere. See the module README.
/// </summary>
public sealed partial class WGShiftEndSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private BankSystem _bank = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private MonoCoinsManager _coins = default!;
    [Dependency] private WGContractSystem _contracts = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private CryoSleepSystem _cryo = default!;
    [Dependency] private EuiManager _eui = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private RoundEndSystem _roundEnd = default!;
    [Dependency] private WGStationSalarySystem _salary = default!;
    [Dependency] private WGSavingsSystem _savings = default!;
    [Dependency] private SafetyDepositBoxSystem _boxes = default!;
    [Dependency] private ShipyardSystem _shipyard = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedStationAiSystem _stationAi = default!;
    [Dependency] private StackSystem _stack = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private WGScratchTicketSystem _tickets = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private WGVehicleShopSystem _vehicles = default!;
    [Dependency] private WGAiSellUpSystem _aiSales = default!;

    public static readonly EntProtoId ActionId = WGShiftEndCommands.PanelAction;

    /// <summary>The station ATM whose taxes a deposit from the panel pays.</summary>
    private static readonly EntProtoId AtmProto = "ComputerBankATM";

    /// <summary>The deposit console whose box sizes the panel sells.</summary>
    private static readonly EntProtoId BoxConsoleProto = "SafetyDepositConsole";

    private static readonly ProtoId<StackPrototype> CashStack = "Credit";

    /// <summary>The station key of Caelestinus Central, whose cryo pods the panel sends people to first.</summary>
    private const string CaelestinusStation = "Frontier";
    private static readonly string[] Pockets = ["pocket1", "pocket2"];
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(2);

    /// <summary>Whether a shift end is called.</summary>
    public bool Active { get; private set; }

    /// <summary>When the round ends, or null if the countdown was called off by other means.</summary>
    public TimeSpan? EndsAt => Active ? _roundEnd.ExpectedCountdownEnd : null;

    /// <summary>Whether this system started the countdown, so cancelling only recalls one it called.</summary>
    private bool _calledCountdown;

    private readonly Dictionary<ICommonSession, WGShiftEndEui> _open = new();
    private readonly Dictionary<EntityUid, List<SafetyDepositBoxInfo>> _boxCache = new();

    /// <summary>The latest box read started for each body, so an older read finishing late is dropped.</summary>
    private readonly WGLatestReads<EntityUid> _boxReads = new();
    private TimeSpan _nextRefresh;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnSpawned);
        SubscribeLocalEvent<PlayerAttachedEvent>(OnAttached);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnCleanup);
        SubscribeLocalEvent<WGShiftEndActionsComponent, WGShiftEndPanelActionEvent>(OnAction);
        SubscribeLocalEvent<WGShiftEndShipyardComponent, ShipyardCashPayoutEvent>(OnCashPayout);

        _boxes.BoxesChanged += OnBoxesChanged;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _boxes.BoxesChanged -= OnBoxesChanged;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_open.Count == 0 || _timing.CurTime < _nextRefresh)
            return;

        _nextRefresh = _timing.CurTime + RefreshInterval;
        foreach (var eui in _open.Values)
            eui.StateDirty();
    }

    /// <summary>
    /// Calls the shift end: starts the round-end countdown (or keeps one already running), settles station wages,
    /// calls off live contracts with their deposits back, and opens the panel for everyone in a body. Null, or the
    /// reason it was refused.
    /// </summary>
    public string? Start(TimeSpan countdown, ICommonSession? admin)
    {
        if (_ticker.RunLevel != GameRunLevel.InRound)
            return Loc.GetString("wg-shift-end-error-not-in-round");

        if (Active)
            return Loc.GetString("wg-shift-end-error-active");

        _calledCountdown = !_roundEnd.IsRoundEndRequested();
        if (_calledCountdown)
        {
            _roundEnd.RequestRoundEnd(countdown, null, false,
                "wg-shift-end-announcement", "wg-shift-end-announcement-sender");
        }

        Active = true;

        _salary.SettleDuty();
        var voided = _contracts.VoidAllActive("wg-shift-end-contract-reason");

        foreach (var session in _players.Sessions)
            Offer(session);

        _adminLog.Add(LogType.AdminCommands, LogImpact.High,
            $"{admin?.Name ?? "The server"} called a shift end, round ending in {(EndsAt is { } end ? end - _timing.CurTime : countdown)}; {voided} contracts called off");
        return null;
    }

    /// <summary>Calls the shift end off: recalls the countdown it started and takes the panel away. Null, or why not.</summary>
    public string? Cancel(ICommonSession? admin)
    {
        if (!Active)
            return Loc.GetString("wg-shift-end-error-not-active");

        Active = false;
        if (_calledCountdown)
            _roundEnd.CancelRoundEndCountdown(null, false);
        _calledCountdown = false;

        foreach (var eui in new List<WGShiftEndEui>(_open.Values))
            eui.Close();
        _open.Clear();
        _boxCache.Clear();
        _boxReads.Clear();

        var query = EntityQueryEnumerator<WGShiftEndActionsComponent>();
        var bodies = new List<EntityUid>();
        while (query.MoveNext(out var uid, out _))
            bodies.Add(uid);

        foreach (var body in bodies)
            Revoke(body);

        _chat.DispatchGlobalAnnouncement(Loc.GetString("wg-shift-end-cancelled-announcement"),
            Loc.GetString("wg-shift-end-announcement-sender"), false, colorOverride: Color.Gold);
        _adminLog.Add(LogType.AdminCommands, LogImpact.High, $"{admin?.Name ?? "The server"} called the shift end off");
        return null;
    }

    private void OnSpawned(PlayerSpawnCompleteEvent args)
    {
        if (Active)
            Offer(args.Player);
    }

    private void OnAttached(PlayerAttachedEvent args)
    {
        if (Active)
            Offer(args.Player);
    }

    private void OnCleanup(RoundRestartCleanupEvent args)
    {
        Active = false;
        _calledCountdown = false;
        foreach (var eui in new List<WGShiftEndEui>(_open.Values))
            eui.Close();
        _open.Clear();
        _boxCache.Clear();
        _boxReads.Clear();
    }

    /// <summary>Whether a body can use the whole panel: one with a bank account, and no AI, in its core or driving a cyborg.</summary>
    private bool CanBank(EntityUid body)
    {
        return HasComp<BankAccountComponent>(body) && _stationAi.WGAiIn(body) == null;
    }

    /// <summary>Whether a body gets the panel: one that can bank, or an AI that bought its ship, which can only sell it there.</summary>
    private bool MayOpen(EntityUid body)
    {
        return CanBank(body) || HasComp<BankAccountComponent>(body) && _aiSales.TryGetSeller(body, out _, out _);
    }

    /// <summary>Opens the panel for a player in a body that may use it and gives that body the action to reopen it.</summary>
    public void Offer(ICommonSession session)
    {
        if (session.Status != SessionStatus.InGame || session.AttachedEntity is not { } body)
            return;

        if (!MayOpen(body))
        {
            // An AI can go out in a cyborg whose own player had the action.
            Revoke(body);
            return;
        }

        var actions = EnsureComp<WGShiftEndActionsComponent>(body);
        if (actions.Action is not { } existing || !Exists(existing))
        {
            actions.Action = null;
            _actions.AddAction(body, ref actions.Action, ActionId);
        }

        Open(session);
    }

    private void Revoke(EntityUid body)
    {
        if (!TryComp<WGShiftEndActionsComponent>(body, out var actions))
            return;

        _actions.RemoveAction(body, actions.Action);
        RemComp<WGShiftEndActionsComponent>(body);
    }

    private void OnAction(Entity<WGShiftEndActionsComponent> ent, ref WGShiftEndPanelActionEvent args)
    {
        if (args.Handled || !Active || !MayOpen(ent) || !_players.TryGetSessionByEntity(ent, out var session))
            return;

        args.Handled = true;
        Open(session);
    }

    private void Open(ICommonSession session)
    {
        // Read the current body's boxes even when the panel is already open, since the body may be a new one.
        if (session.AttachedEntity is { } body && CanBank(body))
            RefreshBoxes(body);

        if (_open.ContainsKey(session))
            return;

        var eui = new WGShiftEndEui(this);
        _open[session] = eui;
        _eui.OpenEui(eui, session);
    }

    /// <summary>Forgets a panel the player closed.</summary>
    public void Closed(WGShiftEndEui eui)
    {
        if (_open.TryGetValue(eui.Player, out var open) && open == eui)
            _open.Remove(eui.Player);
    }

    private void OnBoxesChanged(EntityUid player)
    {
        if (Active)
            RefreshBoxes(player);
    }

    /// <summary>Reads the player's boxes again, then refreshes their panel. Only the latest read for a body is kept.</summary>
    private async void RefreshBoxes(EntityUid body)
    {
        var read = _boxReads.Start(body);

        try
        {
            if (await _boxes.GetOwnedBoxesAsync(body) is not { } boxes
                || TerminatingOrDeleted(body)
                || !_boxReads.IsLatest(body, read))
            {
                return;
            }

            _boxCache[body] = boxes;
            if (_players.TryGetSessionByEntity(body, out var session) && _open.TryGetValue(session, out var eui))
                eui.StateDirty();
        }
        catch (Exception e)
        {
            Log.Error($"Could not read the deposit boxes of {ToPrettyString(body)}: {e}");
        }
    }

    /// <summary>What one player's panel shows now.</summary>
    public WGShiftEndEuiState BuildState(ICommonSession session)
    {
        var state = new WGShiftEndEuiState
        {
            EndsAt = EndsAt,
            RoundId = _ticker.RoundId,
        };

        if (session.AttachedEntity is not { } body || !MayOpen(body))
            return state;

        state.ShipOnly = !CanBank(body);
        state.Ironman = HasComp<IronmanComponent>(body);

        if (_shipyard.TryShiftEndQuote(body, out var shuttle, out var quote, out var voucher))
        {
            state.ShipName = Name(shuttle);
            state.ShipQuote = quote;
            state.ShipVoucher = voucher;
        }

        if (state.ShipOnly)
            return state;

        foreach (var vehicle in _vehicles.VehiclesBoughtBy(session.UserId))
        {
            state.Vehicles.Add(new WGShiftEndVehicle
            {
                Vehicle = GetNetEntity(vehicle),
                Name = Name(vehicle),
                Price = _vehicles.RemoteSellPrice(vehicle),
            });
        }

        state.Bank = _bank.TryGetBalance(body, out var balance) ? balance : null;
        state.Savings = _coins.GetMonoCoinsBalance(session.UserId) ?? 0;

        foreach (var item in Carried(body))
        {
            if (IsCash(item, out var stack))
                state.CashHeld += stack.Count;
            else if (TryComp<WGScratchTicketComponent>(item, out var ticket) && _tickets.IsUnpaidWinner((item, ticket)))
                state.TicketWinnings += ticket.Prize;
            else if (TryComp<SafetyDepositBoxComponent>(item, out var box) && box.BoxId is { } boxId)
                state.HeldBox ??= boxId;
        }

        state.ContractOwed = _contracts.OwedTo(body);

        state.Boxes = _boxCache.GetValueOrDefault(body);
        if (_proto.TryIndex(BoxConsoleProto, out var consoleProto)
            && consoleProto.TryComp<SafetyDepositConsoleComponent>(out var console, EntityManager.ComponentFactory))
        {
            state.SmallBoxCost = _boxes.GetBoxCost(console.SmallBoxProto);
            state.MediumBoxCost = _boxes.GetBoxCost(console.MediumBoxProto);
            state.LargeBoxCost = _boxes.GetBoxCost(console.LargeBoxProto);
        }

        state.CanCryo = _mobState.IsAlive(body) && FindCryoPod(body) != null;
        return state;
    }

    /// <summary>What the player has in hand and in their pockets.</summary>
    private IEnumerable<EntityUid> Carried(EntityUid body)
    {
        foreach (var held in _hands.EnumerateHeld(body))
            yield return held;

        foreach (var pocket in Pockets)
        {
            if (_inventory.TryGetSlotEntity(body, pocket, out var item))
                yield return item.Value;
        }
    }

    private bool IsCash(EntityUid item, out StackComponent stack)
    {
        return TryComp(item, out stack!) && stack.StackTypeId == CashStack.Id
               && !EntityManager.IsQueuedForDeletion(item) && !TerminatingOrDeleted(item);
    }

    /// <summary>The panel's sellers pay an Ironman in cash, which goes straight into their hands.</summary>
    private void OnCashPayout(Entity<WGShiftEndShipyardComponent> ent, ref ShipyardCashPayoutEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        if (args.Amount <= 0)
            return;

        var cash = _stack.Spawn(args.Amount, CashStack, Transform(args.Seller).Coordinates);
        _hands.PickupOrDrop(args.Seller, cash);
    }
}
