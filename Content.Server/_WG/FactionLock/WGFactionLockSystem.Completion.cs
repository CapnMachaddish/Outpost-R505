using System.Linq;
using System.Threading.Tasks;
using Content.Shared._WG.FactionLock;
using Robust.Shared.Console;
using Robust.Shared.Network;

namespace Content.Server._WG.FactionLock;

/// <summary>What the factionlock commands offer while they are typed.</summary>
public sealed partial class WGFactionLockSystem
{
    /// <summary>Accounts that are offline and offered at once.</summary>
    private const int MaxOffline = 20;

    /// <summary>Everybody online by username with their character, then offline accounts with the typed text in their name.</summary>
    public async Task<CompletionResult> CompletePlayer(string typed)
    {
        var options = _players.Sessions
            .OrderBy(session => session.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(session => new CompletionOption(session.Name, _preferences.GetPreferencesOrNull(session.UserId)?.SelectedCharacter.Name))
            .ToList();
        try
        {
            var online = _players.Sessions.Select(session => session.UserId).ToHashSet();
            foreach (var account in await FindAccountsAsync(typed, MaxOffline))
            {
                if (!online.Contains(account.User))
                    options.Add(new CompletionOption(account.Username, Loc.GetString("wg-faction-lock-hint-offline")));
            }
        }
        catch (Exception e)
        {
            _log.Warning($"Couldn't look up accounts to complete a command: {e}");
        }
        return CompletionResult.FromHintOptions(options, Loc.GetString("wg-faction-lock-hint-player"));
    }

    /// <summary>The slots of the player named before, with each character's name and lock.</summary>
    public async Task<CompletionResult> CompleteSlot(string player)
    {
        var hint = Loc.GetString("wg-faction-lock-hint-slot");
        try
        {
            if (await KnownAccount(player) is not { } user)
                return CompletionResult.FromHint(Loc.GetString("wg-faction-lock-cmd-player-not-found", ("player", player)));

            var entries = await ReadLocksAsync(user);
            return CompletionResult.FromHintOptions(entries.Select(entry => new CompletionOption(entry.Slot.ToString(),
                entry.Faction == null
                    ? Loc.GetString("wg-faction-lock-hint-unlocked", ("name", entry.CharacterName))
                    : Loc.GetString("wg-faction-lock-hint-locked", ("name", entry.CharacterName),
                        ("faction", WGFactionLockPolicy.DisplayName(entry.Faction, _prototypes))))), hint);
        }
        catch (Exception e)
        {
            _log.Warning($"Couldn't read the characters of {player} to complete a command: {e}");
            return CompletionResult.FromHint(hint);
        }
    }

    /// <summary>Every faction a character can be locked to, by id with its name.</summary>
    public CompletionResult CompleteFaction() => CompletionResult.FromHintOptions(
        WGFactionLockPolicy.LockableFactions(_prototypes)
            .Select(faction => new CompletionOption(faction, WGFactionLockPolicy.DisplayName(faction, _prototypes))),
        Loc.GetString("wg-faction-lock-hint-faction"));

    /// <summary>An account by username or id from this server alone. The commands themselves also ask the auth server.</summary>
    private async Task<NetUserId?> KnownAccount(string player)
    {
        if (Guid.TryParse(player, out var id))
            return new NetUserId(id);
        if (_players.TryGetSessionByUsername(player, out var session))
            return session.UserId;
        return (await _db.GetPlayerRecordByUserName(player))?.UserId;
    }
}
