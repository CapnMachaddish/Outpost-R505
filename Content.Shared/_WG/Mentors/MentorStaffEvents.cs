using Robust.Shared.Network;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.Mentors;

/// <summary>A part of the staff Mentors tab.</summary>
public enum MentorStaffView : byte
{
    Roster,
    Applications,
    Tickets,

    /// <summary>One roster row's history, for <see cref="WGMentorStaffRequestEvent.User"/>.</summary>
    History,
}

/// <summary>Client to server: send a part of the Mentors tab. Tickets are filtered by the search text.</summary>
[Serializable, NetSerializable]
public sealed class WGMentorStaffRequestEvent : EntityEventArgs
{
    public MentorStaffView View;
    public string Search = "";
    public NetUserId? User;
}

/// <summary>Limits on a review, checked by the server and shown by the client.</summary>
public static class MentorReviewRules
{
    public const int MaxReasonLength = 500;

    /// <summary>The longest wait staff may set after a denial. Senior Mentors may set up to the server's default.</summary>
    public const int MaxReapplyDays = 365;
}

/// <summary>A roster row as staff see it.</summary>
[Serializable, NetSerializable]
public sealed class MentorRosterRow
{
    public NetUserId User;
    public string Name = "";
    public MentorTier Tier;

    /// <summary>The stored state: active, inactive, suspended, revoked or resigned.</summary>
    public string State = "";

    public bool Connected;
    public bool OnDuty;
    public DateTime GrantedAt;
    public DateTime LastActiveAt;
    public int Resolved;
    public int Rated;
    public int Helpful;
    public string Notes = "";
}

/// <summary>One entry of a roster row's history. <see cref="What"/> is a stored code the client puts into words.</summary>
[Serializable, NetSerializable]
public sealed class MentorHistoryLine
{
    public DateTime At;

    /// <summary>Who made the change: a username, the panel user's name, or empty for the server.</summary>
    public string By = "";

    public string What = "";
    public string? Why;
}

/// <summary>Server to one client: one roster row's history, newest last.</summary>
[Serializable, NetSerializable]
public sealed class WGMentorStaffHistoryEvent : EntityEventArgs
{
    public NetUserId User;
    public List<MentorHistoryLine> Lines = new();
}

/// <summary>Something in an applicant's record that kept the application from going through at once.</summary>
public enum MentorConcern : byte
{
    MinorNotes,

    /// <summary>Secret notes, of any severity: never told to the player.</summary>
    SecretNotes,

    /// <summary>A ban inside the window that was pardoned.</summary>
    PardonedBans,

    RevokedBefore,
    ResignedWhileSuspended,
}

/// <summary>A concern and how many there are of it, where a count means something.</summary>
[Serializable, NetSerializable]
public sealed class MentorConcernLine
{
    public MentorConcern Kind;
    public int Count;
}

/// <summary>A pending application as reviewers see it.</summary>
[Serializable, NetSerializable]
public sealed class MentorApplicationRow
{
    public int Id;
    public NetUserId User;
    public string Name = "";
    public DateTime CreatedAt;
    public int Hours;

    /// <summary>The answers, in the form's order, by question id.</summary>
    public Dictionary<string, string> Answers = new();

    /// <summary>Why it wasn't approved at once. Sent to staff with Moderator only; note counts only with ViewNotes.</summary>
    public List<MentorConcernLine> Concerns = new();

    /// <summary>For staff without ViewNotes: the record has notes they can't read.</summary>
    public bool NotesHidden;

    /// <summary>
    /// For a Senior Mentor: the record has something only staff may see, so only staff may approve it.
    /// </summary>
    public bool NeedsStaff;
}

/// <summary>A ticket in the staff list.</summary>
[Serializable, NetSerializable]
public sealed class MentorTicketRow
{
    public int Id;
    public DateTime OpenedAt;
    public string Player = "";
    public string Character = "";
    public string Mentor = "";

    /// <summary>How it closed, as stored (<c>resolved</c>, <c>player</c>, ...); empty while open.</summary>
    public string CloseReason = "";

    public int? Rating;
}

[Serializable, NetSerializable]
public sealed class WGMentorStaffRosterEvent : EntityEventArgs
{
    public List<MentorRosterRow> Rows = new();
}

[Serializable, NetSerializable]
public sealed class WGMentorStaffApplicationsEvent : EntityEventArgs
{
    public List<MentorApplicationRow> Rows = new();

    /// <summary>Whether the receiver may approve and deny, not only read: Moderator, or a Senior Mentor.</summary>
    public bool CanDecide;
}

[Serializable, NetSerializable]
public sealed class WGMentorStaffTicketsEvent : EntityEventArgs
{
    public List<MentorTicketRow> Rows = new();
}

/// <summary>Client to server: a stored ticket's full conversation.</summary>
[Serializable, NetSerializable]
public sealed class WGMentorTranscriptRequestEvent : EntityEventArgs
{
    public int Id;
}

[Serializable, NetSerializable]
public sealed class WGMentorTranscriptEvent : EntityEventArgs
{
    public int Id;
    public List<string> Lines = new();
}

public enum MentorStaffAction : byte
{
    Grant,
    Revoke,
    Tier,
    Restore,
    Notes,
}

/// <summary>Client to server: a roster change from the Mentors tab. Needs the Moderator flag.</summary>
[Serializable, NetSerializable]
public sealed class WGMentorStaffActionEvent : EntityEventArgs
{
    public MentorStaffAction Action;

    /// <summary>A username or user id; for grants it may be someone not on the roster.</summary>
    public string Player = "";

    public MentorTier Tier;

    /// <summary>The revoke reason, or the staff notes.</summary>
    public string Text = "";
}

/// <summary>Client to server: approve or deny an application. Staff with Moderator, or a Senior Mentor.</summary>
[Serializable, NetSerializable]
public sealed class WGMentorReviewEvent : EntityEventArgs
{
    public int Id;
    public bool Approve;
    public string Reason = "";

    /// <summary>Days before a denied player may apply again; 0 for the server's default.</summary>
    public int ReapplyDays;
}

/// <summary>Where a result belongs: the roster's line or the applications list's.</summary>
public enum MentorStaffResultKind : byte
{
    Roster,
    Review,
}

/// <summary>Server to one client: how a staff action or review went.</summary>
[Serializable, NetSerializable]
public sealed class WGMentorStaffResultEvent : EntityEventArgs
{
    public MentorStaffResultKind Kind;
    public string Message = "";
}
