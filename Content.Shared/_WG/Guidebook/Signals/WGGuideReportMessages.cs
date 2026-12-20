using Robust.Shared.Serialization;

namespace Content.Shared._WG.Guidebook.Signals;

/// <summary>Client to server: a report of a problem with a page, as the player read it.</summary>
[Serializable, NetSerializable]
public sealed class WGGuideReportSubmitEvent : EntityEventArgs
{
    public string Page = string.Empty;

    /// <summary>The page's hash, 16 hex digits.</summary>
    public string Hash = string.Empty;

    /// <summary>The slug of the section the report is about, or null for the whole page.</summary>
    public string? Heading;

    /// <summary>What is wrong, at most <see cref="WGGuideReportRules.MaxTextLength"/> characters.</summary>
    public string Text = string.Empty;
}

/// <summary>Server to client: the answer to a <see cref="WGGuideReportSubmitEvent"/>.</summary>
[Serializable, NetSerializable]
public sealed class WGGuideReportResultEvent : EntityEventArgs
{
    public string Page = string.Empty;

    /// <summary>The stored report's number, or 0 when it was refused.</summary>
    public int Id;

    /// <summary>Fluent id of why the report was refused, or null once it is stored.</summary>
    public string? Error;
}

/// <summary>Client to server: send me staff replies to my page reports that I have not dismissed.</summary>
[Serializable, NetSerializable]
public sealed class WGGuideReportRepliesRequestEvent : EntityEventArgs;

/// <summary>A staff reply to one of the player's page reports.</summary>
[Serializable, NetSerializable]
public sealed class WGGuideReportReply
{
    public int Id;

    /// <summary>The guide entry the report was about.</summary>
    public string Page = string.Empty;

    /// <summary>"resolved" or "dismissed".</summary>
    public string Status = string.Empty;

    public string Reply = string.Empty;
}

/// <summary>Server to client: the player's replies not yet dismissed, oldest first. Sent only when there is one.</summary>
[Serializable, NetSerializable]
public sealed class WGGuideReportRepliesEvent : EntityEventArgs
{
    public List<WGGuideReportReply> Replies = new();
}

/// <summary>Client to server: I have read and dismissed the replies on these reports.</summary>
[Serializable, NetSerializable]
public sealed class WGGuideReportRepliesSeenEvent : EntityEventArgs
{
    public List<int> Ids = new();
}
