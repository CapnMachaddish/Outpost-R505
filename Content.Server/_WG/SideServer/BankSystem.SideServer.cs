using System.Linq;
using System.Threading.Tasks;
using Content.Server._WG.SideServer;
using Content.Server.Database;
using Content.Shared._NF.Bank.Events;
using Content.Shared._WG.BankLedger;
using Content.Shared._WG.SideServer;
using Content.Shared.Preferences;
using Robust.Shared.Network;

namespace Content.Server._NF.Bank;

public sealed partial class BankSystem
{
    [Dependency] private WGSideServerManager _wgSide = default!;

    /// <summary>
    /// How much of a deposit a side server lets into the shared bank. This is the place for the limit on what a character
    /// can earn there in a day. There is none yet, so all of it is let in.
    /// </summary>
    private int WgSideEarning(NetUserId user, int slot, int amount)
    {
        return amount;
    }

    /// <summary>Whether cash may come out of a bank. Where all is free it would come out of nothing.</summary>
    public bool WgGivesCash => _wgSide.Purse != WGPurse.None;

    /// <summary>
    /// Whether a character still has the balance of the last round's money, for the moment between a change of money and
    /// the reading of its new balance. Nothing is paid out of it or into it then.
    /// </summary>
    private bool WgWrongPurse(HumanoidCharacterProfile profile) => _wgSide.IsSide && profile.Purse != _wgSide.Purse;

    /// <summary>
    /// Sends money to a character whose account the other server holds. It waits there and is paid in by the server that
    /// holds the account, once. Only bank money can be sent: a wallet is no other server's to fill.
    /// </summary>
    private async Task<bool> WgMail(NetUserId user, int slot, string name, int amount, (WGBankLedgerKind Kind, string Note)? label)
    {
        if (_wgSide.Purse != WGPurse.Bank)
            return false;

        var (kind, note) = label ?? (WGBankLedgerKind.Deposit, string.Empty);
        return await _db.SendMail(user, slot, name, amount, (int) kind, note);
    }

    /// <summary>
    /// Pays in what waits for a player who joins, before their characters are loaded. A change to a stored character that
    /// is under way reads the balance again after it.
    /// </summary>
    internal async Task PayMailAtJoin(NetUserId user)
    {
        while (PendingViperPayment(user) is { } pending)
            await pending;

        ViperPaymentsStarted++;
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _saving[user] = done.Task;
        try
        {
            await _db.PayMail(user);
        }
        finally
        {
            _saving.Remove(user);
            done.SetResult();
        }
    }

    /// <summary>
    /// Pays in what the other server sent to a player who is here. While it saves, everything else that touches their
    /// balances waits, as for a V.NET payment.
    /// </summary>
    internal async Task PaySideMail(NetUserId user)
    {
        while (PendingViperPayment(user) is { } pending)
            await pending;

        if (!_prefsManager.TryGetCachedPreferences(user, out var prefs))
            return;

        var before = prefs.Characters
            .Where(c => c.Value is HumanoidCharacterProfile { Purse: WGPurse.Bank })
            .ToDictionary(c => c.Key, c => ((HumanoidCharacterProfile) c.Value).BankBalance);

        ViperPaymentsStarted++;
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _saving[user] = done.Task;
        try
        {
            Dictionary<int, int> after;
            List<WGWaitingMail>? waited = null;
            try
            {
                waited = await _db.WaitingMail(user);
                if (waited.Count == 0)
                    return;

                var paid = await _db.PayMail(user, before);
                after = paid.GroupBy(p => p.Slot).ToDictionary(g => g.Key, g => g.Last().Balance);
            }
            catch (WGLeaseLostException)
            {
                return;
            }
            catch (Exception e)
            {
                _log.Error($"Paying in what waits for {user} failed, or the answer was lost: {e}");
                if (waited == null)
                    return;

                // It may have been saved. Until that is known, a save of the old balance could take it away again.
                if (await WgStillWaiting(user) is not { } waiting)
                {
                    if (_playerManager.TryGetSessionById(user, out var lost))
                        lost.Channel.Disconnect(Loc.GetString("wg-side-lost"));
                    return;
                }

                // What has gone was paid. Going by the stored balance would also take in saves that failed before this.
                after = waited.Where(w => waiting.All(m => m.Id != w.Id) && before.ContainsKey(w.Slot))
                    .GroupBy(w => w.Slot)
                    .ToDictionary(g => g.Key, g => before[g.Key] + g.Sum(w => w.Amount));
            }

            foreach (var (slot, balance) in after)
            {
                if (balance == before[slot])
                    continue;

                var payment = new WGVgPayment(user, slot, balance - before[slot], before[slot]);
                _prefsManager.ApplyViperBalance(payment);
                _wgLedger.ReadAgain(user.UserId, slot);
                AnnounceCompanyPayment(payment);
            }
        }
        catch (Exception e)
        {
            _log.Error($"Could not show {user} money from the other server: {e}");
        }
        finally
        {
            _saving.Remove(user);
            done.SetResult();
        }
    }

    private async Task<List<WGWaitingMail>?> WgStillWaiting(NetUserId user)
    {
        for (var i = 0; i < 10; i++)
        {
            try
            {
                return await _db.WaitingMail(user);
            }
            catch (Exception e)
            {
                _log.Error($"Could not read what waits for {user} again: {e.Message}");
                await Task.Delay(TimeSpan.FromSeconds(1));
            }
        }

        return null;
    }
}
