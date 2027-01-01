using System.Linq;
using System.Threading.Tasks;
using Content.Server._WG.Bench;
using Content.Server.Database;
using Content.Shared._NF.Bank.Events;
using Content.Shared._WG.BankLedger;
using Robust.Shared.Network;

namespace Content.Server._NF.Bank;

/// <summary>V.NET holds stay in the account until settlement and expire with the round.</summary>
public sealed partial class BankSystem
{
    private readonly Dictionary<(NetUserId, int), int> _viperHolds = new();

    internal int ViperHold(NetUserId user, int slot) => _viperHolds.GetValueOrDefault((user, slot));

    internal void ChangeViperHold(NetUserId user, int slot, int delta)
    {
        var held = ViperHold(user, slot) + delta;
        if (held == 0)
            _viperHolds.Remove((user, slot));
        else
            _viperHolds[(user, slot)] = held;
    }

    internal void ClearViperHolds() => _viperHolds.Clear();

    /// <summary>Whether a signed contract still counts on money of one of the player's characters.</summary>
    internal bool HasViperHold(NetUserId user) => _viperHolds.Any(hold => hold.Key.Item1 == user && hold.Value > 0);

    private readonly Dictionary<NetUserId, Task> _saving = new();

    internal bool ViperPaymentPending(NetUserId user) => _saving.ContainsKey(user);

    /// <summary>How many payments were started, so a read of a stored profile can tell whether one came between.</summary>
    internal int ViperPaymentsStarted { get; private set; }

    internal Task? PendingViperPayment(NetUserId user) => _saving.GetValueOrDefault(user);

    /// <summary>Publish a batch only after all of its balances have been committed.</summary>
    internal async Task<bool> PayVipers(WGVgPayment[] payments, bool persistent)
    {
        if (payments.Any(p => ViperPaymentPending(p.User)) || !WGVgPayment.Balanced(payments))
            return false;

        ViperPaymentsStarted++;
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        foreach (var payment in payments)
            _saving[payment.User] = done.Task;

        try
        {
            if (persistent)
            {
                foreach (var payment in payments)
                    payment.Label = ((int) WGBankLedgerKind.Payment, Loc.GetString("wg-bank-ledger-note-vnet"));

                try
                {
                    await _db.SaveViperPaymentAsync(payments);
                }
                catch (Exception e)
                {
                    _log.Error($"Could not save Viper payment: {e}");
                    return false;
                }
            }

            // A failed refresh must never turn a committed payment into a second collection.
            foreach (var payment in payments)
            {
                try
                {
                    if (payment.FromSavings)
                    {
                        _coins.ReleaseSavings(payment.User, paid: true);
                        continue;
                    }

                    // It waits for them on the other server, whose ledger row it gets.
                    if (payment.Mailed)
                        continue;

                    _prefsManager.ApplyViperBalance(payment);
                    WgLedger(payment.User.UserId, payment.Slot, payment.Delta, payment.Balance,
                        (WGBankLedgerKind.Payment, Loc.GetString("wg-bank-ledger-note-vnet")));
                }
                catch (Exception e)
                {
                    _log.Error($"Could not refresh Viper balance for {payment.User}: {e}");
                }
            }

            foreach (var payment in payments)
            {
                try
                {
                    if (payment.FromSavings || payment.Mailed || !_playerManager.TryGetSessionById(payment.User, out var session))
                        continue;

                    if (payment.Delta > 0)
                        RaiseLocalEvent(new WGBankGainEvent(session, payment.Delta));

                    if (!_prefsManager.TryGetCachedPreferences(payment.User, out var prefs)
                        || prefs.SelectedCharacterIndex != payment.Slot)
                        continue;

                    if (session.AttachedEntity is { } body)
                        RefreshBalance(body);
                    _prefsManager.ResendPreferences(payment.User);
                    RaiseLocalEvent(new BalanceChangedEvent(session, payment.Balance));
                }
                catch (Exception e)
                {
                    _log.Error($"Could not announce Viper balance for {payment.User}: {e}");
                }
            }

            return true;
        }
        finally
        {
            foreach (var payment in payments)
                _saving.Remove(payment.User);
            done.SetResult();
        }
    }
}
