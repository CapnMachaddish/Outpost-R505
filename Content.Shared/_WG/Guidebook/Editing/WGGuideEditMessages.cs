using Robust.Shared.Serialization;

namespace Content.Shared._WG.Guidebook.Editing;

/// <summary>Asks for the player's edit status: sent when the guidebook opens.</summary>
[Serializable, NetSerializable]
public sealed class WGGuideEditStatusRequestEvent : EntityEventArgs;

/// <summary>Whether the player may suggest edits now, and for reviewers how many wait.</summary>
[Serializable, NetSerializable]
public sealed class WGGuideEditStatusEvent : EntityEventArgs
{
    public WGGuideEditBlock Block;

    /// <summary>Playtime minutes still needed, for <see cref="WGGuideEditBlock.Playtime"/>; 0 for staff.</summary>
    public int MinutesLeft;

    /// <summary>Suggestions left in the last 24 hours; -1 for staff, who skip the playtime floor and the daily limit.</summary>
    public int Remaining;

    /// <summary>Whether the player has agreed to contribute under the repository's license.</summary>
    public bool LicenseAgreed;

    /// <summary>Whether the player holds the guidebook review flag.</summary>
    public bool Reviewer;

    /// <summary>Pending and stale suggestions, for reviewers.</summary>
    public int Pending;

    /// <summary>
    /// For reviewers when the server can't read the shipped pages itself: the pages whose live or pending revisions
    /// need the client's hash of its shipped copy. Answered with <see cref="WGGuideReviewCheckEvent"/>.
    /// </summary>
    public List<string> CheckPages = new();
}

/// <summary>Asks for the player's own latest pending suggestion for a page, when they open the editor on it.</summary>
[Serializable, NetSerializable]
public sealed class WGGuideEditDraftRequestEvent : EntityEventArgs
{
    public string Page = string.Empty;
}

/// <summary>The player's own latest pending suggestion for a page; <see cref="RevisionId"/> 0 when there is none.</summary>
[Serializable, NetSerializable]
public sealed class WGGuideEditDraftEvent : EntityEventArgs
{
    public string Page = string.Empty;
    public int RevisionId;
    public string Text = string.Empty;
    public string Summary = string.Empty;
}

/// <summary>A suggested edit: the whole new page text, in the format of the entry's own page (guide Markdown for <c>.md</c>).</summary>
[Serializable, NetSerializable]
public sealed class WGGuideEditSubmitEvent : EntityEventArgs
{
    public string Page = string.Empty;
    public string Text = string.Empty;
    public string Summary = string.Empty;

    /// <summary>The client's content hash of its shipped copy of the page; used when the server can't read the page.</summary>
    public string ShippedHash = string.Empty;

    /// <summary>Set by the agreement dialog: the player has just agreed to the license.</summary>
    public bool Agreed;
}

/// <summary>The server's answer to a <see cref="WGGuideEditSubmitEvent"/>.</summary>
[Serializable, NetSerializable]
public sealed class WGGuideEditResultEvent : EntityEventArgs
{
    public string Page = string.Empty;

    /// <summary>The stored suggestion's number, or 0 when refused.</summary>
    public int RevisionId;

    /// <summary>Fluent id of why it was refused, or null.</summary>
    public string? Error;
}

/// <summary>Asks who has contributed to a page.</summary>
[Serializable, NetSerializable]
public sealed class WGGuideEditContributorsRequestEvent : EntityEventArgs
{
    public string Page = string.Empty;
}

/// <summary>The first contributors to a page, and how many more there are.</summary>
[Serializable, NetSerializable]
public sealed class WGGuideEditContributorsEvent : EntityEventArgs
{
    public string Page = string.Empty;
    public List<string> Names = new();
    public int Others;
}

/// <summary>
/// A page's served text changed. <see cref="TextHash"/> is the content hash of the new uploaded text, or null when the
/// upload was removed; the client drops the page once its <c>/Uploaded</c> copy matches.
/// </summary>
[Serializable, NetSerializable]
public sealed class WGGuideEditPageChangedEvent : EntityEventArgs
{
    public string Page = string.Empty;
    public string? TextHash;
}

/// <summary>Asks for the suggestions waiting for review. Reviewers only.</summary>
[Serializable, NetSerializable]
public sealed class WGGuideReviewListRequestEvent : EntityEventArgs;

/// <summary>One suggestion in the review list.</summary>
[Serializable, NetSerializable]
public sealed class WGGuideReviewEntry
{
    public int Id;
    public string Page = string.Empty;
    public string Author = string.Empty;
    public string Summary = string.Empty;
    public string Status = string.Empty;
    public DateTime Created;
}

/// <summary>The pending and stale suggestions, newest first.</summary>
[Serializable, NetSerializable]
public sealed class WGGuideReviewListEvent : EntityEventArgs
{
    public List<WGGuideReviewEntry> Entries = new();
}

/// <summary>Asks for one suggestion's text. Reviewers only.</summary>
[Serializable, NetSerializable]
public sealed class WGGuideReviewOpenRequestEvent : EntityEventArgs
{
    public int Id;

    /// <summary>The reviewer's content hash of the shipped page, used when the server can't read it.</summary>
    public string ShippedHash = string.Empty;
}

/// <summary>One suggestion with its text, for review.</summary>
[Serializable, NetSerializable]
public sealed class WGGuideReviewRevisionEvent : EntityEventArgs
{
    public int Id;
    public string Page = string.Empty;
    public string Author = string.Empty;
    public string Summary = string.Empty;
    public string Status = string.Empty;
    public string Text = string.Empty;
    public DateTime Created;

    /// <summary>The page changed since this was written.</summary>
    public bool Stale;
}

/// <summary>A reviewer's decision on one suggestion.</summary>
[Serializable, NetSerializable]
public sealed class WGGuideReviewDecideEvent : EntityEventArgs
{
    public int Id;
    public bool Approve;
    public string Note = string.Empty;
}

/// <summary>The server's answer to a <see cref="WGGuideReviewDecideEvent"/>.</summary>
[Serializable, NetSerializable]
public sealed class WGGuideReviewResultEvent : EntityEventArgs
{
    public int Id;
    public bool Approve;

    /// <summary>Fluent id of why it failed, or null.</summary>
    public string? Error;
}

/// <summary>How many suggestions wait for review, sent to reviewers when it changes.</summary>
[Serializable, NetSerializable]
public sealed class WGGuideReviewCountEvent : EntityEventArgs
{
    public int Pending;
}

/// <summary>A reviewer client's content hashes of its shipped pages, for the pages the server asked about.</summary>
[Serializable, NetSerializable]
public sealed class WGGuideReviewCheckEvent : EntityEventArgs
{
    public Dictionary<string, string> Hashes = new();
}
