using Robust.Shared.Network;

namespace Content.Server._Mono.MonoCoins;

/// <summary>One account-wide reserve per victim. The database retains the money until redemption.</summary>
public sealed partial class MonoCoinsManager
{
    private readonly Dictionary<NetUserId, int> _wireHolds = new();

    /// <summary>Reserved funds still count toward the deposit limit and earn interest until paid.</summary>
    internal int SavingsHold(NetUserId user) => _wireHolds.GetValueOrDefault(user);

    private long AvailableSavings(NetUserId user, long balance) =>
        Math.Max(0, balance - SavingsHold(user));

    internal bool ReserveSavings(NetUserId user, int amount)
    {
        if (amount <= 0 || GetMonoCoinsBalance(user) < amount || !_wireHolds.TryAdd(user, amount))
            return false;

        RefreshSavings(user);
        return true;
    }

    /// <summary>Mirror a committed debit once, or simply make the reserve spendable again.</summary>
    internal void ReleaseSavings(NetUserId user, bool paid)
    {
        if (!_wireHolds.Remove(user, out var held))
            return;

        if (paid)
            _cachedBalance[user] = Math.Max(0, _cachedBalance[user] - held);
        RefreshSavings(user);
    }

    private void RefreshSavings(NetUserId user)
    {
        if (_player.TryGetSessionById(user, out var session))
            SendBalance(session.Channel);
    }
}
