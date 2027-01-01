using Content.Server.Preferences.Managers;
using Robust.Shared.Network;

namespace Content.Server._NF.GameRule;

/// <summary>
/// A crew ship is paid for in the lobby, before the payer's starting balance is noted. The share is added back to that
/// balance so the round-end summary shows it as spent. Only the summary's figure changes; no money moves.
/// </summary>
public sealed partial class NFAdventureRuleSystem
{
    [Dependency] private IServerPreferencesManager _wgPrefs = default!;

    /// <summary>Shares paid by characters who haven't spawned since, by player and character slot.</summary>
    private readonly Dictionary<(NetUserId User, int Slot), int> _wgCrewPaid = new();

    /// <summary>Notes what a player's character paid for a crew ship, once the purchase can no longer be refunded.</summary>
    public void WgNoteCrewPayment(NetUserId user, int slot, int amount)
    {
        _wgCrewPaid[(user, slot)] = _wgCrewPaid.GetValueOrDefault((user, slot)) + amount;

        // The leader is aboard by now; the others get theirs as they spawn.
        if (_player.TryGetSessionById(user, out var session) && session.AttachedEntity is { } body
            && _players.TryGetValue(body, out var info) && info.UserId == user)
            WgCountCrewPayment(info);
    }

    /// <summary>Counts the outstanding share of the character a player has just spawned as against that body, once.</summary>
    private void WgCountCrewPayment(PlayerRoundBankInformation info)
    {
        if (_wgPrefs.GetPreferencesOrNull(info.UserId) is { } prefs
            && _wgCrewPaid.Remove((info.UserId, prefs.SelectedCharacterIndex), out var paid))
            info.StartBalance = (int) Math.Min((long) info.StartBalance + paid, int.MaxValue);
    }
}
