using System.Linq;
using System.Threading.Tasks;
using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Server.Preferences.Managers;
using Content.Shared._WG.BankLedger;
using Content.Shared.Administration;
using Content.Shared.Database;
using Content.Shared.Preferences;
using Robust.Shared.Enums;
using Robust.Server.Player;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server._WG.BankLedger;

/// <summary>Staff access to any player's ledger and their company's full ledger, from the Player Panel (#1347).</summary>
public sealed partial class WGBankLedgerSystem
{
    [Dependency] private IAdminManager _admins = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IServerPreferencesManager _prefs = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IPlayerLocator _locator = default!;

    /// <summary>Company ledger rows staff see.</summary>
    public const int AdminCompanyRows = 500;

    private async void OnAdminRequest(WGBankLedgerAdminRequestEvent ev, EntitySessionEventArgs args)
    {
        var staff = args.SenderSession;
        if (!_admins.HasAdminFlag(staff, AdminFlags.Admin))
            return;

        WGBankLedgerAdminEvent? view;
        try
        {
            view = await AdminView(ev.Player, ev.Slot);
        }
        catch (Exception e)
        {
            Log.Error($"Failed to read the bank ledger of {ev.Player} for {staff.Name}: {e}");
            view = null;
        }

        // Rechecked: staff rights can be taken away while the database answers.
        if (staff.Status == SessionStatus.Disconnected || !_admins.HasAdminFlag(staff, AdminFlags.Admin))
            return;

        if (view == null)
        {
            RaiseNetworkEvent(new WGBankLedgerAdminEvent { Player = ev.Player, Requested = ev.Slot, Failed = true }, staff.Channel);
            return;
        }

        view.Requested = ev.Slot;
        _adminLog.Add(LogType.AdminCommands, LogImpact.Low,
            $"{staff.Name} viewed the bank ledger of {view.PlayerName}, slot {view.Slot}");
        RaiseNetworkEvent(view, staff.Channel);
    }

    /// <summary>
    /// A player's ledger as staff see it: every stored row of the chosen character (else the one they play or have
    /// selected), and their company as its owner would see it. Null when the player has no saved characters.
    /// </summary>
    public async Task<WGBankLedgerAdminEvent?> AdminView(NetUserId player, int? slot, int personalRows = Kept)
    {
        _players.TryGetSessionById(player, out var session);
        var prefs = _prefs.GetPreferencesOrNull(player) ?? await _db.GetPlayerPreferencesAsync(player, default);
        if (prefs == null || prefs.Characters.Count == 0)
            return null;

        var chosen = slot is { } wanted && prefs.Characters.ContainsKey(wanted) ? wanted
            : session != null && _companies.PlayedSlot(session) is { } played ? played
            : prefs.SelectedCharacterIndex;

        var personal = await ReadAsync((player.UserId, chosen), personalRows);
        var profileIds = await _db.GetProfileIdsAsync(player.UserId);
        var company = profileIds.TryGetValue(chosen, out var profileId)
            ? await _companies.AdminCompany(profileId, AdminCompanyRows)
            : null;

        return new WGBankLedgerAdminEvent
        {
            Player = player,
            PlayerName = session?.Name ?? (await _locator.LookupIdAsync(player))?.Username ?? player.ToString(),
            Characters = prefs.Characters.OrderBy(c => c.Key).Select(c => new WGBankLedgerCharacter(c.Key, c.Value.Name)).ToList(),
            Slot = chosen,
            Balance = prefs.Characters.TryGetValue(chosen, out var profile) && profile is HumanoidCharacterProfile humanoid
                ? humanoid.BankBalance
                : 0,
            Personal = personal,
            Company = company,
        };
    }
}
