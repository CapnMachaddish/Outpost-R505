using System.Linq;
using Content.Server._WG.BankLedger;
using Content.Server.Stack;
using Content.Shared._Mono.Traits.Physical;
using Content.Shared._NF.Bank.BUI;
using Content.Shared._NF.Bank.Components;
using Content.Shared._NF.Bank.Events;
using Content.Shared._WG.BankLedger;
using Content.Shared._WG.Bench;
using Content.Shared._WG.CCVar;
using Content.Shared.Preferences;
using Content.Shared.Database;
using Content.Shared.Security;
using Content.Shared.Stacks;
using Robust.Server.Player;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._WG.Bench;

/// <summary>Taking fines, garnishing debt from later gains, and making long or large debtors Wanted.</summary>
public sealed partial class WGBenchSystem
{
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private WGBankLedgerSystem _ledger = default!;
    [Dependency] private StackSystem _stacks = default!;

    private static readonly ProtoId<StackPrototype> CashStack = "Credit";

    private const SectorBankAccount _nfsd = SectorBankAccount.Nfsd;

    private readonly Dictionary<NetUserId, WGBenchDebtor> _debtors = new();

    /// <summary>What a player still owes the Bench across all their tickets.</summary>
    public int Owed(NetUserId user)
    {
        return _tickets.Where(t => t.User == user && !t.Pardoned).Sum(t => t.Owed);
    }

    /// <summary>Takes what the offender can pay of a new ticket and starts watching their bank for the rest.</summary>
    private void Collect(ICommonSession session, WGBenchTicket ticket)
    {
        _bank.TryGetBalance(session, out var balance);
        var take = WGBenchMath.Collect(balance, ticket.Total);
        if (take > 0 && Take(session, take, "wg-bank-ledger-note-bench-fine"))
        {
            ticket.Paid = take;
            _bank.TrySectorDeposit(_nfsd, take, LedgerEntryType.StationDepositFines);
        }

        ticket.Owed = ticket.Total - ticket.Paid;
        if (ticket.Owed <= 0)
            return;

        var debtor = Debtor(session.UserId);
        _bank.TryGetBalance(session, out var after);
        debtor.LastBalance = after;
    }

    private WGBenchDebtor Debtor(NetUserId user)
    {
        if (!_debtors.TryGetValue(user, out var debtor))
            _debtors[user] = debtor = new WGBenchDebtor();
        return debtor;
    }

    /// <summary>Notes each gain to a debtor's bank; the garnish is taken on the next update, outside the bank's call.</summary>
    private void OnBalanceChanged(BalanceChangedEvent ev)
    {
        if (!_debtors.TryGetValue(ev.Session.UserId, out var debtor))
            return;

        if (debtor.LastBalance is { } last && ev.Amount > last)
            debtor.Pending += ev.Amount - last;
        debtor.LastBalance = ev.Amount;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_timing.CurTime < _nextRefresh)
            return;

        _nextRefresh = _timing.CurTime + RefreshInterval;
        Garnish();
        foreach (var user in _tickets.Where(t => t.Owed > 0 && !t.Overdue).Select(t => t.User).Distinct().ToList())
        {
            Escalate(user);
        }

        RefreshOpen();
    }

    /// <summary>Takes each debtor's share of what they gained since the last update, oldest ticket first.</summary>
    private void Garnish()
    {
        var share = _cfg.GetCVar(BenchCVars.Garnish);
        foreach (var (user, debtor) in _debtors)
        {
            if (debtor.Pending <= 0)
                continue;

            var gained = debtor.Pending;
            debtor.Pending = 0;
            var cut = WGBenchMath.Garnish(gained, share, Owed(user));
            if (cut <= 0 || SessionOf(user) is not { } session || !Take(session, cut, "wg-bank-ledger-note-wage-garnish"))
                continue;

            _bank.TrySectorDeposit(_nfsd, cut, LedgerEntryType.StationDepositFines);
            Apply(user, cut);
            var owed = Owed(user);
            _chat.DispatchServerMessage(session, Loc.GetString("wg-bench-garnished", ("amount", cut), ("owed", owed)));
            if (owed <= 0)
                Escalate(user);
        }
    }

    /// <summary>
    /// Pays as much of someone's own debt as they can cover: from their bank, then from the thalers in their hands. An
    /// Ironman pays in cash alone. Outlawry carries no debt, so it stays for a judge to lift. Returns what is still owed.
    /// </summary>
    public int PayDebt(EntityUid debtor, out int paid)
    {
        paid = 0;
        if (!TryComp<ActorComponent>(debtor, out var actor))
            return 0;

        var session = actor.PlayerSession;
        var owed = Owed(session.UserId);
        if (owed <= 0)
            return 0;

        if (!HasComp<IronmanComponent>(debtor) && _bank.TryGetBalance(session, out var balance))
        {
            var take = WGBenchMath.Collect(balance, owed);
            if (take > 0 && Take(session, take, "wg-bank-ledger-note-bench-fine"))
                paid = take;
        }

        paid += TakeCash(debtor, owed - paid);
        if (paid <= 0)
            return owed;

        _bank.TrySectorDeposit(_nfsd, paid, LedgerEntryType.StationDepositFines);
        Apply(session.UserId, paid);
        Escalate(session.UserId);
        _adminLog.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(debtor):player} paid {paid} of their Bench debt, {owed - paid} left");
        return owed - paid;
    }

    /// <summary>Takes up to an amount in thalers from someone's hands and returns what it took.</summary>
    private int TakeCash(EntityUid user, int amount)
    {
        var taken = 0;
        foreach (var held in _hands.EnumerateHeld(user).ToList())
        {
            if (taken >= amount)
                break;

            if (!TryComp<StackComponent>(held, out var stack) || stack.StackTypeId != CashStack.Id)
                continue;

            var part = Math.Min(amount - taken, stack.Count);
            _stacks.SetCount(held, stack.Count - part, stack);
            taken += part;
        }

        return taken;
    }

    /// <summary>Pays an amount off a player's tickets, oldest first.</summary>
    private void Apply(NetUserId user, int amount)
    {
        foreach (var ticket in _tickets.Where(t => t.User == user && !t.Pardoned && t.Owed > 0))
        {
            if (amount <= 0)
                break;

            var part = Math.Min(amount, ticket.Owed);
            ticket.Owed -= part;
            ticket.Paid += part;
            amount -= part;
        }
    }

    /// <summary>
    /// Marks overdue tickets, then sets the player's record Wanted if any ticket holds them, or clears a Wanted the
    /// Bench set once none does.
    /// </summary>
    private void Escalate(NetUserId user)
    {
        var now = _timing.CurTime;
        var cap = _cfg.GetCVar(BenchCVars.DebtCap);
        var owed = Owed(user);
        var tickets = _tickets.Where(t => t.User == user).ToList();
        foreach (var ticket in tickets)
        {
            if (!ticket.Pardoned && ticket.Owed > 0 && !ticket.Overdue && (now >= ticket.Deadline || owed > cap))
                ticket.Overdue = true;
        }

        var holding = tickets.FirstOrDefault(t => t.Wanting);
        var debtor = Debtor(user);
        if (holding != null)
        {
            if (debtor.MarkedWanted || RecordKey(holding.Offender) is not { } key)
                return;

            var reason = holding.Level == WGPenaltyLevel.Outlawry
                ? Loc.GetString("wg-bench-wanted-outlaw", ("number", holding.Number))
                : Loc.GetString("wg-bench-wanted-debt", ("owed", owed));
            _criminalRecords.TryChangeStatus(key, SecurityStatus.Wanted, reason, Loc.GetString("wg-bench-stamp"));
            debtor.MarkedWanted = true;
            if (SessionOf(user) is { } session)
                _chat.DispatchServerMessage(session, Loc.GetString("wg-bench-now-wanted"));
            return;
        }

        if (!debtor.MarkedWanted)
            return;

        debtor.MarkedWanted = false;
        if (tickets.Count > 0 && RecordKey(tickets[0].Offender) is { } clearKey)
            _criminalRecords.TryChangeStatus(clearKey, SecurityStatus.None, null, Loc.GetString("wg-bench-stamp"));
    }

    private ICommonSession? SessionOf(NetUserId user)
    {
        return _players.TryGetSessionById(user, out var session) ? session : null;
    }

    /// <summary>Withdraws from a player's bank, through their body if it carries the account so it shows at once; the bank ledger notes it as a fine.</summary>
    private bool Take(ICommonSession session, int amount, LocId note)
    {
        using var ledgerReason = _ledger.Reason(WGBankLedgerKind.Fine, Loc.GetString(note));
        if (session.AttachedEntity is { } body && HasComp<BankAccountComponent>(body))
            return _bank.TryBankWithdraw(body, amount);

        return Profile(session) is { } found
            && _bank.TryBankWithdraw(session, found.Prefs, found.Profile, amount, out _);
    }

    /// <summary>Deposits untaxed into a player's bank, as <see cref="Take"/> withdraws, or hands an Ironman cash.</summary>
    private bool Give(ICommonSession session, int amount)
    {
        if (session.AttachedEntity is { } ironman && HasComp<IronmanComponent>(ironman))
        {
            _hands.PickupOrDrop(ironman, _stacks.Spawn(amount, CashStack, Transform(ironman).Coordinates));
            return true;
        }

        using var ledgerReason = _ledger.Reason(WGBankLedgerKind.Refund, Loc.GetString("wg-bank-ledger-note-bench-fine"));
        if (session.AttachedEntity is { } body && HasComp<BankAccountComponent>(body))
            return _bank.TryBankDeposit(body, amount, tax: false);

        return Profile(session) is { } found
            && _bank.TryBankDeposit(session, found.Prefs, found.Profile, amount, out _);
    }

    private (PlayerPreferences Prefs, HumanoidCharacterProfile Profile)? Profile(ICommonSession session)
    {
        if (!_prefs.TryGetCachedPreferences(session.UserId, out var prefs)
            || prefs.SelectedCharacter is not HumanoidCharacterProfile profile)
            return null;
        return (prefs, profile);
    }
}
