using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Server.Database;
using Content.Shared._WG.Companies;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._WG.Companies;

/// <summary>What a staff action on a company came to.</summary>
public enum WGCompanyStaffOutcome : byte
{
    Done, Loading, Missing, Invalid, NotMember, Overdraw, Unpaid, HasBalance, Empty,
}

/// <summary>One member's share of a staff payout.</summary>
public readonly record struct WGCompanyStaffPayout(int ProfileId, int Amount);

/// <summary>A share as it went: <paramref name="Paid"/> is false when the bank refused it and it stayed in the account.</summary>
public sealed record WGCompanyStaffPaid(int ProfileId, string Name, int Amount, bool Paid);

public sealed partial class WGCompanySystem
{
    /// <summary>Staff actions running or waiting their turn; a reload waits for them.</summary>
    private int _staffActions;
    /// <summary>Staff actions run one at a time, so each works on what the last one saved.</summary>
    private readonly SemaphoreSlim _staffTurn = new(1, 1);
    /// <summary>Players who connected during a reload and still have to be reminded of warnings.</summary>
    private readonly HashSet<NetUserId> _remindLater = new();

    /// <summary>Whether staff have locked the company.</summary>
    public bool? IsFrozen(int id) => _companies.TryGetValue(id, out var company) ? company.Frozen : null;

    /// <summary>
    /// Locks or unlocks a company: while locked no money moves and members can't change, join or disband it. A lock's
    /// reason is saved with it and shown to its members. One with nobody left stays locked, because an unlocked one is
    /// disbanded with its money at the next reload.
    /// </summary>
    public Task<WGCompanyStaffOutcome> StaffLock(int id, bool locked, string reason, string staff) => InTurn(async () =>
    {
        if (!Loaded)
            return WGCompanyStaffOutcome.Loading;
        if (locked && !WGCompanyPolicy.TryNormalizeNotice(reason, out reason))
            return WGCompanyStaffOutcome.Invalid;
        if (!_companies.TryGetValue(id, out var company))
            return WGCompanyStaffOutcome.Missing;
        if (!locked)
        {
            // Behind the writes under way, so someone who just joined counts.
            await SettleWrites();
            if (!await _db.CompanyHasMembersAsync(id))
                return WGCompanyStaffOutcome.Empty;
        }
        var notice = locked ? Notice(id, WGCompanyNoticeKind.Lock, reason, staff) : null;
        if (!await _db.SetCompanyFrozenAsync(id, locked, notice))
            return WGCompanyStaffOutcome.Missing;
        company.Frozen = locked;
        if (notice != null)
            company.Notices.Insert(0, notice);
        // An edit made during that save carried the old state with it, so it is saved again behind it.
        await SettleWrites();
        PersistCompany(company);
        LogStaff(staff, $"{(locked ? "locked" : "unlocked")} company {company.Name} ({id}){(locked ? $": {reason}" : "")}");
        TellMembers(id, locked
            ? Loc.GetString("wg-company-locked-message", ("company", company.Name), ("reason", reason))
            : Loc.GetString("wg-company-unlocked-message", ("company", company.Name)));
        Touch(company);
        return WGCompanyStaffOutcome.Done;
    });

    /// <summary>Warns a company: online members are told now, and it stays in the Company window until the owner acknowledges it.</summary>
    public Task<WGCompanyStaffOutcome> StaffWarn(int id, string text, string staff) => InTurn(async () =>
    {
        if (!Loaded)
            return WGCompanyStaffOutcome.Loading;
        if (!WGCompanyPolicy.TryNormalizeNotice(text, out text))
            return WGCompanyStaffOutcome.Invalid;
        if (!_companies.TryGetValue(id, out var company))
            return WGCompanyStaffOutcome.Missing;
        var notice = Notice(id, WGCompanyNoticeKind.Warning, text, staff);
        notice.Id = await _db.AddCompanyNoticeAsync(notice);
        company.Notices.Insert(0, notice);
        LogStaff(staff, $"warned company {company.Name} ({id}): {text}");
        TellMembers(id, Loc.GetString("wg-company-warned-message", ("company", company.Name), ("text", text)));
        Touch(company);
        return WGCompanyStaffOutcome.Done;
    });

    /// <summary>
    /// Pays members from the account, online or not, and takes <paramref name="remove"/> out of the game. Works while
    /// locked. A share that can't be paid stays in the account.
    /// </summary>
    public Task<(WGCompanyStaffOutcome Outcome, List<WGCompanyStaffPaid> Paid)> StaffDisburse(int id,
        IReadOnlyList<WGCompanyStaffPayout> payouts, long remove, string reason, string staff) => InTurn(async () =>
    {
        var paid = new List<WGCompanyStaffPaid>();
        if (!Loaded)
            return (WGCompanyStaffOutcome.Loading, paid);
        if (!_companies.TryGetValue(id, out var company))
            return (WGCompanyStaffOutcome.Missing, paid);
        if (remove < 0 || payouts.Count == 0 && remove == 0 || payouts.Any(payout => payout.Amount <= 0) ||
            payouts.Select(payout => payout.ProfileId).Distinct().Count() != payouts.Count ||
            !WGCompanyPolicy.TryNormalizeNotice(reason, out reason))
            return (WGCompanyStaffOutcome.Invalid, paid);
        if (payouts.Any(payout => !company.Members.ContainsKey(payout.ProfileId)))
            return (WGCompanyStaffOutcome.NotMember, paid);
        // Compared this way round, so a huge amount to remove can't overflow the sum.
        if (remove > company.Balance || payouts.Sum(payout => (long) payout.Amount) > company.Balance - remove)
            return (WGCompanyStaffOutcome.Overdraw, paid);

        if (remove > 0)
        {
            if (!await StaffTransact(company, WGCompanyLedgerKind.AdminAdjust, remove, reason, async entry =>
                {
                    await _db.RecordCompanyTransactionAsync(entry);
                    return true;
                }))
                throw new InvalidOperationException($"Could not remove {remove} from company {id}.");
            LogStaff(staff, $"removed {remove} from company {company.Name} ({id}): {reason}");
        }
        foreach (var payout in payouts)
        {
            // Gone since the last share was paid.
            if (!company.Members.TryGetValue(payout.ProfileId, out var member))
            {
                paid.Add(new WGCompanyStaffPaid(payout.ProfileId, string.Empty, payout.Amount, false));
                continue;
            }
            var landed = await StaffTransact(company, WGCompanyLedgerKind.Payment, payout.Amount, $"{member.Name}: {reason}",
                entry => _bank.PayFromCompany(member.User, member.Slot, member.Profile, payout.Amount, entry, company.Name));
            if (landed && _players.TryGetSessionById(member.User, out var session))
            {
                _chat.DispatchServerMessage(session, Loc.GetString("wg-company-staff-paid-message", ("company", company.Name),
                    ("amount", payout.Amount), ("name", member.Name), ("reason", reason)));
            }
            LogStaff(staff, $"{(landed ? "paid" : "could not pay")} {payout.Amount} from company {company.Name} ({id}) to {member.Name} ({member.User}): {reason}");
            paid.Add(new WGCompanyStaffPaid(payout.ProfileId, member.Name, payout.Amount, landed));
        }
        Touch(company);
        return (paid.All(share => share.Paid) ? WGCompanyStaffOutcome.Done : WGCompanyStaffOutcome.Unpaid, paid);
    });

    /// <summary>Deletes a company. One with money left is refused unless <paramref name="forfeit"/> says to delete that too.</summary>
    public Task<WGCompanyStaffOutcome> StaffDisband(int id, bool forfeit, string reason, string staff) => InTurn(async () =>
    {
        if (!Loaded)
            return WGCompanyStaffOutcome.Loading;
        if (!WGCompanyPolicy.TryNormalizeNotice(reason, out reason))
            return WGCompanyStaffOutcome.Invalid;
        if (!_companies.TryGetValue(id, out var company))
            return WGCompanyStaffOutcome.Missing;
        if (company.Balance > 0 && !forfeit)
            return WGCompanyStaffOutcome.HasBalance;
        // Locked until it is gone, so no money comes in after that check.
        var frozen = company.Frozen;
        company.Frozen = true;
        try
        {
            await SettleWrites();
            await _db.DeleteCompanyAsync(id);
        }
        catch
        {
            company.Frozen = frozen;
            PersistCompany(company);
            throw;
        }
        LogStaff(staff, $"deleted company {company.Name} ({id}) with a balance of {company.Balance}: {reason}");
        TellMembers(id, Loc.GetString("wg-company-deleted-message", ("company", company.Name), ("reason", reason)));
        AdminDisband(id);
        return WGCompanyStaffOutcome.Done;
    });

    /// <summary>Runs a staff action once the ones before it are done.</summary>
    private async Task<T> InTurn<T>(Func<Task<T>> action)
    {
        _staffActions++;
        try
        {
            await _staffTurn.WaitAsync();
            try
            {
                return await action();
            }
            finally
            {
                _staffTurn.Release();
            }
        }
        finally
        {
            _staffActions--;
        }
    }

    /// <summary>
    /// Takes money out of the account with a save that says whether it landed. The amount is held back during the save
    /// and returned if it fails.
    /// </summary>
    private async Task<bool> StaffTransact(Company company, WGCompanyLedgerKind kind, long amount, string note,
        Func<WolfgateCompanyLedger, Task<bool>> save)
    {
        await SettleWrites();
        if (_companies.GetValueOrDefault(company.Id) != company || company.Balance < amount)
            return false;
        company.Balance -= amount;
        var newest = company.Ledger.FirstOrDefault();
        var entry = LedgerEntry(company, kind, -amount, null, Loc.GetString("wg-company-staff-actor"), note);
        var saved = false;
        try
        {
            saved = await save(entry);
        }
        catch (Exception e)
        {
            _log.Error($"Could not take {amount} from company {company.Id}: {e}");
        }
        var overlapped = company.Ledger.FirstOrDefault() != newest;
        if (saved)
            AddToLedger(company, entry);
        else
            company.Balance += amount;
        if (overlapped)
            await SaveBalance(company);
        return saved;
    }

    /// <summary>Saves the balance again after overlapping transactions, whose rows may have landed in either order.</summary>
    private async Task SaveBalance(Company company)
    {
        try
        {
            for (var attempt = 0; attempt < 5; attempt++)
            {
                await SettleWrites();
                var balance = company.Balance;
                await _db.SetCompanyBalanceAsync(company.Id, balance);
                if (company.Balance == balance)
                    return;
            }
        }
        catch (Exception e)
        {
            _log.Error($"Could not save the balance of company {company.Id}: {e}");
        }
    }

    /// <summary>Waits for the writes started so far.</summary>
    private Task SettleWrites() => Task.WhenAll(_pendingWrites.ToArray());

    private static WolfgateCompanyNotice Notice(int id, WGCompanyNoticeKind kind, string text, string staff) => new()
    {
        CompanyId = id, Kind = (int) kind, Time = DateTime.UtcNow, Text = text, Staff = staff.Length > 64 ? staff[..64] : staff,
    };

    private string? AcknowledgeNotice(Company company, int id)
    {
        if (company.Notices.FirstOrDefault(row => row.Id == id) is not { AcknowledgedAt: null } notice)
            return "wg-company-error-denied";
        notice.AcknowledgedAt = DateTime.UtcNow;
        Track(SaveAcknowledgement(company, notice, notice.AcknowledgedAt.Value));
        return null;
    }

    /// <summary>Saves an acknowledgement; if that fails the warning comes back.</summary>
    private async Task SaveAcknowledgement(Company company, WolfgateCompanyNotice notice, DateTime time)
    {
        try
        {
            await _db.AcknowledgeCompanyNoticeAsync(notice.Id, time);
        }
        catch
        {
            notice.AcknowledgedAt = null;
            Touch(company);
            throw;
        }
    }

    /// <summary>What members see: warnings the owner hasn't acknowledged, and why the company is locked.</summary>
    private static WGCompanyNotice[] ShownNotices(Company company)
    {
        var reason = company.Frozen ? company.Notices.FirstOrDefault(notice => notice.Kind == (int) WGCompanyNoticeKind.Lock) : null;
        return company.Notices
            .Where(notice => notice == reason || notice.Kind == (int) WGCompanyNoticeKind.Warning && notice.AcknowledgedAt == null)
            .Select(notice => new WGCompanyNotice(notice.Id, (WGCompanyNoticeKind) notice.Kind, notice.Time, notice.Text))
            .ToArray();
    }

    /// <summary>
    /// Whether a lock stops a request. Members may still leave, look and join the round; nothing may change the
    /// company, and the last member can't disband it by leaving.
    /// </summary>
    private static bool LockRefuses(WGCompanyAction action, Company? own, Company? target) => action switch
    {
        WGCompanyAction.AcceptInvite or WGCompanyAction.Apply or WGCompanyAction.JoinOpen => target is { Frozen: true },
        WGCompanyAction.Leave => own is { Frozen: true, Members.Count: <= 1 },
        WGCompanyAction.Create or WGCompanyAction.DeclineInvite or WGCompanyAction.CancelApplication or WGCompanyAction.RequestProfile or
            WGCompanyAction.JoinAsRank or WGCompanyAction.AcknowledgeNotice => false,
        _ => own is { Frozen: true },
    };

    /// <summary>Reads a joining player's profile ids, then reminds an owner of warnings they haven't acknowledged.</summary>
    private async Task RefreshAndRemind(ICommonSession session)
    {
        await RefreshProfileIds(session.UserId);
        if (Loaded)
            Remind(session);
        else if (session.Status == SessionStatus.InGame)
            _remindLater.Add(session.UserId);
    }

    /// <summary>Reminds everyone who connected while companies were loading.</summary>
    private void RemindWaiting()
    {
        foreach (var user in _remindLater)
        {
            if (_players.TryGetSessionById(user, out var session))
                Remind(session);
        }
        _remindLater.Clear();
    }

    private void Remind(ICommonSession session)
    {
        foreach (var company in _companies.Values)
        {
            if (!company.Members.TryGetValue(company.Owner, out var owner) || owner.User != session.UserId)
                continue;
            foreach (var notice in ShownNotices(company))
            {
                if (notice.Kind == WGCompanyNoticeKind.Warning)
                    _chat.DispatchServerMessage(session, Loc.GetString("wg-company-warned-message", ("company", company.Name), ("text", notice.Text)));
            }
        }
    }

    private void TellMembers(int id, string message)
    {
        if (!_companies.TryGetValue(id, out var company))
            return;
        foreach (var user in company.Members.Values.Select(member => member.User).Distinct())
        {
            if (_players.TryGetSessionById(user, out var session))
                _chat.DispatchServerMessage(session, message);
        }
    }

    private void LogStaff(string staff, string what) =>
        _adminLog.Add(Shared.Database.LogType.AdminCommands, Shared.Database.LogImpact.Medium, $"{staff} {what}");
}
