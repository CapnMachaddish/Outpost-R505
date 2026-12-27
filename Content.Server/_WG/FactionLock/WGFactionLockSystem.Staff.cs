using System.Linq;
using System.Threading.Tasks;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Shared._WG.FactionLock;
using Content.Shared.Database;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._WG.FactionLock;

/// <summary>How a change to a lock went.</summary>
public enum WGFactionLockOutcome : byte
{
    Done,

    /// <summary>The character has that lock already.</summary>
    Same,
    NoRights,
    NoCharacter,

    /// <summary>The character or its lock isn't what the staff member saw any more.</summary>
    Changed,
    NotLockable,
}

/// <summary>What staff do to locks, from the panel and the commands: checked, logged and shown to every open panel.</summary>
public sealed partial class WGFactionLockSystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IAdminManager _admins = default!;

    /// <summary>Changes to one player's locks that the panel lists.</summary>
    private const int MaxChanges = 10;

    /// <summary>This server run's changes by player. The admin log stores its entries some seconds later, and may be off.</summary>
    private readonly Dictionary<NetUserId, List<WGFactionLockChange>> _changes = new();

    public bool CanLook(ICommonSession staff) => _admins.HasAdminFlag(staff, WGFactionLockPanel.Look);

    public bool CanChange(ICommonSession staff) => _admins.HasAdminFlag(staff, WGFactionLockPanel.Change);

    /// <summary>A faction's name as staff read it.</summary>
    public string FactionName(string faction) => WGFactionLockPolicy.DisplayName(faction, _prototypes);

    /// <summary>
    /// Sets or clears a character's lock for a staff member, or for the server console with null, and logs it.
    /// </summary>
    /// <param name="seen">The profile id and lock the staff member was shown. Nothing is changed if they no longer fit.</param>
    /// <returns>The outcome, and the character with the lock it had before.</returns>
    public async Task<(WGFactionLockOutcome Outcome, WGStoredCharacterFaction? Before)> ChangeLockAsync(ICommonSession? staff,
        NetUserId user, string username, int slot, string? faction, string? reason = null, (int ProfileId, string? Faction)? seen = null)
    {
        var result = await ChangeOneAsync(staff, user, username, slot, faction, reason, seen);
        if (result.Outcome is WGFactionLockOutcome.Done or WGFactionLockOutcome.Changed or WGFactionLockOutcome.NoCharacter)
            ReloadPanels(user);
        return result;
    }

    /// <summary>Clears the locks of all a player's characters. How many were cleared; stops when the rights are lost.</summary>
    public async Task<(WGFactionLockOutcome Outcome, int Cleared)> ClearAllLocksAsync(ICommonSession? staff, NetUserId user, string username, string? reason = null)
    {
        var cleared = 0;
        try
        {
            foreach (var entry in await ReadLocksAsync(user))
            {
                if (entry.Faction == null)
                    continue;
                var (outcome, _) = await ChangeOneAsync(staff, user, username, entry.Slot, null, reason, null);
                if (outcome == WGFactionLockOutcome.NoRights)
                    return (outcome, cleared);
                if (outcome == WGFactionLockOutcome.Done)
                    cleared++;
            }
        }
        finally
        {
            ReloadPanels(user);
        }
        return (cleared > 0 ? WGFactionLockOutcome.Done : WGFactionLockOutcome.Same, cleared);
    }

    private async Task<(WGFactionLockOutcome Outcome, WGStoredCharacterFaction? Before)> ChangeOneAsync(ICommonSession? staff,
        NetUserId user, string username, int slot, string? faction, string? reason, (int ProfileId, string? Faction)? seen)
    {
        if (faction != null && !IsLockableFaction(faction))
            return (WGFactionLockOutcome.NotLockable, null);

        var result = await StoreLockAsync(user, slot, faction, entry =>
        {
            // Asked right before the write: rights can be taken away while earlier work and the database are waited for.
            if (staff != null && !CanChange(staff))
                return WGFactionLockOutcome.NoRights;
            if (seen is { } shown && (shown.ProfileId != entry.ProfileId || shown.Faction != entry.Faction))
                return WGFactionLockOutcome.Changed;
            return entry.Faction == faction ? WGFactionLockOutcome.Same : WGFactionLockOutcome.Done;
        });
        if (result is (WGFactionLockOutcome.Done, { } before))
            LogChange(staff, user, username, before, faction, reason);
        return result;
    }

    private void LogChange(ICommonSession? staff, NetUserId user, string username, WGStoredCharacterFaction before, string? faction, string? reason)
    {
        var what = $"{Tag(user)}, slot {before.Slot} ({before.CharacterName}), from {before.Faction ?? "none"} to {faction ?? "none"}";
        reason = CleanReason(reason);
        if (reason.Length > 0)
            what += $". Reason: {reason}";

        // A session is a player to the admin log, so the entry is found among theirs.
        if (staff == null)
            _adminLog.Add(LogType.WGFactionLock, LogImpact.Medium, $"Server changed the faction lock of {username}{what}");
        else if (_players.TryGetSessionById(user, out var target))
            _adminLog.Add(LogType.WGFactionLock, LogImpact.Medium, $"{staff:actor} changed the faction lock of {target:player}{what}");
        else
            _adminLog.Add(LogType.WGFactionLock, LogImpact.Medium, $"{staff:actor} changed the faction lock of {username}{what}");

        var changes = _changes.GetOrNew(user);
        changes.Insert(0, new WGFactionLockChange(DateTime.UtcNow, $"{staff?.Name ?? "Server"} changed the faction lock of {username}{what}"));
        if (changes.Count > MaxChanges)
            changes.RemoveAt(MaxChanges);
    }

    /// <summary>How a log entry names the account, so the entries about it are found even after a rename.</summary>
    private static string Tag(NetUserId user) => $" [{user.UserId}]";

    private static string CleanReason(string? reason)
    {
        reason = (reason ?? string.Empty).ReplaceLineEndings(" ").Trim();
        return reason.Length > WGFactionLockPanel.MaxReason ? reason[..WGFactionLockPanel.MaxReason] : reason;
    }

    /// <summary>The changes staff made to a player's locks, newest first, from the admin log and this server run.</summary>
    private async Task<List<WGFactionLockChange>> ReadChangesAsync(NetUserId user)
    {
        var stored = await _db.GetFactionLockLogsAsync(user.UserId, MaxChanges);
        var changes = _changes.GetValueOrDefault(user)?.ToList() ?? new List<WGFactionLockChange>();
        foreach (var (when, text) in stored)
        {
            if (!changes.Any(known => known.Text == text && (known.When - when).Duration() < TimeSpan.FromSeconds(5)))
                changes.Add(new WGFactionLockChange(when, text));
        }

        var tag = Tag(user);
        return changes.OrderByDescending(change => change.When)
            .Take(MaxChanges)
            .Select(change => change with { Text = change.Text.Replace(tag, string.Empty) })
            .ToList();
    }

    /// <summary>A player's characters with the locks that count: the server's own while they are online, else the stored ones.</summary>
    private async Task<List<WGStoredCharacterFaction>> ReadLocksAsync(NetUserId user)
    {
        var stored = await _db.GetCharacterFactionLocksAsync(user.UserId);
        return stored.Select(entry => WithCurrentLock(user, entry)).ToList();
    }

    private WGStoredCharacterFaction WithCurrentLock(NetUserId user, WGStoredCharacterFaction entry) =>
        _locks.TryGetValue(user, out var bySlot) ? entry with { Faction = bySlot.GetValueOrDefault(entry.Slot) } : entry;
}
