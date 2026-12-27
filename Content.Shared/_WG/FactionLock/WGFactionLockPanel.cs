using Content.Shared.Administration;
using Content.Shared.Eui;
using Robust.Shared.Network;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.FactionLock;

/// <summary>Who may use the staff panel for faction locks, and its limits. The server checks; the window only greys by it.</summary>
public static class WGFactionLockPanel
{
    /// <summary>The flag to open the panel and look, as for factionlock_get.</summary>
    public const AdminFlags Look = AdminFlags.Moderator;

    /// <summary>The flag to set and clear locks, as for factionlock_set and factionlock_reset.</summary>
    public const AdminFlags Change = AdminFlags.Admin;

    /// <summary>The longest reason that is kept.</summary>
    public const int MaxReason = 200;

    /// <summary>How much of a name has to be typed before accounts that are offline are looked for.</summary>
    public const int MinSearch = 2;
}

/// <summary>Where a player is, which decides when a change to a lock counts.</summary>
[Serializable, NetSerializable]
public enum WGFactionLockPlace : byte
{
    Offline,
    Lobby,
    Round,
}

/// <summary>One of a player's characters.</summary>
/// <param name="ProfileId">Tells this character from a later one in the same slot.</param>
/// <param name="Job">The job they most want, or null without one.</param>
/// <param name="Faction">The faction the character is locked to, or null.</param>
[Serializable, NetSerializable]
public sealed record WGFactionLockCharacter(int Slot, int ProfileId, string Name, string Species, string? Job, string? Faction);

/// <summary>A change staff made to a lock of the player, as the admin log has it.</summary>
[Serializable, NetSerializable]
public sealed record WGFactionLockChange(DateTime When, string Text);

/// <summary>An account a search found.</summary>
[Serializable, NetSerializable]
public sealed record WGFactionLockAccount(NetUserId User, string Username);

/// <summary>What the panel shows: one player and their characters.</summary>
[Serializable, NetSerializable]
public sealed class WGFactionLockEuiState : EuiStateBase
{
    /// <summary>Null until a player is picked.</summary>
    public NetUserId? User;
    public string Username = string.Empty;
    public WGFactionLockPlace Place;

    /// <summary>The slot they play in the round, or have selected in the lobby.</summary>
    public int? ActiveSlot;

    /// <summary>By slot; null while they are being read.</summary>
    public List<WGFactionLockCharacter>? Characters;

    /// <summary>Newest first.</summary>
    public List<WGFactionLockChange> Changes = new();

    public bool CanChange;

    /// <summary>How the last action went.</summary>
    public string Result = string.Empty;
    public bool ResultError;
}

/// <summary>Window to server: show this player.</summary>
[Serializable, NetSerializable]
public sealed class WGFactionLockSelectMessage(NetUserId user) : EuiMessageBase
{
    public readonly NetUserId User = user;
}

/// <summary>Window to server: show the player with exactly this username or user id.</summary>
[Serializable, NetSerializable]
public sealed class WGFactionLockFindMessage(string name) : EuiMessageBase
{
    public readonly string Name = name;
}

/// <summary>Window to server: which accounts have this in their name?</summary>
[Serializable, NetSerializable]
public sealed class WGFactionLockSearchMessage(string text) : EuiMessageBase
{
    public readonly string Text = text;
}

/// <summary>Server to window: the accounts a search found, whether online or not.</summary>
[Serializable, NetSerializable]
public sealed class WGFactionLockFoundMessage(string text, List<WGFactionLockAccount> accounts) : EuiMessageBase
{
    public readonly string Text = text;
    public readonly List<WGFactionLockAccount> Accounts = accounts;
}

/// <summary>Window to server: lock a character to a faction, or clear its lock with null.</summary>
[Serializable, NetSerializable]
public sealed class WGFactionLockSetMessage(NetUserId user, int slot, int profileId, string? seen, string? faction, string reason) : EuiMessageBase
{
    public readonly NetUserId User = user;
    public readonly int Slot = slot;
    public readonly int ProfileId = profileId;

    /// <summary>The lock the window showed, so a change somebody else made meanwhile isn't overwritten unseen.</summary>
    public readonly string? Seen = seen;
    public readonly string? Faction = faction;
    public readonly string Reason = reason;
}

/// <summary>Window to server: clear the locks of all the player's characters.</summary>
[Serializable, NetSerializable]
public sealed class WGFactionLockClearAllMessage(NetUserId user, string reason) : EuiMessageBase
{
    public readonly NetUserId User = user;
    public readonly string Reason = reason;
}

/// <summary>Server to window: come to the front.</summary>
[Serializable, NetSerializable]
public sealed class WGFactionLockFrontMessage : EuiMessageBase;
