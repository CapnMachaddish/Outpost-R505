using System.Threading.Tasks;
using Content.Server._NF.Bank;
using Content.Server.Database;
using Content.Shared.Preferences;
using Robust.Shared.Network;

namespace Content.Server.Preferences.Managers;

public partial interface IServerPreferencesManager
{
    /// <summary>Mirror a committed transfer without saving the profile a second time.</summary>
    void ApplyViperBalance(WGVgPayment payment);
}

public sealed partial class ServerPreferencesManager
{
    private async Task WaitForViperPayment(NetUserId user)
    {
        while (_entityManager.System<BankSystem>().PendingViperPayment(user) is { } pending)
            await pending;
    }

    /// <summary>Mirror a committed transfer without selecting a different profile or saving it twice.</summary>
    public void ApplyViperBalance(WGVgPayment payment)
    {
        if (!_cachedPlayerPrefs.TryGetValue(payment.User, out var data) || data.Prefs is not { } prefs
            || prefs.Characters.GetValueOrDefault(payment.Slot) is not HumanoidCharacterProfile profile)
            return;

        var profiles = new Dictionary<int, ICharacterProfile>(prefs.Characters)
        {
            [payment.Slot] = profile.WithBankBalance(payment.Balance),
        };
        data.Prefs = new PlayerPreferences(profiles, prefs.SelectedCharacterIndex, prefs.AdminOOCColor);
    }
}
