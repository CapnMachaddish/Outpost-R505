using Content.Shared._WG.EventStaff;
using Robust.Shared.Network;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.AHelpTickets;

/// <summary>Where an ahelp ticket stands.</summary>
[Serializable, NetSerializable]
public enum AHelpTicketState : byte
{
    Open,
    Claimed,
    Resolved,
    Rejected,
    IcIssue,
    ClosedRoundEnd,

    /// <summary>The player closed it themself.</summary>
    ClosedByPlayer,
}

/// <summary>What staff can do to a ticket.</summary>
[Serializable, NetSerializable]
public enum AHelpTicketAction : byte
{
    Claim,
    Unclaim,
    Resolve,
    Reject,
    IcIssue,
    Reopen,
}

/// <summary>Ticket state helpers.</summary>
public static class AHelpTicketStates
{
    /// <summary>Whether the ticket is finished with.</summary>
    public static bool IsClosed(this AHelpTicketState state)
    {
        return state >= AHelpTicketState.Resolved;
    }
}

/// <summary>What staff see of a ticket in the list.</summary>
[Serializable, NetSerializable]
public sealed class AHelpTicketInfo
{
    /// <summary>Identifies the ticket this server run, before and after it has a number.</summary>
    public int Key;

    /// <summary>The ticket number, from the database; 0 until it is stored.</summary>
    public int Number;

    public int RoundId;
    public NetUserId Player;
    public string Username = string.Empty;
    public string Character = string.Empty;
    public AHelpCategory Category;
    public AHelpTicketState State;
    public NetUserId? Assignee;
    public string? AssigneeName;

    /// <summary>UTC.</summary>
    public DateTime Opened;

    /// <summary>The last player or staff message, UTC.</summary>
    public DateTime LastActivity;

    /// <summary>The player's last message, UTC.</summary>
    public DateTime LastPlayerMessage;

    /// <summary>The first staff reply the player saw, UTC.</summary>
    public DateTime? FirstReply;

    public bool HasNotes;
    public int Messages;
    public bool Online;

    /// <summary>Staff who have this ticket open in their panel now.</summary>
    public List<string> Viewers = new();

    /// <summary>The player has had the last staff reply on screen.</summary>
    public bool PlayerSeen;
}

/// <summary>A past ticket, as listed in a player's history or a search.</summary>
[Serializable, NetSerializable]
public sealed record AHelpTicketHistoryEntry(
    int Number,
    int RoundId,
    string ServerName,
    string Username,
    DateTime Opened,
    AHelpTicketState State,
    string? Assignee,
    string Snippet);

/// <summary>One line of a stored ticket.</summary>
[Serializable, NetSerializable]
public sealed record AHelpTicketLine(DateTime SentAt, string Author, string Source, bool AdminOnly, string Text);

/// <summary>Server to staff: every ticket of the round they can see.</summary>
[Serializable, NetSerializable]
public sealed class AHelpTicketListMessage(List<AHelpTicketInfo> tickets) : EntityEventArgs
{
    public readonly List<AHelpTicketInfo> Tickets = tickets;
}

/// <summary>Server to staff: one ticket changed.</summary>
[Serializable, NetSerializable]
public sealed class AHelpTicketUpdatedMessage(AHelpTicketInfo ticket) : EntityEventArgs
{
    public readonly AHelpTicketInfo Ticket = ticket;
}

/// <summary>Staff to server: claim, close or reopen a ticket.</summary>
[Serializable, NetSerializable]
public sealed class AHelpTicketActionMessage(int key, AHelpTicketAction action) : EntityEventArgs
{
    public readonly int Key = key;
    public readonly AHelpTicketAction Action = action;
}

/// <summary>Staff to server: a macro was used on a ticket, for counting.</summary>
[Serializable, NetSerializable]
public sealed class AHelpTicketMacroUsedMessage(int key, string macro) : EntityEventArgs
{
    public readonly int Key = key;
    public readonly string Macro = macro;
}

/// <summary>
/// Staff to server: a macro's reply. The server sends it as the staffer and applies the macro to the ticket the
/// reply lands on, new or existing, so the action can't reach any other ticket.
/// </summary>
[Serializable, NetSerializable]
public sealed class AHelpTicketMacroReplyMessage(NetUserId player, string text, bool playSound, bool adminOnly, string macro, AHelpTicketAction? action) : EntityEventArgs
{
    public readonly NetUserId Player = player;
    public readonly string Text = text;
    public readonly bool PlaySound = playSound;
    public readonly bool AdminOnly = adminOnly;
    public readonly string Macro = macro;
    public readonly AHelpTicketAction? Action = action;
}

/// <summary>Staff to server: what the player card needs that the client doesn't have.</summary>
[Serializable, NetSerializable]
public sealed class AHelpTicketPlayerCardRequest(NetUserId player) : EntityEventArgs
{
    public readonly NetUserId Player = player;
}

/// <summary>A ship a player owns, for opening it in Shipmaster.</summary>
[Serializable, NetSerializable]
public sealed record AHelpTicketShip(NetEntity Grid, string Name);

/// <summary>Server to staff: a player's notes, bans, bank, past tickets, ships and loadout price.</summary>
[Serializable, NetSerializable]
public sealed class AHelpTicketPlayerCardMessage : EntityEventArgs
{
    public NetUserId Player;
    public int Notes;
    public int Bans;
    public int? Bank;
    public int TotalTickets;
    public List<AHelpTicketHistoryEntry> Previous = new();
    public List<AHelpTicketShip> Ships = new();

    /// <summary>Their overall playtime as stored, which the admin player list drops once they disconnect.</summary>
    public TimeSpan? Playtime;

    /// <summary>What the player's job loadout costs; null when they have no body or loadout to give.</summary>
    public int? LoadoutPrice;
}

/// <summary>Staff to server: which ticket this staffer has open in their panel; null when none.</summary>
[Serializable, NetSerializable]
public sealed class AHelpTicketViewMessage(int? key) : EntityEventArgs
{
    public readonly int? Key = key;
}

/// <summary>Staff to server: ask the other staff online to look at a ticket.</summary>
[Serializable, NetSerializable]
public sealed class AHelpTicketAssistMessage(int key) : EntityEventArgs
{
    public readonly int Key = key;
}

/// <summary>Server to the other staff: someone asks for help with a ticket; plays <see cref="Sound"/> whatever chat shows.</summary>
[Serializable, NetSerializable]
public sealed class AHelpTicketAssistAlertMessage(int key, string sound) : EntityEventArgs
{
    public readonly int Key = key;
    public readonly string Sound = sound;
}

/// <summary>
/// Staff to server: give the player their job loadout again, free or paid from their bank. A charge names the price
/// staff were shown, and is refused if the loadout costs something else by now.
/// </summary>
[Serializable, NetSerializable]
public sealed class AHelpTicketLoadoutMessage(NetUserId player, bool charge, int price) : EntityEventArgs
{
    public readonly NetUserId Player = player;
    public readonly bool Charge = charge;
    public readonly int Price = price;
}

/// <summary>Staff to server: the transcript of a stored ticket.</summary>
[Serializable, NetSerializable]
public sealed class AHelpTicketTranscriptRequest(int number) : EntityEventArgs
{
    public readonly int Number = number;
}

/// <summary>Server to staff: a stored ticket's transcript; empty when there is no such ticket.</summary>
[Serializable, NetSerializable]
public sealed class AHelpTicketTranscriptMessage(int number, AHelpTicketHistoryEntry? ticket, List<AHelpTicketLine> lines) : EntityEventArgs
{
    /// <summary>The number asked for, so a reply for a ticket that doesn't exist can still be matched.</summary>
    public readonly int Number = number;

    public readonly AHelpTicketHistoryEntry? Ticket = ticket;
    public readonly List<AHelpTicketLine> Lines = lines;
}

/// <summary>Staff to server: find stored tickets by what was said in them.</summary>
[Serializable, NetSerializable]
public sealed class AHelpTicketSearchRequest(string text) : EntityEventArgs
{
    public readonly string Text = text;
}

/// <summary>Server to staff: stored tickets matching a search, newest first.</summary>
[Serializable, NetSerializable]
public sealed class AHelpTicketSearchResultsMessage(string text, List<AHelpTicketHistoryEntry> results) : EntityEventArgs
{
    public readonly string Text = text;
    public readonly List<AHelpTicketHistoryEntry> Results = results;
}

/// <summary>
/// Server to a player: their ticket's number and state, and whether staff have seen their last line. The key names
/// the ticket for this round, before it has a number.
/// </summary>
[Serializable, NetSerializable]
public sealed class AHelpTicketPlayerStatusMessage(int key, int number, AHelpTicketState state, string? handler, bool staffSeen = false) : EntityEventArgs
{
    public readonly int Key = key;
    public readonly int Number = number;
    public readonly AHelpTicketState State = state;
    public readonly string? Handler = handler;
    public readonly bool StaffSeen = staffSeen;
}

/// <summary>Player to server: the last staff reply in their ahelp has been on their screen.</summary>
[Serializable, NetSerializable]
public sealed class AHelpTicketSeenMessage : EntityEventArgs
{
}

/// <summary>Player to server: they close their own open ticket.</summary>
[Serializable, NetSerializable]
public sealed class AHelpTicketPlayerCloseMessage(int key) : EntityEventArgs
{
    /// <summary>The ticket the player was shown, so a late click can't close one opened since.</summary>
    public readonly int Key = key;
}

/// <summary>Staff to server: move the player out of whatever they are stuck in, to the nearest clear floor.</summary>
[Serializable, NetSerializable]
public sealed class AHelpTicketUnstickMessage(NetUserId player) : EntityEventArgs
{
    public readonly NetUserId Player = player;
}

/// <summary>Staff to server: put the staffer aboard a ship, as Shipmaster's jump does.</summary>
[Serializable, NetSerializable]
public sealed class AHelpTicketShipJumpMessage(NetEntity grid) : EntityEventArgs
{
    public readonly NetEntity Grid = grid;
}

/// <summary>Staff to server: post a guidebook page in the player's ticket as a link they can open.</summary>
[Serializable, NetSerializable]
public sealed class AHelpTicketGuideMessage(NetUserId player, string guide) : EntityEventArgs
{
    public readonly NetUserId Player = player;
    public readonly string Guide = guide;
}

/// <summary>
/// Staff to server: post a setting in the player's ticket as a link that opens the options window on it. The key is
/// the setting's control names from the options window down, such as <c>WolfgateTabs.ChatTab.FlashAHelpCheckBox</c>.
/// </summary>
[Serializable, NetSerializable]
public sealed class AHelpTicketSettingMessage(NetUserId player, string setting) : EntityEventArgs
{
    public readonly NetUserId Player = player;
    public readonly string Setting = setting;
}

/// <summary>Staff to server: send this round's ahelp lines again, as a newly built ticket panel asks.</summary>
[Serializable, NetSerializable]
public sealed class AHelpTicketHistoryRequest : EntityEventArgs;

/// <summary>Staff to server: put the player's own ID back in its PDA and in their hands, or print a new pair.</summary>
[Serializable, NetSerializable]
public sealed class AHelpTicketProvideIdMessage(NetUserId player) : EntityEventArgs
{
    public readonly NetUserId Player = player;
}
