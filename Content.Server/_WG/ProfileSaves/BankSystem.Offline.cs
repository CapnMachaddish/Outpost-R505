using System.Threading.Tasks;
using Content.Shared._WG.BankLedger;
using Content.Shared._WG.SideServer;
using Content.Shared.Preferences;
using Robust.Shared.Network;

namespace Content.Server._NF.Bank;

public sealed partial class BankSystem
{
    /// <summary>
    /// Changes the balance of a character whose player may be away. The balance is read after any payment being saved, so the
    /// profile given only names the character.
    /// </summary>
    /// <param name="saved">Given the new balance once it is saved.</param>
    /// <returns>False if there is no such character any more or the balance doesn't allow it. A save that fails is thrown.</returns>
    private async Task<bool> WgChangeOffline(NetUserId user, PlayerPreferences prefs, HumanoidCharacterProfile profile, int change, Action<int>? saved)
    {
        var label = WgLedgerLabel(); // The caller's, closed by the time the save returns.
        var slot = prefs.IndexOfCharacter(profile);
        if (slot == -1)
        {
            _log.Info($"{user} has no character {profile.Name} whose balance could change by {change}.");
            return false;
        }

        // Somebody on the other server gets money by mail, and none is taken from them.
        var away = _wgSide.Active && !_prefsManager.TryGetCachedPreferences(user, out _);
        if (away && !await _wgSide.Hold(user))
        {
            if (change <= 0 || !await WgMail(user, slot, profile.Name, change, label))
            {
                _log.Info($"The balance of {user}'s {profile.Name} could not change by {change}: another server holds the account.");
                return false;
            }

            _log.Info($"{change} was sent to {user}'s {profile.Name}, whose account another server holds.");
            // The balance isn't this server's to know. What was read of it stands in, with the change.
            saved?.Invoke((int) Math.Min(int.MaxValue, (long) profile.BankBalance + change));
            return true;
        }

        try
        {
            return await WgChangeHeld(user, slot, profile, change, saved, label);
        }
        finally
        {
            if (away)
                _ = _wgSide.Release(user);
        }
    }

    private async Task<bool> WgChangeHeld(NetUserId user, int slot, HumanoidCharacterProfile profile, int change, Action<int>? saved,
        (WGBankLedgerKind Kind, string Note)? label)
    {
        // Nothing is paid and all is free where money doesn't count.
        if (_wgSide.Purse == WGPurse.None)
            return true;

        var balance = 0;
        if (!await _prefsManager.EditProfile(user, slot, latest =>
            {
                // Another character may be in the slot by now. Signed contracts stay covered.
                var after = (long) latest.BankBalance + change;
                if (latest.Name != profile.Name || after > int.MaxValue || change < 0 && after < ViperHold(user, slot))
                    return null;

                balance = (int) after;
                return latest.WithBankBalance(balance);
            }, change))
        {
            _log.Info($"The balance of {user}'s {profile.Name} could not change by {change}.");
            return false;
        }

        WgLedger(user.UserId, slot, change, balance, label);
        saved?.Invoke(balance);
        _log.Info($"The balance of {user}'s {profile.Name} changed by {change}.");
        return true;
    }
}
