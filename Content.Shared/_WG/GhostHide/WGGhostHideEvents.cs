using Content.Shared.Eui;
using Robust.Shared.Configuration;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.GhostHide;

/// <summary>Cvars of the players a player hides from their own ghost.</summary>
[CVarDefs]
public sealed class WGGhostHideCVars
{
    /// <summary>Whether players can hide others and hides are in force. Off, those saved are kept and hide nobody.</summary>
    public static readonly CVarDef<bool> Enabled =
        CVarDef.Create("wg.ghost_hide.enabled", true, CVar.SERVERONLY);

    /// <summary>The most players one player can have hidden.</summary>
    public static readonly CVarDef<int> Limit =
        CVarDef.Create("wg.ghost_hide.limit", 20, CVar.SERVERONLY);
}

/// <summary>What became of a wish to hide somebody.</summary>
[Serializable, NetSerializable]
public enum WGGhostHideResult : byte
{
    Hidden,

    /// <summary>The feature is off, or the player's hides aren't loaded.</summary>
    Off,

    /// <summary>Only a ghost can hide somebody.</summary>
    NotGhost,

    /// <summary>No other player plays the target or played it this round.</summary>
    Nobody,
    Already,
    TooMany,
    Failed,
}

/// <summary>Everything the client has to leave out, which is nothing while the player is alive.</summary>
[Serializable, NetSerializable]
public sealed class WGGhostHiddenEvent(List<NetEntity> entities) : EntityEventArgs
{
    public List<NetEntity> Entities = entities;
}

/// <summary>The server has the client open the window about hiding a target, after its verb.</summary>
[Serializable, NetSerializable]
public sealed class WGGhostHideAskEvent(NetEntity target, string name) : EntityEventArgs
{
    public NetEntity Target = target;
    public string Name = name;
}

/// <summary>A player hides whoever plays a target.</summary>
[Serializable, NetSerializable]
public sealed class WGGhostHideRequestEvent(NetEntity target, string note) : EntityEventArgs
{
    /// <summary>The longest line for staff.</summary>
    public const int MaxNote = 300;

    public NetEntity Target = target;
    public string Note = note;
}

[Serializable, NetSerializable]
public sealed class WGGhostHideResultEvent(WGGhostHideResult result, string name, int limit) : EntityEventArgs
{
    public WGGhostHideResult Result = result;
    public string Name = name;
    public int Limit = limit;
}

/// <summary>A player asks staff to undo one of their hides.</summary>
[Serializable, NetSerializable]
public sealed class WGGhostHideUndoRequestEvent(int id) : EntityEventArgs
{
    public int Id = id;
}

/// <summary>A player asks whom they hid. Answered with <see cref="WGGhostHideListEvent"/>.</summary>
[Serializable, NetSerializable]
public sealed class WGGhostHideListRequestEvent : EntityEventArgs;

/// <summary>One of a player's own hides. It never has the hidden player's username in it.</summary>
[Serializable, NetSerializable]
public record struct WGGhostHideEntry(int Id, string Name, DateTime Created, bool Requested);

/// <summary>Whom a player hid, newest first.</summary>
[Serializable, NetSerializable]
public sealed class WGGhostHideListEvent(List<WGGhostHideEntry> hides) : EntityEventArgs
{
    public List<WGGhostHideEntry> Hides = hides;
}

/// <summary>One hide as staff see it.</summary>
/// <param name="Player">The account that hid somebody, and its character at the time.</param>
/// <param name="Hidden">The hidden account, and its character at the time.</param>
/// <param name="Requested">When the player asked for it to be undone, or null.</param>
[Serializable, NetSerializable]
public sealed record WGGhostHideRow(
    int Id,
    string Player,
    string PlayerCharacter,
    string Hidden,
    string HiddenCharacter,
    string Note,
    DateTime Created,
    DateTime? Requested);

[Serializable, NetSerializable]
public sealed class WGGhostHideEuiState : EuiStateBase
{
    public List<WGGhostHideRow> Rows = new();

    /// <summary>What the panel starts its search with.</summary>
    public string Search = string.Empty;

    public bool Loading;

    /// <summary>There are more hides than <see cref="Rows"/> has room for.</summary>
    public bool More;

    /// <summary>The viewer may undo hides, and not only read them.</summary>
    public bool CanUndo;

    /// <summary>What became of the last action, already in words, or null.</summary>
    public string? Status;
}

[Serializable, NetSerializable]
public sealed class WGGhostHideRefreshMessage : EuiMessageBase;

[Serializable, NetSerializable]
public sealed class WGGhostHideUndoMessage(List<int> ids) : EuiMessageBase
{
    public List<int> Ids = ids;
}
