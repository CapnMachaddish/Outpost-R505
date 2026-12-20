using Robust.Shared.Serialization;

namespace Content.Shared._WG.MentorHelp;

/// <summary>Limits of the History tab that both sides know.</summary>
public static class MentorHelpHistoryLimits
{
    /// <summary>Tickets in one page of results.</summary>
    public const int PageSize = 50;

    /// <summary>Shortest search that is also looked for in the text of the messages.</summary>
    public const int MinTextSearch = 3;

    /// <summary>Longest search the server takes.</summary>
    public const int MaxSearchLength = 64;
}

/// <summary>A stored ticket as one row of the History tab, named as the reader may see it.</summary>
[Serializable, NetSerializable]
public sealed class MentorHelpHistoryRow
{
    /// <summary>The ticket's stored number, as the staff Mentors tab shows it.</summary>
    public int Id;

    public DateTime OpenedAt;

    /// <summary>The asker's character name, or the spoiler-safe stand-in.</summary>
    public string Asker = string.Empty;

    /// <summary>The asker's username: sent to staff only.</summary>
    public string? AskerUsername;

    /// <summary>Who held it last, as the reader may name them; null when nobody did.</summary>
    public string? Mentor;

    /// <summary>Null while it is still open.</summary>
    public MentorCloseReason? CloseReason;

    public bool Closed;

    /// <summary>1 for helpful, -1 for not, null when not rated.</summary>
    public int? Rating;

    public string? Topic;
    public bool Secret;

    /// <summary>The reader asked it.</summary>
    public bool Mine;
}

/// <summary>Client to server: a page of the History tab. Mentors and Staff only.</summary>
[Serializable, NetSerializable]
public sealed class WGMentorHelpHistoryRequest : EntityEventArgs
{
    /// <summary>A ticket number, a name or words from the messages; empty for the latest.</summary>
    public string Search = string.Empty;

    /// <summary>Only tickets numbered below this, for the next page; 0 for the first.</summary>
    public int Before;
}

/// <summary>Server to client: a page of the History tab, newest first.</summary>
[Serializable, NetSerializable]
public sealed class WGMentorHelpHistoryEvent : EntityEventArgs
{
    public string Search = string.Empty;
    public int Before;
    public List<MentorHelpHistoryRow> Rows = new();

    /// <summary>Whether another page follows.</summary>
    public bool More;
}

/// <summary>Client to server: one stored ticket's conversation.</summary>
[Serializable, NetSerializable]
public sealed class WGMentorHelpHistoryTranscriptRequest : EntityEventArgs
{
    public int Id;
}

/// <summary>Server to client: one stored ticket's conversation, named as the reader may see it.</summary>
[Serializable, NetSerializable]
public sealed class WGMentorHelpHistoryTranscriptEvent : EntityEventArgs
{
    public int Id;
    public List<MentorHelpLine> Lines = new();
}
