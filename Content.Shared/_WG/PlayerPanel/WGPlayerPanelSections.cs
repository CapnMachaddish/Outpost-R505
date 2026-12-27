using Robust.Shared.Serialization;

namespace Content.Shared._WG.PlayerPanel;

/// <summary>A name and its value, as the panel's lists show them.</summary>
[Serializable, NetSerializable]
public sealed record WGPlayerPanelLine(LocId Name, string Value);

/// <summary>The header's status row, and what the Quick Actions depend on.</summary>
[Serializable, NetSerializable]
public sealed class WGPlayerPanelHeaderData : WGPlayerPanelData
{
    public string Job = string.Empty;
    public string Company = string.Empty;
    public WGPlayerPanelState State;
    public string Place = string.Empty;
    public bool Frozen;

    /// <summary>Milliseconds; null while the player is disconnected.</summary>
    public int? Ping;

    /// <summary>Whole minutes since they connected, and since their last input; null while disconnected.</summary>
    public int? ConnectedMinutes;
    public int? IdleMinutes;
}

/// <summary>Something staff should see first, with the tab that has more on it.</summary>
[Serializable, NetSerializable]
public sealed record WGPlayerPanelProblem(string Icon, string Text, string? Tab = null, bool Ticket = false);

[Serializable, NetSerializable]
public sealed class WGPlayerPanelOverviewData : WGPlayerPanelData
{
    public List<WGPlayerPanelProblem> Problems = new();
    public List<WGPlayerPanelLine> Account = new();
    public List<WGPlayerPanelLine> Character = new();
}

/// <summary>A note, a ban or a role ban.</summary>
[Serializable, NetSerializable]
public sealed record WGPlayerPanelRecordEntry(DateTime When, string Text, string By, bool Running);

/// <summary>What happened to a player this round.</summary>
[Serializable, NetSerializable]
public enum WGPlayerPanelMoment : byte
{
    Joined,
    Left,
    Spawned,
    Died,
    Revived,
    Ship,
    Staff,
}

[Serializable, NetSerializable]
public sealed record WGPlayerPanelTimelineEntry(TimeSpan Time, WGPlayerPanelMoment Kind, string Text);

/// <summary>Time played under one tracker.</summary>
[Serializable, NetSerializable]
public sealed record WGPlayerPanelPlaytime(string Name, TimeSpan Time);

[Serializable, NetSerializable]
public sealed record WGPlayerPanelLogEntry(DateTime When, string Text);

/// <summary>The Record tab. A list is null when the viewer's flags don't cover it.</summary>
[Serializable, NetSerializable]
public sealed class WGPlayerPanelRecordData : WGPlayerPanelData
{
    public List<WGPlayerPanelRecordEntry>? Notes;
    public List<WGPlayerPanelRecordEntry>? Bans;
    public List<WGPlayerPanelRecordEntry>? RoleBans;
    public int NotesTotal;
    public int BansTotal;
    public int RoleBansTotal;

    /// <summary>The whitelist for every role; null when the viewer may not see it.</summary>
    public bool? Whitelisted;

    /// <summary>How many single roles they are whitelisted for; null when the viewer may not see it.</summary>
    public int? JobWhitelists;

    public List<WGPlayerPanelPlaytime> Playtime = new();

    public string Handover = string.Empty;
    public string HandoverBy = string.Empty;
}

/// <summary>The This Round tab: what happened to the player, oldest first.</summary>
[Serializable, NetSerializable]
public sealed class WGPlayerPanelRoundData(List<WGPlayerPanelTimelineEntry> timeline) : WGPlayerPanelData
{
    public readonly List<WGPlayerPanelTimelineEntry> Timeline = timeline;
}

/// <summary>The player's latest log entries, newest first. Sent when the viewer asks for them.</summary>
[Serializable, NetSerializable]
public sealed class WGPlayerPanelLogsData(List<WGPlayerPanelLogEntry> logs) : WGPlayerPanelData
{
    public readonly List<WGPlayerPanelLogEntry> Logs = logs;
}

/// <summary>One of the verbs and smites staff may use on the player.</summary>
[Serializable, NetSerializable]
public sealed class WGPlayerPanelTool
{
    /// <summary>Names the tool to the server, and in the favorites.</summary>
    public string Key = string.Empty;
    public string Name = string.Empty;
    public string Group = string.Empty;
    public string Description = string.Empty;

    /// <summary>Hurts them or can't be undone, so it asks first.</summary>
    public bool Warns;
}

[Serializable, NetSerializable]
public sealed class WGPlayerPanelToolsData : WGPlayerPanelData
{
    public List<WGPlayerPanelTool> Tools = new();

    /// <summary>The viewer has no body or ghost, which the verbs act through.</summary>
    public bool NoBody;
}
