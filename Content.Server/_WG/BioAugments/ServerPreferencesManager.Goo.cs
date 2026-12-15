using System.Threading.Tasks;
using Content.Shared._WG.BioAugments;
using Content.Shared.Preferences;
using Robust.Shared.Network;

namespace Content.Server.Preferences.Managers;

public sealed partial class ServerPreferencesManager
{
    private readonly Dictionary<(NetUserId, int), TaskCompletionSource> _gooWrites = new();

    /// <summary>Publish a deposit only after the database accepts it, preserving concurrent profile edits.</summary>
    public async Task<bool> TryCreditGoo(NetUserId user, int slot, HumanoidCharacterProfile expected, int amount)
    {
        if (amount <= 0 || amount > WGBioOrder.BankCapacity - expected.BankedGoo
            || !_cachedPlayerPrefs.TryGetValue(user, out var data) || !data.PrefsLoaded
            || !ReferenceEquals(data.Prefs?.Characters.GetValueOrDefault(slot), expected)
            || !_playerManager.TryGetSessionById(user, out var session))
            return false;

        var done = new TaskCompletionSource();
        if (!_gooWrites.TryAdd((user, slot), done))
            return false;

        try
        {
            var total = expected.BankedGoo + amount;
            if (ShouldStorePrefs(session.Channel.AuthType))
                await _db.SaveCharacterSlotAsync(user, expected.WithBioAugments(expected.BioAugments, total), slot);

            // The profile may have changed while the write was in flight. Only merge the new balance.
            if (data.Prefs is { } prefs && prefs.Characters.GetValueOrDefault(slot) is HumanoidCharacterProfile latest
                && latest.BankedGoo == expected.BankedGoo)
            {
                var profiles = new Dictionary<int, ICharacterProfile>(prefs.Characters)
                {
                    [slot] = latest.WithBioAugments(latest.BioAugments, total),
                };
                data.Prefs = new PlayerPreferences(profiles, prefs.SelectedCharacterIndex, prefs.AdminOOCColor);
            }
            return true;
        }
        finally
        {
            _gooWrites.Remove((user, slot));
            done.SetResult();
        }
    }
}
