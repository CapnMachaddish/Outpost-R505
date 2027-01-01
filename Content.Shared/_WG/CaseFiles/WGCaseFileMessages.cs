using Robust.Shared.Network;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.CaseFiles;

/// <summary>What a case file entry holds.</summary>
public enum WGCaseEntryKind : byte
{
    Log,
    Report,
    Note,
}

/// <summary>One piece of evidence in a case file: a log line, a report section, or a staff note.</summary>
[Serializable, NetSerializable]
public sealed class WGCaseEntry
{
    public int Id;
    public WGCaseEntryKind Kind;
    public string Author = string.Empty;
    public DateTime Added;

    /// <summary>A log's round time and type, or a report and section name; empty for a note.</summary>
    public string Title = string.Empty;
    public string Text = string.Empty;

    /// <summary>The admin log this came from, for a log entry.</summary>
    public int? LogId;

    /// <summary>The round a log or report entry was read from, whose players are redacted when it is pasted.</summary>
    public int? LogRound;
}

/// <summary>
/// A folder of evidence staff build together during a round. It is kept on disk under its round, and is read-only once
/// the round is over.
/// </summary>
[Serializable, NetSerializable]
public sealed class WGCaseFile
{
    /// <summary>Unique within its round.</summary>
    public int Id;
    public int RoundId;
    public string Title = string.Empty;
    public string Owner = string.Empty;
    public DateTime Created;

    /// <summary>The ticket it was opened for, by number, if any.</summary>
    public int? TicketNumber;

    /// <summary>From a past round: kept for reading and pasting, not for editing.</summary>
    public bool Archived;
    public List<WGCaseEntry> Entries = new();
}

/// <summary>Staff to server: start or stop receiving this round's case files.</summary>
[Serializable, NetSerializable]
public sealed class WGCaseFilesSubscribeMessage(bool subscribe) : EntityEventArgs
{
    public readonly bool Subscribe = subscribe;
}

/// <summary>Server to staff: every case file of the current round, replacing what they had.</summary>
[Serializable, NetSerializable]
public sealed class WGCaseFilesResetMessage(int round, List<WGCaseFile> cases) : EntityEventArgs
{
    public readonly int Round = round;
    public readonly List<WGCaseFile> Cases = cases;
}

/// <summary>Server to staff: one case file changed, or was deleted.</summary>
[Serializable, NetSerializable]
public sealed class WGCaseFileUpdateMessage(WGCaseFile file, bool deleted, string? createdBy = null) : EntityEventArgs
{
    public readonly WGCaseFile File = file;
    public readonly bool Deleted = deleted;

    /// <summary>Set when the file is new, to whoever made it, so their panel opens it.</summary>
    public readonly string? CreatedBy = createdBy;
}

/// <summary>Staff to server: open a new case file, optionally for a ticket.</summary>
[Serializable, NetSerializable]
public sealed class WGCaseFileCreateMessage(string title, int? ticketNumber) : EntityEventArgs
{
    public readonly string Title = title;
    public readonly int? TicketNumber = ticketNumber;
}

/// <summary>Staff to server: rename a case file of this round.</summary>
[Serializable, NetSerializable]
public sealed class WGCaseFileRenameMessage(int id, string title) : EntityEventArgs
{
    public readonly int Id = id;
    public readonly string Title = title;
}

/// <summary>Staff to server: delete a case file of this round.</summary>
[Serializable, NetSerializable]
public sealed class WGCaseFileDeleteMessage(int id) : EntityEventArgs
{
    public readonly int Id = id;
}

/// <summary>Staff to server: add entries to a case file of this round; the server stamps author, time and ids.</summary>
[Serializable, NetSerializable]
public sealed class WGCaseFileAddMessage(int id, List<WGCaseEntry> entries) : EntityEventArgs
{
    public readonly int Id = id;
    public readonly List<WGCaseEntry> Entries = entries;
}

/// <summary>Staff to server: take an entry out of a case file of this round.</summary>
[Serializable, NetSerializable]
public sealed class WGCaseFileRemoveEntryMessage(int id, int entryId) : EntityEventArgs
{
    public readonly int Id = id;
    public readonly int EntryId = entryId;
}

/// <summary>
/// Staff to server: post entries of a case file, this round's or an archived one's, in a player's ticket as evidence.
/// Other players' usernames are taken out first.
/// </summary>
[Serializable, NetSerializable]
public sealed class WGCaseFilePasteMessage(int round, int id, List<int> entryIds, NetUserId player) : EntityEventArgs
{
    public readonly int Round = round;
    public readonly int Id = id;
    public readonly List<int> EntryIds = entryIds;
    public readonly NetUserId Player = player;
}

/// <summary>Staff to server: which past rounds have case files.</summary>
[Serializable, NetSerializable]
public sealed class WGCaseFileArchiveListRequest : EntityEventArgs
{
}

/// <summary>Server to staff: past rounds with case files, newest first.</summary>
[Serializable, NetSerializable]
public sealed class WGCaseFileArchiveListMessage(List<int> rounds) : EntityEventArgs
{
    public readonly List<int> Rounds = rounds;
}

/// <summary>Staff to server: the case files of a past round.</summary>
[Serializable, NetSerializable]
public sealed class WGCaseFileArchiveOpenMessage(int round) : EntityEventArgs
{
    public readonly int Round = round;
}

/// <summary>Server to staff: a past round's case files, read-only.</summary>
[Serializable, NetSerializable]
public sealed class WGCaseFileArchiveMessage(int round, List<WGCaseFile> cases) : EntityEventArgs
{
    public readonly int Round = round;
    public readonly List<WGCaseFile> Cases = cases;
}
