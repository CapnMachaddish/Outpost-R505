using System.Threading.Tasks;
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
