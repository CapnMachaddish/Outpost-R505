using Content.Shared.Administration;
using Content.Shared.Eui;
using Robust.Shared.Network;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.PlayerPanel;

/// <summary>Names the Player Panel's frame knows. A section's own ids stay in its module.</summary>
public static class WGPlayerPanelIds
{
    /// <summary>The flag that opens the panel. Every section and action needs it on top of its own.</summary>
    public const AdminFlags Base = AdminFlags.Admin;

    /// <summary>Sections with this tab stand in the Quick Actions column, on every tab.</summary>
    public const string Header = "Header";

    public const string Overview = "Overview";
    public const string Round = "Round";
    public const string Record = "Record";
    public const string Tools = "Tools";

    /// <summary>The longest handover note that is kept.</summary>
    public const int MaxHandover = 500;

    /// <summary>A handover note as the server keeps it, so the window can tell its own note when it comes back.</summary>
    public static string TrimHandover(string text)
    {
        text = text.Trim();
        return text.Length > MaxHandover ? text.Substring(0, MaxHandover) : text;
    }

    /// <summary>Whether a section is a tab of its own. The Quick Actions stand beside the tabs and are never one.</summary>
    public static bool IsTab(string id, string tab)
    {
        return id == tab && id != Header;
    }

    /// <summary>Whether someone holding <paramref name="held"/> has all of <paramref name="needs"/>, or all of <paramref name="instead"/> if there is such a second way.</summary>
    public static bool Allowed(AdminFlags held, AdminFlags needs, AdminFlags instead = AdminFlags.None)
    {
        return (held & needs) == needs || instead != AdminFlags.None && (held & instead) == instead;
    }
}

/// <summary>What a section or action needs to work on.</summary>
[Flags, Serializable, NetSerializable]
public enum WGPlayerPanelWorks : byte
{
    None = 0,

    /// <summary>A body in the round.</summary>
    Round = 1 << 0,

    /// <summary>A saved character, whether its player is online or not.</summary>
    Saved = 1 << 1,

    /// <summary>The account alone: works with either of the two, and with neither.</summary>
    Account = 1 << 2,
}

/// <summary>What a section shows. Each section has its own, sent when it is shown and when it changed.</summary>
[Serializable, NetSerializable]
public abstract class WGPlayerPanelData;

/// <summary>What an action takes from the window, if anything. Read it as untrusted input.</summary>
[Serializable, NetSerializable]
public abstract class WGPlayerPanelArgs;

/// <summary>An action's argument that is one text.</summary>
[Serializable, NetSerializable]
public sealed class WGPlayerPanelTextArgs(string text) : WGPlayerPanelArgs
{
    public readonly string Text = text;
}

/// <summary>An action as the window knows it: enough to name its button, warn and grey it.</summary>
[Serializable, NetSerializable]
public sealed class WGPlayerPanelActionInfo
{
    public string Id = string.Empty;
    public LocId Name;

    /// <summary>What happens and can't be undone; null when the action needs no second press.</summary>
    public LocId? Warning;

    public AdminFlags Needs;
    public AdminFlags Or;

    /// <summary>Why the action can't be used on what is open, whatever the viewer's flags; null when it can.</summary>
    public LocId? Blocked;
}

/// <summary>A section the viewer may see.</summary>
[Serializable, NetSerializable]
public sealed class WGPlayerPanelSectionInfo
{
    public string Id = string.Empty;

    /// <summary>The id of the section whose tab this one stands in; its own id for a section that is a tab.</summary>
    public string Tab = string.Empty;

    public LocId Name;
    public string Icon = string.Empty;

    /// <summary>Why the section can't show what is open; null when it can.</summary>
    public LocId? Blocked;

    public List<WGPlayerPanelActionInfo> Actions = new();
}

/// <summary>Whom the panel is open on, and what the viewer may see and do there.</summary>
[Serializable, NetSerializable]
public sealed class WGPlayerPanelView
{
    public NetUserId User;
    public string Username = string.Empty;

    /// <summary>The character's name, from the body or the saved character; empty with neither.</summary>
    public string Character = string.Empty;

    /// <summary>The slot of the saved character that is open; null while the panel is on the round.</summary>
    public int? Slot;

    /// <summary>The player's body in the round. Set while a saved character is open too.</summary>
    public NetEntity? Body;

    public bool Connected;
    public AdminFlags ViewerFlags;

    /// <summary>In the order the window shows them.</summary>
    public List<WGPlayerPanelSectionInfo> Sections = new();
}

/// <summary>Server to window: whom the panel is open on. Sections follow in messages of their own.</summary>
[Serializable, NetSerializable]
public sealed class WGPlayerPanelViewMessage(WGPlayerPanelView view) : EuiMessageBase
{
    public readonly WGPlayerPanelView View = view;
}

/// <summary>Server to window: come to the front, on this tab. An empty id leaves the tab that is open. The server sends the tab itself.</summary>
[Serializable, NetSerializable]
public sealed class WGPlayerPanelShowTabMessage(string tab, bool search = false) : EuiMessageBase
{
    public readonly string Tab = tab;

    /// <summary>Opened to look for somebody, so the search takes the keyboard.</summary>
    public readonly bool Search = search;
}

/// <summary>Server to window: a section's data for one player. A section that sends none still gets this message.</summary>
[Serializable, NetSerializable]
public sealed class WGPlayerPanelSectionMessage(NetUserId user, int? slot, string section, WGPlayerPanelData? data) : EuiMessageBase
{
    public readonly NetUserId User = user;
    public readonly int? Slot = slot;
    public readonly string Section = section;
    public readonly WGPlayerPanelData? Data = data;
}

/// <summary>Server to window: how the last action went.</summary>
[Serializable, NetSerializable]
public sealed class WGPlayerPanelResultMessage(bool done, string text) : EuiMessageBase
{
    public readonly bool Done = done;
    public readonly string Text = text;
}

/// <summary>Server to window: the player list, or only the rows that changed and the players who are gone from it.</summary>
[Serializable, NetSerializable]
public sealed class WGPlayerPanelRosterMessage(bool full, List<WGPlayerPanelRow> rows, List<NetUserId> gone) : EuiMessageBase
{
    public readonly bool Full = full;
    public readonly List<WGPlayerPanelRow> Rows = rows;
    public readonly List<NetUserId> Gone = gone;
}

/// <summary>Window to server: open another player, or one of their saved characters.</summary>
[Serializable, NetSerializable]
public sealed class WGPlayerPanelSelectMessage(NetUserId user, int? slot = null) : EuiMessageBase
{
    public readonly NetUserId User = user;
    public readonly int? Slot = slot;
}

/// <summary>Window to server: a tab was opened, or its Refresh was pressed.</summary>
[Serializable, NetSerializable]
public sealed class WGPlayerPanelTabMessage(string tab) : EuiMessageBase
{
    public readonly string Tab = tab;
}

/// <summary>Window to server: run a section's action on the player the window shows.</summary>
[Serializable, NetSerializable]
public sealed class WGPlayerPanelActionMessage(NetUserId user, int? slot, string section, string action, WGPlayerPanelArgs? args, bool confirmed)
    : EuiMessageBase
{
    public readonly NetUserId User = user;
    public readonly int? Slot = slot;
    public readonly string Section = section;
    public readonly string Action = action;
    public readonly WGPlayerPanelArgs? Args = args;

    /// <summary>The viewer read the warning and pressed again.</summary>
    public readonly bool Confirmed = confirmed;
}

/// <summary>How a player is doing, for the list and the header.</summary>
[Serializable, NetSerializable]
public enum WGPlayerPanelState : byte
{
    /// <summary>No body in the round.</summary>
    None,
    Ghost,
    Alive,
    Hurt,
    Critical,
    Dead,
}

/// <summary>What the list filters by and tags.</summary>
[Flags, Serializable, NetSerializable]
public enum WGPlayerPanelRowFlags : byte
{
    None = 0,
    New = 1 << 0,
    Antagonist = 1 << 1,
    Disconnected = 1 << 2,
    Ticket = 1 << 3,
    Handover = 1 << 4,
}

/// <summary>One player in the list. Compared by value, so only rows that changed are sent.</summary>
[Serializable, NetSerializable]
public sealed record WGPlayerPanelRow(
    NetUserId User,
    string Username,
    string Character,
    string Job,
    string Ship,
    string Company,
    Color? CompanyColor,
    WGPlayerPanelState State,
    WGPlayerPanelRowFlags Flags);
