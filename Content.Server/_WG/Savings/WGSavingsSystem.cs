using System.Threading.Tasks;
using Content.Server._Mono.MonoCoins;
using Content.Server._NF.Bank;
using Content.Server._NF.CryoSleep;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Managers;
using Content.Server.GameTicking;
using Content.Server.Popups;
using Content.Shared._Mono.Traits.Physical;
using Content.Shared._NF.Bank;
using Content.Shared._NF.Bank.Components;
using Content.Shared._WG.Savings;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Mind;
using Content.Shared.Mobs.Systems;
using Content.Shared.Preferences;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Content.Shared._WG.BankLedger;

namespace Content.Server._WG.Savings;

/// <summary>
/// Moves money between a character's bank and the player's savings at an ATM, and pays savings interest at round end.
/// </summary>
public sealed partial class WGSavingsSystem : EntitySystem
{
    [Dependency] private BankSystem _bank = default!;
    [Dependency] private Content.Server._WG.BankLedger.WGBankLedgerSystem _bankLedger = default!;
    [Dependency] private MonoCoinsManager _coins = default!;
    [Dependency] private ISharedPlayerManager _players = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;

    /// <summary>When each account first spawned this round.</summary>
    private readonly Dictionary<NetUserId, TimeSpan> _firstSpawn = new();

    /// <summary>When each account last left the round alive through cryo.</summary>
    private readonly Dictionary<NetUserId, TimeSpan> _cryoAt = new();

    /// <summary>Accounts with a transfer in flight; a second click waits for the first.</summary>
    private readonly HashSet<NetUserId> _pending = new();

    /// <summary>What each body has moved from its bank to savings this round, less what it moved back.</summary>
    private readonly Dictionary<EntityUid, long> _moved = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BankATMComponent, WGSavingsTransferMessage>(OnTransfer);
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnSpawned);
        SubscribeLocalEvent<BankAccountComponent, CryosleepBeforeMindRemovedEvent>(OnCryo);
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnRunLevel);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnCleanup);
    }

    [Dependency] private Content.Server._WG.SideServer.WGSideServerManager _side = default!;

    private void OnTransfer(EntityUid uid, BankATMComponent component, WGSavingsTransferMessage args)
    {
        if (args.Actor is { Valid: true } player)
            Transfer((uid, component), player, args.Amount, args.ToSavings, args.UiKey);
    }

    /// <summary>Moves money between the player's bank and savings without an ATM, as the shift-end panel does.</summary>
    public void RemoteTransfer(EntityUid player, int amount, bool toSavings, Action? done = null)
    {
        Transfer(null, player, amount, toSavings, null, done);
    }

    private void Transfer(Entity<BankATMComponent>? atm, EntityUid player, int amount, bool toSavings, Enum? uiKey,
        Action? done = null)
    {
        if (!_players.TryGetSessionByEntity(player, out var session))
            return;

        if (_side.IsSide)
        {
            Deny(atm, player, "wg-side-only-main");
            return;
        }

        if (HasComp<IronmanComponent>(player))
        {
            Deny(atm, player, "wg-savings-error-ironman");
            return;
        }

        if (amount <= 0)
        {
            Deny(atm, player, "wg-savings-error-amount");
            return;
        }

        if (_pending.Add(session.UserId))
            TransferAsync(atm, player, session.UserId, amount, toSavings, uiKey, done);
    }

    private async void TransferAsync(Entity<BankATMComponent>? atm, EntityUid player, NetUserId user,
        int amount, bool toSavings, Enum? uiKey, Action? done)
    {
        try
        {
            // Loads the balance into the cache, so the moves below land in one tick.
            var savings = await _coins.GetMonoCoinsBalanceAsync(user);

            if (Deleted(player) || !TryComp<BankAccountComponent>(player, out var bank))
            {
                Deny(atm, player, "bank-atm-menu-no-bank");
                return;
            }

            // The bank side follows whoever plays the body now; if that changed while savings were read, stop.
            if (!_players.TryGetSessionByEntity(player, out var playing) || playing.UserId != user)
            {
                Deny(atm, player, "bank-atm-menu-transaction-denied");
                return;
            }

            if (toSavings ? bank.Balance < amount : savings < amount)
            {
                Deny(atm, player, "bank-insufficient-funds");
                return;
            }

            if (toSavings && TryGetCharacter(user, out _, out var profile)
                && WGStartingMoney.Movable(profile, bank.Balance) is var movable && amount > movable)
            {
                _popup.PopupEntity(Loc.GetString("wg-savings-error-starting",
                    ("held", BankSystemExtensions.ToSpesoString(HumanoidCharacterProfile.DefaultBalance)),
                    ("minutes", WGStartingMoney.Left(profile)),
                    ("room", BankSystemExtensions.ToSpesoString(movable))), player, player);
                if (atm is { } held)
                    _audio.PlayPvs(held.Comp.ErrorSound, held);
                return;
            }

            if (!toSavings && amount > int.MaxValue - bank.Balance)
            {
                Deny(atm, player, "wg-savings-error-bank-full");
                return;
            }

            var limits = _prototype.Index(WGSavingsInterestPrototype.Default);
            var room = limits.Room(savings + _coins.SavingsHold(user));
            if (toSavings && amount > room)
            {
                _popup.PopupEntity(Loc.GetString("wg-savings-error-full",
                    ("max", BankSystemExtensions.ToSpesoString(limits.MaxBalance)),
                    ("room", BankSystemExtensions.ToSpesoString(room))), player, player);
                if (atm is { } full)
                    _audio.PlayPvs(full.Comp.ErrorSound, full);
                return;
            }

            Task saved;
            var before = bank.Balance;
            if (toSavings)
            {
                bool moved;
                using (_bankLedger.Reason(WGBankLedgerKind.Savings))
                    moved = _bank.TryBankWithdraw(player, amount);

                if (!moved)
                {
                    Deny(atm, player, "bank-atm-menu-transaction-denied");
                    return;
                }

                saved = _coins.AddMonoCoinsAsync(user, amount);
            }
            else
            {
                saved = _coins.AddMonoCoinsAsync(user, -amount);

                // Taxed like any deposit: what the tax takes goes straight back to savings.
                bool moved;
                using (_bankLedger.Reason(WGBankLedgerKind.Savings))
                    moved = _bank.TryBankDeposit(player, amount);

                if (!moved)
                {
                    await saved;
                    await _coins.AddMonoCoinsAsync(user, amount);
                    Deny(atm, player, "bank-atm-menu-transaction-denied");
                    return;
                }
            }

            // Read off the bank, since a deposit's tax never reaches it.
            _moved[player] = _moved.GetValueOrDefault(player) + before - bank.Balance;

            _popup.PopupEntity(Loc.GetString(toSavings ? "wg-savings-moved-to-savings" : "wg-savings-moved-to-bank",
                ("amount", BankSystemExtensions.ToSpesoString(amount))), player, player);
            if (atm is { } used)
                _audio.PlayPvs(used.Comp.ConfirmSound, used);
            _adminLog.Add(LogType.ATMUsage, LogImpact.Low,
                $"{ToPrettyString(player):actor} moved {amount} {(toSavings ? "from bank to savings" : "from savings to bank")} at {(atm is { } at ? ToPrettyString(at.Owner).ToString() : "the shift-end panel")}");

            await saved;
        }
        catch (Exception e)
        {
            Log.Error($"Savings transfer of {amount} for {user} failed: {e}");
        }
        finally
        {
            _pending.Remove(user);
            if (atm is { } shown && uiKey != null && !Deleted(shown) && !Deleted(player))
                _bank.UpdateAtmUi(shown, shown.Comp, player, uiKey);
            done?.Invoke();
        }
    }

    private void Deny(Entity<BankATMComponent>? atm, EntityUid player, LocId message)
    {
        _popup.PopupEntity(Loc.GetString(message), player, player);
        if (atm is { } at)
            _audio.PlayPvs(at.Comp.ErrorSound, at);
    }

    private void OnSpawned(PlayerSpawnCompleteEvent ev)
    {
        RecordSpawn(ev.Player.UserId, _timing.CurTime);
    }

    /// <summary>
    /// Counts the account as in the round from this time, unless it already spawned earlier.
    /// </summary>
    public void RecordSpawn(NetUserId user, TimeSpan at)
    {
        _firstSpawn.TryAdd(user, at);
    }

    private void OnCryo(EntityUid uid, BankAccountComponent component, CryosleepBeforeMindRemovedEvent args)
    {
        if (args.User is { } user && !_mobState.IsDead(uid))
            _cryoAt[user] = _timing.CurTime;
    }

    private void OnRunLevel(GameRunLevelChangedEvent ev)
    {
        if (ev.New == GameRunLevel.PostRound)
            PayRoundInterest();
    }

    /// <summary>What a body has moved from its bank to savings this round, less what it moved back.</summary>
    public long NetMoved(EntityUid body)
    {
        return _moved.GetValueOrDefault(body);
    }

    private void OnCleanup(RoundRestartCleanupEvent ev)
    {
        _moved.Clear();
        _firstSpawn.Clear();
        _cryoAt.Clear();
    }

    /// <summary>
    /// Pays interest once to every account that was in the round long enough and ended it alive, in a body with a
    /// bank account or gone to cryo.
    /// </summary>
    public void PayRoundInterest()
    {
        // The main server pays it, or two servers would pay twice.
        if (_side.IsSide)
            return;

        if (!_prototype.TryIndex(WGSavingsInterestPrototype.Default, out var interest))
        {
            Log.Error($"No {nameof(WGSavingsInterestPrototype)} {WGSavingsInterestPrototype.Default}; no savings interest paid.");
            return;
        }

        var now = _timing.CurTime;
        var survived = new Dictionary<NetUserId, TimeSpan>(_cryoAt);

        var query = EntityQueryEnumerator<MindComponent>();
        while (query.MoveNext(out var mind))
        {
            if (mind.UserId is { } user &&
                mind.OwnedEntity is { } body &&
                HasComp<BankAccountComponent>(body) &&
                !_mobState.IsDead(body))
            {
                survived[user] = now;
            }
        }

        foreach (var (user, until) in survived)
        {
            if (_firstSpawn.TryGetValue(user, out var spawned) && until - spawned >= interest.MinimumTime)
                PayInterest(user, interest);
        }
    }

    private async void PayInterest(NetUserId user, WGSavingsInterestPrototype interest)
    {
        try
        {
            var available = await _coins.GetMonoCoinsBalanceAsync(user);
            var earned = interest.InterestOn(available + _coins.SavingsHold(user));
            if (earned <= 0)
                return;

            var total = await _coins.AddMonoCoinsAsync(user, earned);
            _adminLog.Add(LogType.ATMUsage, LogImpact.Low, $"{user} earned {earned} savings interest, savings now {total}");

            if (_players.TryGetSessionById(user, out var session))
            {
                _chat.DispatchServerMessage(session, Loc.GetString("wg-savings-interest-paid",
                    ("amount", BankSystemExtensions.ToSpesoString(earned)),
                    ("rate", interest.Rate * 100),
                    ("total", BankSystemExtensions.ToSpesoString(total))));
            }
        }
        catch (Exception e)
        {
            Log.Error($"Savings interest for {user} failed: {e}");
        }
    }
}
