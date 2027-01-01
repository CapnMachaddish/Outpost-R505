using Robust.Shared.Serialization;

namespace Content.Shared._WG.Feedback;

/// <summary>What a player is sending in.</summary>
[Serializable, NetSerializable]
public enum FeedbackKind : byte
{
    Bug,
    Suggestion,
    Survey,
}

/// <summary>What brought up the end of shift survey.</summary>
[Serializable, NetSerializable]
public enum FeedbackSurveyTrigger : byte
{
    None,
    Cryo,
    Leaving,
}

/// <summary>How bad the player says a bug is.</summary>
[Serializable, NetSerializable]
public enum FeedbackSeverity : byte
{
    Minor,
    Major,
    Blocking,
}

/// <summary>When the player says a bug happened.</summary>
[Serializable, NetSerializable]
public enum FeedbackWhen : byte
{
    Now,
    Minutes,
    Earlier,
}

/// <summary>Where staff have got to with a report.</summary>
[Serializable, NetSerializable]
public enum FeedbackStatus : byte
{
    Pending,
    Checked,
    Fixed,
    NonIssue,
    // For suggestions: whether it is going in.
    Accepted,
    Declined,
    // For shift surveys: staff have read it, or acted on it.
    Read,
    Resolved,
    // The player took it back.
    Withdrawn,
}

/// <summary>
/// One line of the client's log. Times are ages, from when the report is sent back, so that the client's clock doesn't
/// matter.
/// </summary>
[Serializable, NetSerializable]
public sealed class FeedbackLogLine
{
    public string Level = string.Empty;
    public string Sawmill = string.Empty;
    public string Message = string.Empty;

    /// <summary>How often the line came, its numbers aside.</summary>
    public int Repeats = 1;

    public TimeSpan FirstAge;
    public TimeSpan LastAge;
}

/// <summary>The client's warnings and errors in the report's window. Never trusted.</summary>
[Serializable, NetSerializable]
public sealed class FeedbackClientLogData
{
    /// <summary>Oldest first.</summary>
    public List<FeedbackLogLine> Lines = new();

    /// <summary>How long ago the window starts.</summary>
    public TimeSpan FromAge;

    /// <summary>How far back the client's log could answer.</summary>
    public TimeSpan CoveredAge;

    /// <summary>Lines the client left out for size.</summary>
    public int Dropped;
}

/// <summary>
/// Sent when the player opens the form, so that the server takes down where they are then. Sent again with the same id
/// when they come back to a form they hadn't sent, which keeps what was taken down the first time.
/// </summary>
[Serializable, NetSerializable]
public sealed class FeedbackOpenEvent : EntityEventArgs
{
    /// <summary>Made up by the client; <see cref="FeedbackSubmitEvent.Moment"/> names it.</summary>
    public Guid Moment;
}

/// <summary>A bug report or suggestion, sent by the client when the player presses Submit.</summary>
[Serializable, NetSerializable]
public sealed class FeedbackSubmitEvent : EntityEventArgs
{
    public FeedbackKind Kind;

    /// <summary>The <see cref="FeedbackOpenEvent"/> of the form this was written in, or empty.</summary>
    public Guid Moment;

    /// <summary>The same each time the client sends this report, so that it is stored once. Empty for none.</summary>
    public Guid Key;

    /// <summary>Bugs only.</summary>
    public FeedbackWhen When;

    /// <summary>One of <see cref="FeedbackRules.Categories"/>.</summary>
    public string Category = FeedbackRules.DefaultCategory;

    /// <summary>Bugs only.</summary>
    public FeedbackSeverity Severity;

    public string Title = string.Empty;
    public string Description = string.Empty;

    /// <summary>Bugs only: how to make it happen again.</summary>
    public string Steps = string.Empty;

    /// <summary>Bugs only: what the player expected instead.</summary>
    public string Expected = string.Empty;

    /// <summary>Surveys only: how much the player enjoyed the shift, 1 to <see cref="FeedbackRules.MaxRating"/>.</summary>
    public int Rating;

    /// <summary>Surveys only: what frustrated the player. The issues they hit go in <see cref="Description"/>.</summary>
    public string Frustrations = string.Empty;

    /// <summary>Surveys only: what offered the survey.</summary>
    public FeedbackSurveyTrigger Trigger;

    /// <summary>What the client knows about itself: build, window, frame rate, open windows. Never trusted.</summary>
    public Dictionary<string, string> ClientInfo = new();

    public FeedbackClientLogData ClientLog = new();

    /// <summary>A JPEG or PNG of the game as it was when the window opened, or null.</summary>
    public byte[]? Screenshot;
}

/// <summary>The server's answer to a <see cref="FeedbackSubmitEvent"/>.</summary>
[Serializable, NetSerializable]
public sealed class FeedbackResultEvent : EntityEventArgs
{
    /// <summary>The stored report's number, or 0 when it was refused.</summary>
    public int ReportId;

    /// <summary>Fluent id of why it was refused, or null.</summary>
    public string? Error;

    /// <summary>Seconds until the player may send again, for the cooldown refusal.</summary>
    public int RetrySeconds;
}

/// <summary>One of a player's own reports, as their list and the status notice show it.</summary>
[Serializable, NetSerializable]
public sealed class FeedbackEntry
{
    public int Id;
    public FeedbackKind Kind;
    public string Title = string.Empty;
    public DateTime CreatedAt;
    public FeedbackStatus Status;

    /// <summary>What staff wrote to the player about it, or null.</summary>
    public string? StaffMessage;
}

/// <summary>Asks the server for the player's own reports.</summary>
[Serializable, NetSerializable]
public sealed class FeedbackHistoryRequestEvent : EntityEventArgs;

/// <summary>
/// Takes back one of the player's own open reports. The server answers with a <see cref="FeedbackHistoryEvent"/>: their
/// list as it is after, or why it has none to send.
/// </summary>
[Serializable, NetSerializable]
public sealed class FeedbackWithdrawEvent : EntityEventArgs
{
    public int Id;

    /// <summary>Why, or empty.</summary>
    public string Reason = string.Empty;
}

/// <summary>The player's own reports, newest first.</summary>
[Serializable, NetSerializable]
public sealed class FeedbackHistoryEvent : EntityEventArgs
{
    public List<FeedbackEntry> Reports = new();

    /// <summary>
    /// Fluent id of what went wrong with a withdrawal, or null. <see cref="Reports"/> is empty then, and the list the
    /// player has stays.
    /// </summary>
    public string? Error;
}

/// <summary>Reports of the player's that staff have moved on since the player last looked.</summary>
[Serializable, NetSerializable]
public sealed class FeedbackNoticeEvent : EntityEventArgs
{
    public List<FeedbackEntry> Reports = new();
}

/// <summary>Sent when the player has closed the notice, so the server stops showing these.</summary>
[Serializable, NetSerializable]
public sealed class FeedbackNoticeSeenEvent : EntityEventArgs
{
    public List<int> Ids = new();
}

/// <summary>Offers the player the end of shift survey: sent by the server when they go into cryo.</summary>
[Serializable, NetSerializable]
public sealed class FeedbackSurveyPromptEvent : EntityEventArgs
{
    public FeedbackSurveyTrigger Trigger;
}
