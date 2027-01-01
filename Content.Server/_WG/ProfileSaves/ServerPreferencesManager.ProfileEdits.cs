using System.Threading.Tasks;
using Content.Server._NF.Bank;
using Content.Shared.Preferences;
using Robust.Shared.Network;

namespace Content.Server.Preferences.Managers;

public partial interface IServerPreferencesManager
{
    /// <summary>
    /// Changes one of a player's characters, online or not. A pending contract payment is waited for first, so the profile
    /// <paramref name="edit"/> gets has its balance. A save that fails is thrown.
    /// </summary>
    /// <param name="edit">Called once. Returns the changed profile, or null to leave it alone.</param>
    /// <param name="bankChange">What it adds to the balance, taken back out if the save fails.</param>
    /// <returns>Whether it was changed. A character whose account another server holds is not.</returns>
    Task<bool> EditProfile(NetUserId user, int slot, Func<HumanoidCharacterProfile, HumanoidCharacterProfile?> edit, int bankChange = 0);
}

public sealed partial class ServerPreferencesManager
{
    /// <inheritdoc/>
    public async Task<bool> EditProfile(NetUserId user,
        int slot,
        Func<HumanoidCharacterProfile, HumanoidCharacterProfile?> edit,
        int bankChange = 0)
    {
        if (!_wgSide.Active)
            return await EditHeldProfile(user, slot, edit, bankChange);

        // From the read to the save, so the other server can't change the character in between.
        if (!await _wgSide.Hold(user))
        {
            _sawmill.Info($"A character of {user} was not changed: another server holds the account.");
            return false;
        }

        try
        {
            return await EditHeldProfile(user, slot, edit, bankChange);
        }
        finally
        {
            _ = _wgSide.Release(user);
        }
    }

    private async Task<bool> EditHeldProfile(NetUserId user,
        int slot,
        Func<HumanoidCharacterProfile, HumanoidCharacterProfile?> edit,
        int bankChange)
    {
        while (true)
        {
            await WaitForViperPayment(user);
            if (_cachedPlayerPrefs.TryGetValue(user, out var data))
            {
                // Joining: what is being loaded may not have the change, and is what counts from here on.
                if (!data.PrefsLoaded || data.Prefs is not { } prefs)
                {
                    await Task.Delay(50);
                    continue;
                }

                if (prefs.Characters.GetValueOrDefault(slot) is not HumanoidCharacterProfile profile || edit(profile) is not { } changed)
                    return false;

                // With no payment pending, this updates the cached profile before it first waits.
                await (bankChange == 0 ? SetProfile(user, slot, changed) : SaveBankChange(user, slot, changed, bankChange));
                return true;
            }

            if (!_chemicalWrites.TryGetValue((user, slot), out var other))
                break;

            await other.Task;
        }

        // One change at a time to a stored profile. A player who joins loads it after the change, as with a chemical transfer.
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _chemicalWrites.Add((user, slot), done);
        try
        {
            var bank = _entityManager.System<BankSystem>();
            PlayerPreferences? stored;
            int payments;
            do
            {
                // A payment made during the read may not be in it.
                await WaitForViperPayment(user);
                payments = bank.ViperPaymentsStarted;
                // Nor may a save asked for before the player left.
                await _db.WaitForProfileSaves(user);
                stored = await _db.GetPlayerPreferencesAsync(user, default);
            } while (payments != bank.ViperPaymentsStarted);

            if (stored?.Characters.GetValueOrDefault(slot) is not HumanoidCharacterProfile offline || edit(offline) is not { } saved)
                return false;

            await _db.SaveCharacterSlotAsync(user, saved, slot);
            return true;
        }
        finally
        {
            _chemicalWrites.Remove((user, slot));
            done.SetResult();
        }
    }
}
