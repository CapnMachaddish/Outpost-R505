using System.Threading.Tasks;
using Content.Shared.Preferences;
using Robust.Shared.Network;

namespace Content.Server.Preferences.Managers;

public partial interface IServerPreferencesManager
{
    /// <summary>
    /// Saves a profile whose bank balance changed. If the save fails, the change is taken back out of the profile, so
    /// trying again doesn't apply it twice, and the failure is thrown.
    /// </summary>
    Task SaveBankChange(NetUserId user, int slot, HumanoidCharacterProfile profile, int change);
}

public sealed partial class ServerPreferencesManager
{
    /// <inheritdoc/>
    public async Task SaveBankChange(NetUserId user, int slot, HumanoidCharacterProfile profile, int change)
    {
        _cachedPlayerPrefs.TryGetValue(user, out var data);
        var before = data?.Prefs;
        var reloads = data?.WgReloads;
        var save = SetProfile(user, slot, profile);
        var applied = data?.Prefs;
        try
        {
            await save;
        }
        // A save can also fail before it reaches the cache, which leaves nothing to take back.
        catch when (data != null && !ReferenceEquals(applied, before))
        {
            if (data.WgReloads == reloads && ReferenceEquals(_cachedPlayerPrefs.GetValueOrDefault(user), data))
                await UndoBankChange(user, slot, data, applied?.Characters.GetValueOrDefault(slot), change);
            throw;
        }
    }

    /// <summary>Takes a failed balance change back out of a slot, keeping every change made since.</summary>
    private async Task UndoBankChange(NetUserId user, int slot, PlayerPrefData data, ICharacterProfile? applied, int change)
    {
        if (data.Prefs is not { } prefs || prefs.Characters.GetValueOrDefault(slot) is not HumanoidCharacterProfile profile)
            return;

        var profiles = new Dictionary<int, ICharacterProfile>(prefs.Characters)
        {
            [slot] = profile.WithBankBalance(Math.Max(0, profile.BankBalance - change)),
        };
        data.Prefs = new PlayerPreferences(profiles, prefs.SelectedCharacterIndex, prefs.AdminOOCColor);
        if (ReferenceEquals(profile, applied))
            return;

        // An edit made since took the failed balance to the database with it: save the corrected profile after it.
        try
        {
            await WaitForViperPayment(user);
            while (_chemicalWrites.TryGetValue((user, slot), out var transfer))
                await transfer.Task;

            if (data.Prefs?.Characters.GetValueOrDefault(slot) is { } latest)
                await _db.SaveCharacterSlotAsync(user, latest, slot);
        }
        catch (Exception e)
        {
            _sawmill.Error($"Could not save the corrected bank balance of user {user} in slot {slot}: {e}");
        }
    }
}
