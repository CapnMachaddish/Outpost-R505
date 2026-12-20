using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Robust.Shared.Network;

namespace Content.Server.Database;

/// <summary>A signed change to one profile balance. Offline recipients have no cached starting balance.</summary>
public sealed record WGVgPayment(NetUserId User, int Slot, int Delta, int? Expected)
{
    internal int Balance = checked(Expected.GetValueOrDefault() + Delta);

    /// <summary>A fee withheld from the debit, zero for ordinary contracts.</summary>
    internal int Fee { get; init; }

    /// <summary>Blackwire can debit the account's savings instead of the selected character.</summary>
    internal bool FromSavings { get; init; }

    internal static bool Balanced(WGVgPayment[] payments) =>
        payments.Length >= 2 && payments.All(p => (!p.FromSavings || p.Delta < 0) && p.Fee >= 0 && (p.Fee == 0 || p.Fee < -(long) p.Delta))
        && payments.Sum(p => (long) p.Delta + p.Fee) == 0;
}

public partial interface IServerDbManager
{
    /// <summary>Commit the debit and all credits in one transaction, ordered with other character saves.</summary>
    Task SaveViperPaymentAsync(WGVgPayment[] payments);
}

public sealed partial class ServerDbManager
{
    public Task SaveViperPaymentAsync(WGVgPayment[] payments)
    {
        DbWriteOpsMetric.Inc();
        return _wgProfileWrites.RunMany(payments.Select(p => p.User),
            () => RunDbCommand(() => _db.SaveViperPaymentAsync(payments)));
    }
}

public abstract partial class ServerDbBase
{
    /// <summary>EF commits a single SaveChanges atomically. No profile is saved if any leg fails.</summary>
    internal async Task SaveViperPaymentAsync(WGVgPayment[] payments)
    {
        if (!WGVgPayment.Balanced(payments))
            throw new InvalidOperationException("Unbalanced Viper payment.");

        await using var db = await GetDb();
        foreach (var payment in payments)
        {
            if (payment.FromSavings)
            {
                var account = await db.DbContext.Preference.SingleAsync(p => p.UserId == payment.User.UserId);
                if (account.MonoCoins < -(long) payment.Delta)
                    throw new InvalidOperationException("Insufficient savings for Blackwire payment.");

                account.MonoCoins += payment.Delta;
                continue;
            }

            var profile = await db.DbContext.Profile.SingleAsync(p =>
                p.Preference.UserId == payment.User.UserId && p.Slot == payment.Slot);
            if (payment.Expected is { } before && profile.BankBalance != before)
                throw new InvalidOperationException("Viper payment balance changed.");

            profile.BankBalance = checked(profile.BankBalance + payment.Delta);
            payment.Balance = profile.BankBalance;
            if (profile.BankBalance < 0)
                throw new InvalidOperationException("Insufficient funds for Viper payment.");
        }

        await db.DbContext.SaveChangesAsync();
    }
}
