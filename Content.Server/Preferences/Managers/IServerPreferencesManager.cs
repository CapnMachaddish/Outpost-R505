using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using Content.Shared.Preferences;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server.Preferences.Managers
{
    public partial interface IServerPreferencesManager // WOLFGATE(VgContracts): declare payment methods in the contract module
    {
        void Init();

        Task LoadData(ICommonSession session, CancellationToken cancel);
        void FinishLoad(ICommonSession session);
        void OnClientDisconnected(ICommonSession session);

        bool TryGetCachedPreferences(NetUserId userId, [NotNullWhen(true)] out PlayerPreferences? playerPreferences);
        PlayerPreferences GetPreferences(NetUserId userId);
        PlayerPreferences? GetPreferencesOrNull(NetUserId? userId);
        IEnumerable<KeyValuePair<NetUserId, ICharacterProfile>> GetSelectedProfilesForPlayers(List<NetUserId> userIds);
        bool HavePreferencesLoaded(ICommonSession session);
        Task RefreshPreferencesAsync(ICommonSession session, CancellationToken cancel);
        void ResendPreferences(NetUserId userId); // WOLFGATE(Feedback): push a server-side change such as the bank balance to the client
        // WOLFGATE(BioAugments): settle chemical deposits and withdrawals after the character slot is saved
        Task<bool> TryChangeChemicalBalance(NetUserId user, int slot, HumanoidCharacterProfile expected,
            Content.Shared._WG.BioAugments.WGBankedChemical chemical, int delta);
        Task SetProfile(NetUserId userId, int slot, ICharacterProfile profile,
            bool authoritative = true); // Mono
    }
}
