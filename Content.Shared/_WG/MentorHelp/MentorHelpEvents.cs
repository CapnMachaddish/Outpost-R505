using Robust.Shared.Network;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.MentorHelp;

/// <summary>Where a ticket stands.</summary>
public enum MentorTicketStatus : byte
{
    Waiting,
    Claimed,
    Closed,
}

/// <summary>Why a ticket closed. Stored in lowercase in <c>wolfgate_mentor_ticket.close_reason</c>.</summary>
public enum MentorCloseReason : byte
{
    Resolved,
    Player,
    Idle,
    RoundEnd,
    Escalated,
    Fallback,
}

/// <summary>Who wrote a line.</summary>
public enum MentorSenderRole : byte
{
    Player,
    Mentor,
    Staff,
    System,
}

/// <summary>What a responder does to a ticket.</summary>
public enum MentorHelpAction : byte
{
    Claim,
    Unclaim,
    TakeOver,
    Transfer,
    Resolve,
    Escalate,

    /// <summary>The claimer or staff reopen a closed ticket within the reopen window.</summary>
    Reopen,
}

/// <summary>What the asker does to their own ticket.</summary>
public enum MentorHelpPlayerAction : byte
{
    End,
    Reopen,
    Rate,
    Report,
}

/// <summary>Topics a player may pick. The id is the Fluent suffix (<c>wg-mhelp-topic-*</c>).</summary>
public static class MentorHelpTopics
{
    public static readonly string[] All = { "ships", "combat", "medical", "trade", "crafting", "interface", "other" };
}

/// <summary>Limits both sides know, so the client can check before sending.</summary>
public static class MentorHelpLimits
{
    /// <summary>Longest message a player or mentor may send, counted without markup.</summary>
    public const int MaxLength = 1000;
}

/// <summary>One line of a ticket as one receiver sees it: the sender's name is already what they may see.</summary>
[Serializable, NetSerializable]
public sealed class MentorHelpLine
{
    public MentorSenderRole Role;
    public string Sender = string.Empty;
    public string Text = string.Empty;
    public DateTime SentAt;

    /// <summary>Written by the receiver.</summary>
    public bool Own;
}

/// <summary>The asker's own ticket.</summary>
[Serializable, NetSerializable]
public sealed class MentorHelpPlayerTicket
{
    public int Id;
    public MentorTicketStatus Status;
    public MentorCloseReason? CloseReason;
    public List<MentorHelpLine> Lines = new();

    /// <summary>The topic picked when asking, or null for none.</summary>
    public string? Topic;

    /// <summary>When it closed, by the server's clock; null while open.</summary>
    public DateTime? ClosedAt;

    /// <summary>Until when a closed ticket may be reopened, or null.</summary>
    public DateTime? ReopenUntil;

    /// <summary>Whether a mentor posted in it, so it can be rated.</summary>
    public bool Answered;

    public bool Rated;

    /// <summary>The asker has reported it to staff.</summary>
    public bool Reported;

    /// <summary>A responder is typing in it now.</summary>
    public bool ResponderTyping;
}

/// <summary>A ticket as a mentor or staff member sees it.</summary>
[Serializable, NetSerializable]
public sealed class MentorHelpTicketView
{
    public int Id;
    public MentorTicketStatus Status;
    public MentorCloseReason? CloseReason;

    /// <summary>The asker's character name.</summary>
    public string Asker = string.Empty;

    /// <summary>The asker's username: sent to staff only.</summary>
    public string? AskerUsername;

    /// <summary>The asker's user id: sent to staff only, for the marker in the ahelp player list.</summary>
    public NetUserId? AskerId;

    public bool AskerInLobby;
    public string? Topic;
    public bool Secret;
    public bool Newbie;
    public bool FromAhelp;

    /// <summary>The receiver's own character is on the asker's grid.</summary>
    public bool Crew;

    public DateTime OpenedAt;
    public string? ClaimedBy;
    public bool ClaimedByMe;

    /// <summary>The asker's rating: 1 for helpful, -1 for not, null when not rated.</summary>
    public int? Rating;

    /// <summary>The receiver asked it: listed so they see it is open, but they can't act on it.</summary>
    public bool Mine;

    /// <summary>Until when the receiver may reopen this closed ticket, or null.</summary>
    public DateTime? ReopenUntil;

    /// <summary>Who the receiver may hand this ticket to, by username; empty when they may not hand it on.</summary>
    public List<string> HandTo = new();

    public List<MentorHelpLine> Lines = new();

    /// <summary>Who is typing in it now, as the receiver may name them.</summary>
    public List<string> Typing = new();
}

/// <summary>Server to the asker: their ticket, or null when they have none.</summary>
[Serializable, NetSerializable]
public sealed class WGMentorHelpPlayerStateEvent : EntityEventArgs
{
    public MentorHelpPlayerTicket? Ticket;

    /// <summary>The server's clock when sent, so the client can measure its own against it.</summary>
    public DateTime ServerNow = DateTime.UtcNow;

    /// <summary>
    /// The asker's other questions this round, all closed, newest first; null when they haven't changed since the
    /// last state.
    /// </summary>
    public List<MentorHelpPlayerTicket>? History;
}

/// <summary>Server to a responder: every ticket they may see, replacing what they had.</summary>
[Serializable, NetSerializable]
public sealed class WGMentorHelpSnapshotEvent : EntityEventArgs
{
    /// <summary>Whether the receiver answers tickets (on-duty mentor or staff).</summary>
    public bool Responder;

    /// <summary>Whether the receiver sees tickets as staff.</summary>
    public bool Staff;

    public List<MentorHelpTicketView> Tickets = new();

    /// <summary>The server's clock when sent, so the client can measure its own against it.</summary>
    public DateTime ServerNow = DateTime.UtcNow;
}

/// <summary>Server to a responder: one ticket added or changed.</summary>
[Serializable, NetSerializable]
public sealed class WGMentorHelpTicketEvent : EntityEventArgs
{
    public MentorHelpTicketView Ticket = new();

    /// <summary>The server's clock when sent, so the client can measure its own against it.</summary>
    public DateTime ServerNow = DateTime.UtcNow;

    /// <summary>A new ticket or a new message, worth a sound.</summary>
    public bool Alert;
}

/// <summary>
/// Server to a responder who has a ticket: one new line, and the ticket's other fields as they now stand. Its
/// <see cref="MentorHelpTicketView.Lines"/> is empty; the line goes after the ones the client has.
/// </summary>
[Serializable, NetSerializable]
public sealed class WGMentorHelpTicketLineEvent : EntityEventArgs
{
    public MentorHelpTicketView Ticket = new();
    public MentorHelpLine Line = new();

    /// <summary>Worth a sound: the receiver holds the ticket or wrote in it.</summary>
    public bool Alert;
}

/// <summary>Server to the asker and the responders who have a ticket: who is typing in it now.</summary>
[Serializable, NetSerializable]
public sealed class WGMentorHelpTypingEvent : EntityEventArgs
{
    public int Id;

    /// <summary>Sent to the asker: <see cref="ResponderTyping"/> is theirs to read, not <see cref="Typing"/>.</summary>
    public bool Own;

    /// <summary>For the asker: a responder is typing.</summary>
    public bool ResponderTyping;

    /// <summary>For a responder: who is typing, as they may name them.</summary>
    public List<string> Typing = new();
}

/// <summary>Server to a responder: a ticket they may no longer see.</summary>
[Serializable, NetSerializable]
public sealed class WGMentorHelpTicketRemovedEvent : EntityEventArgs
{
    public int Id;
}

/// <summary>Server to one client: a short notice for the Mentor Help window (a refusal, a hand-off).</summary>
[Serializable, NetSerializable]
public sealed class WGMentorHelpNoticeEvent : EntityEventArgs
{
    public string Text = string.Empty;

    /// <summary>Opens the window to show it (staff moved the player's ahelp there); others wait for the window.</summary>
    public bool Open;
}

/// <summary>
/// Server to the asker, and to the staff member who sent it: a Mentor Help question went to staff, so the ahelp
/// opens on the asker's ticket.
/// </summary>
[Serializable, NetSerializable]
public sealed class WGMentorHelpOpenAHelpEvent : EntityEventArgs
{
    /// <summary>The asker, whose ahelp ticket staff open.</summary>
    public NetUserId Player;
}

/// <summary>Client to server: open a ticket.</summary>
[Serializable, NetSerializable]
public sealed class WGMentorHelpOpenRequest : EntityEventArgs
{
    public string Text = string.Empty;
    public string? Topic;
    public bool Secret;
}

/// <summary>Client to server: post in a ticket; null for the sender's own.</summary>
[Serializable, NetSerializable]
public sealed class WGMentorHelpPostRequest : EntityEventArgs
{
    public int? TicketId;
    public string Text = string.Empty;
}

/// <summary>Client to server: a responder's action on a ticket.</summary>
[Serializable, NetSerializable]
public sealed class WGMentorHelpActionRequest : EntityEventArgs
{
    public int TicketId;
    public MentorHelpAction Action;

    /// <summary>The take-over note.</summary>
    public string? Note;

    /// <summary>The mentor a ticket is transferred to.</summary>
    public string? Target;
}

/// <summary>Client to server: the asker's action on their own ticket.</summary>
[Serializable, NetSerializable]
public sealed class WGMentorHelpPlayerActionRequest : EntityEventArgs
{
    public MentorHelpPlayerAction Action;

    /// <summary>For Rate: thumbs up.</summary>
    public bool Up;

    /// <summary>For Rate: the optional line.</summary>
    public string? Comment;
}

/// <summary>A canned answer as sent to responders.</summary>
[Serializable, NetSerializable]
public sealed class MentorCannedAnswer
{
    public int Id;
    public string Title = string.Empty;
    public string Text = string.Empty;

    /// <summary>A guidebook entry id the answer links to, or null.</summary>
    public string? GuideEntry;
}

/// <summary>Server to a responder: the canned answers, and whether they may edit them.</summary>
[Serializable, NetSerializable]
public sealed class WGMentorCannedListEvent : EntityEventArgs
{
    public List<MentorCannedAnswer> Answers = new();
    public bool CanEdit;
}

/// <summary>Client to server: add (id 0) or change a canned answer; Senior Mentors and staff only.</summary>
[Serializable, NetSerializable]
public sealed class WGMentorCannedSaveRequest : EntityEventArgs
{
    public MentorCannedAnswer Answer = new();
}

/// <summary>Client to server: delete a canned answer; Senior Mentors and staff only.</summary>
[Serializable, NetSerializable]
public sealed class WGMentorCannedDeleteRequest : EntityEventArgs
{
    public int Id;
}

/// <summary>Client to server: the sender started or stopped typing in a ticket; null for their own.</summary>
[Serializable, NetSerializable]
public sealed class WGMentorHelpTypingRequest : EntityEventArgs
{
    public int? TicketId;
    public bool Typing;
}

/// <summary>Client to server: staff move a player's ahelp to Mentor Help.</summary>
[Serializable, NetSerializable]
public sealed class WGMentorHelpFromAHelpRequest : EntityEventArgs
{
    public NetUserId Player;
}

/// <summary>Client to server: send the current state again (the window opened).</summary>
[Serializable, NetSerializable]
public sealed class WGMentorHelpRefreshRequest : EntityEventArgs
{
}
