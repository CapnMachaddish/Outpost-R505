using Robust.Shared.Serialization;

namespace Content.Shared._WG.Guidebook.Signals;

/// <summary>One finished look at a page: which page and how long it stayed open.</summary>
[Serializable, NetSerializable]
public sealed class WGGuideView
{
    public string Page = string.Empty;
    public int Seconds;
}

/// <summary>
/// What the client measured since its last batch: finished views and searches that found nothing. Sent about once a
/// minute while the guidebook is open, and when it closes.
/// </summary>
[Serializable, NetSerializable]
public sealed class WGGuideSignalsBatchEvent : EntityEventArgs
{
    /// <summary>At most <see cref="WGGuideSignalRules.MaxViewsPerBatch"/>.</summary>
    public List<WGGuideView> Views = new();

    /// <summary>Lower-cased search terms, at most <see cref="WGGuideSignalRules.MaxTermsPerBatch"/>.</summary>
    public List<string> Misses = new();
}

/// <summary>Asks the server for the player's vote on a page.</summary>
[Serializable, NetSerializable]
public sealed class WGGuideVoteRequestEvent : EntityEventArgs
{
    public string Page = string.Empty;
}

/// <summary>The player votes on a page as it reads now.</summary>
[Serializable, NetSerializable]
public sealed class WGGuideVoteSubmitEvent : EntityEventArgs
{
    public string Page = string.Empty;

    /// <summary>The page's hash, 16 hex digits.</summary>
    public string Hash = string.Empty;

    public bool Helpful;

    /// <summary>One of <see cref="WGGuideSignalRules.Reasons"/> for an unhelpful vote, else null.</summary>
    public string? Reason;
}

/// <summary>The player's stored vote on a page, sent in answer to a request or a vote.</summary>
[Serializable, NetSerializable]
public sealed class WGGuideVoteStateEvent : EntityEventArgs
{
    public string Page = string.Empty;

    /// <summary>The hash of the text voted on, or null when the player has no vote there.</summary>
    public string? Hash;

    public bool Helpful;
    public string? Reason;

    /// <summary>Fluent id of why a vote was refused, or null.</summary>
    public string? Error;
}
