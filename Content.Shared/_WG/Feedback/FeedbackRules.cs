namespace Content.Shared._WG.Feedback;

/// <summary>The limits a report is held to, checked by the window before sending and by the server on arrival.</summary>
public static class FeedbackRules
{
    public const int MinTitle = 5;
    public const int MaxTitle = 100;
    public const int MinDescription = 15;
    public const int MaxText = 4000;

    /// <summary>Most bytes of screenshot the server keeps; a larger one is dropped and the report kept.</summary>
    public const int MaxScreenshotBytes = 768 * 1024;

    /// <summary>The longest side of a screenshot the client sends.</summary>
    public const int MaxScreenshotSide = 1600;

    public const int MaxClientInfoEntries = 64;
    public const int MaxClientInfoKey = 48;
    public const int MaxClientInfoValue = 512;

    /// <summary>Longest line of a log that is kept, on the client and on the server.</summary>
    public const int MaxLogLine = 4000;
    public const int MaxLogSawmill = 100;

    /// <summary>Most lines of its log a client sends, and most of their size in characters.</summary>
    public const int MaxClientLogLines = 400;
    public const int MaxClientLogSize = 96 * 1024;

    /// <summary>What a line of a log costs on top of its text.</summary>
    public const int LogLineOverhead = 180;

    /// <summary>How long what the server took down when the form was opened is held.</summary>
    public static readonly TimeSpan MomentHold = TimeSpan.FromMinutes(15);

    /// <summary>How much further back a report's logs go when the player says it happened a few minutes ago.</summary>
    public const int MinutesAgo = 10;

    /// <summary>Longest message staff can attach to a status.</summary>
    public const int MaxStaffMessage = 1000;

    /// <summary>Longest reason a player can give for withdrawing a report.</summary>
    public const int MaxWithdrawReason = 300;

    /// <summary>Most of a player's own reports their list shows.</summary>
    public const int MaxHistory = 50;

    public const string DefaultCategory = "other";

    /// <summary>The top of the survey's enjoyment scale.</summary>
    public const int MaxRating = 5;

    /// <summary>The kinds as the database and the panel write them, in <see cref="FeedbackKind"/> order.</summary>
    public static readonly string[] Kinds = { "bug", "suggestion", "survey" };

    /// <summary>The statuses as the database and the panel write them, in <see cref="FeedbackStatus"/> order.</summary>
    public static readonly string[] Statuses = { "pending", "checked", "fixed", "non_issue", "accepted", "declined", "read", "resolved", "withdrawn" };

    /// <summary>The areas a report can be filed under. Each has a wg-feedback-category-* string.</summary>
    public static readonly string[] Categories =
    {
        "gameplay",
        "ships",
        "combat",
        "medical",
        "interface",
        "map",
        "visual",
        "audio",
        "performance",
        DefaultCategory,
    };

    /// <summary>The kind as the database holds it.</summary>
    public static string KindId(FeedbackKind kind)
    {
        return Kinds[(int) kind];
    }

    /// <summary>Reads a stored kind; a word this build doesn't know reads as a suggestion.</summary>
    public static FeedbackKind ParseKind(string? id)
    {
        var index = Array.IndexOf(Kinds, id);
        return index < 0 ? FeedbackKind.Suggestion : (FeedbackKind) index;
    }

    /// <summary>The status as the database holds it.</summary>
    public static string StatusId(FeedbackStatus status)
    {
        return Statuses[(int) status];
    }

    /// <summary>Whether a player can still withdraw a report: a bug or suggestion staff haven't answered for good.</summary>
    public static bool CanWithdraw(FeedbackKind kind, FeedbackStatus status)
    {
        return kind != FeedbackKind.Survey && status is (FeedbackStatus.Pending or FeedbackStatus.Checked);
    }

    /// <summary>Reads a stored status. False for a word this build doesn't know.</summary>
    public static bool TryParseStatus(string? id, out FeedbackStatus status)
    {
        var index = Array.IndexOf(Statuses, id);
        status = index < 0 ? FeedbackStatus.Pending : (FeedbackStatus) index;
        return index >= 0;
    }

    /// <summary>
    /// How many minutes before the form was opened a report's logs start, from the wg.feedback.log_minutes setting. For
    /// "earlier" that is the least; they go back as far as the logs do.
    /// </summary>
    public static int WindowMinutes(FeedbackWhen when, int setting)
    {
        return Math.Clamp(setting, 1, 60) + (when == FeedbackWhen.Now ? 0 : MinutesAgo);
    }

    /// <summary>The Fluent id of what is wrong with the report's text, or null when it may be sent.</summary>
    public static string? Validate(FeedbackSubmitEvent report)
    {
        // The client builds this event, so any field may arrive null.
        if (report.Category == null || report.Title == null || report.Description == null || report.Steps == null
            || report.Expected == null || report.Frustrations == null || report.ClientInfo == null || report.ClientLog?.Lines == null)
        {
            return "wg-feedback-error-invalid";
        }

        if (!Enum.IsDefined(report.Kind) || !Enum.IsDefined(report.Severity) || !Enum.IsDefined(report.When)
            || Array.IndexOf(Categories, report.Category) < 0)
            return "wg-feedback-error-invalid";

        // A survey has no title; the rating is the one answer it needs.
        if (report.Kind == FeedbackKind.Survey)
        {
            if (report.Rating < 1 || report.Rating > MaxRating || !Enum.IsDefined(report.Trigger))
                return "wg-feedback-error-rating";
            if (report.Description.Length > MaxText || report.Frustrations.Length > MaxText)
                return "wg-feedback-error-text-long";
            return null;
        }

        var title = report.Title.Trim().Length;
        if (title < MinTitle)
            return "wg-feedback-error-title-short";
        if (title > MaxTitle)
            return "wg-feedback-error-title-long";

        if (report.Description.Trim().Length < MinDescription)
            return "wg-feedback-error-description-short";
        if (report.Description.Length > MaxText || report.Steps.Length > MaxText || report.Expected.Length > MaxText)
            return "wg-feedback-error-text-long";

        return null;
    }
}
