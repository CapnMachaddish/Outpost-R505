using System.Threading.Tasks;
using Content.Server._WG.Bench;
using Content.Server.Database;
using Content.Shared._NF.Bank.Events;
using Content.Shared._WG.BankLedger;
using Content.Shared.Preferences;
using Robust.Shared.Network;

namespace Content.Server._NF.Bank;

public sealed partial class BankSystem
{
    /// <summary>
    /// Pays a company member's character, online or not, in the same save as the company's debit. While it saves, the
    /// player's character edits, deletions, other bank changes and reconnect all wait, as for a V.NET payment.
    /// </summary>
    internal async Task<bool> PayFromCompany(NetUserId user, int slot, int profileId, int amount, WolfgateCompanyLedger entry, string company)
    {
        while (PendingViperPayment(user) is { } pending)
            await pending;

        int? expected = null;
        if (_prefsManager.TryGetCachedPreferences(user, out var cached))
        {
            if (cached.Characters.GetValueOrDefault(slot) is not HumanoidCharacterProfile profile || amount > int.MaxValue - profile.BankBalance)
                return false;
            expected = profile.BankBalance;
        }
        // Their characters are still loading, from a read that may miss this payment.
        else if (_playerManager.TryGetSessionById(user, out _))
            return false;

        var payment = new WGVgPayment(user, slot, amount, expected) { Label = ((int) WGBankLedgerKind.Company, company) };
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _saving[user] = done.Task;
        try
        {
            if (!await _db.PayFromCompanyAsync(entry, payment, profileId))
                return false;

            if (payment.Mailed)
                return true;

            // It is saved now: a failure to show it must not look like a failure to pay.
            try
            {
                _prefsManager.ApplyViperBalance(payment);
                WgLedger(user.UserId, slot, amount, payment.Balance, (WGBankLedgerKind.Company, company));
                AnnounceCompanyPayment(payment);
            }
            catch (Exception e)
            {
                _log.Error($"Could not show {user} a company payment of {amount}: {e}");
            }
            return true;
        }
        finally
        {
            _saving.Remove(user);
            done.SetResult();
        }
    }

    private void AnnounceCompanyPayment(WGVgPayment payment)
    {
        if (!_playerManager.TryGetSessionById(payment.User, out var session))
            return;

        _prefsManager.ResendPreferences(payment.User);
        if (_prefsManager.TryGetCachedPreferences(payment.User, out var prefs) && prefs.SelectedCharacterIndex == payment.Slot)
        {
            if (session.AttachedEntity is { } body)
                RefreshBalance(body);
            RaiseLocalEvent(new BalanceChangedEvent(session, payment.Balance));
        }
        RaiseLocalEvent(new WGBankGainEvent(session, payment.Delta));
    }
}