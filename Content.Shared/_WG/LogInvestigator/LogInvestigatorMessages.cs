using System.Linq;
using Content.Shared.Database;
using Content.Shared.Eui;
using Robust.Shared.Serialization;

namespace Content.Shared._WG.LogInvestigator;

/// <summary>A player who appears in a round's logs.</summary>
[Serializable, NetSerializable]
public sealed record LogPlayer(Guid Id, string Username, string? Character);

/// <summary>
/// An entity a log names, from its JSON: the key it was logged under, its id, name, player and prototype, where it was
/// when the log was written if the type records positions, and whether it was an admin's.
/// </summary>
[Serializable, NetSerializable]
public sealed record LogRef(string Key, int Id, string? Name, Guid? Player, int? Map, int? Grid, float? X, float? Y,
    string? Prototype = null, bool Admin = false);

/// <summary>One admin log as the investigator shows it; <see cref="Damage"/> is the JSON's "damage", if any.</summary>
[Serializable, NetSerializable]
public sealed record LogRow(int Id, LogType Type, LogImpact Impact, DateTime Date, string Message, LogRef[] Refs, float? Damage, int RoundId = 0);

/// <summary>Which side of a log a chosen player must be on.</summary>
[Serializable, NetSerializable]
public enum LogRole : byte
{
    Any,

    /// <summary>The one acting: the actor, user, source or thrower.</summary>
    Attacker,

    /// <summary>The one acted on: the target, subject or victim.</summary>
    Victim,
}

/// <summary>What to look for in a round's logs.</summary>
[Serializable, NetSerializable]
public sealed class LogQuery
{
    public int RoundId;

    /// <summary>Round time window, in seconds from the round's start.</summary>
    public double? FromSeconds;

    public double? ToSeconds;

    /// <summary>
    /// A window in UTC instead, for callers that don't know the round's start, such as a ticket. The server turns it
    /// into round time.
    /// </summary>
    public DateTime? FromUtc;

    public DateTime? ToUtc;

    /// <summary>Null for every type.</summary>
    public HashSet<LogType>? Types;

    /// <summary>Null for every impact.</summary>
    public HashSet<LogImpact>? Impacts;

    public Guid[] Players = Array.Empty<Guid>();

    /// <summary>Only logs that involve every one of <see cref="Players"/>, instead of any of them.</summary>
    public bool AllPlayers;

    /// <summary>Which side of the log the chosen players must be on.</summary>
    public LogRole Role;

    /// <summary>Entity ids (as in "Name (123/n123)") a log must name, any of them.</summary>
    public int[] Entities = Array.Empty<int>();

    /// <summary>Only these logs, by id, such as the ones behind a report line.</summary>
    public int[]? Ids;

    /// <summary>Text the message contains, ignoring case.</summary>
    public string? Text;

    /// <summary>Text the message must not contain, ignoring case.</summary>
    public string? ExcludeText;

    /// <summary>Players whose logs are left out.</summary>
    public Guid[] ExcludePlayers = Array.Empty<Guid>();

    /// <summary>An entity prototype one of the log's entities must be, such as a weapon.</summary>
    public string? Prototype;

    /// <summary>Logs on this grid: naming it, or a player who was aboard at the time.</summary>
    public int? Grid;

    /// <summary>Only logs that name an admin's entity.</summary>
    public bool AdminInvolved;

    /// <summary>Only logs that record at least this much damage.</summary>
    public float? MinDamage;

    /// <summary>With no player filter, whether logs with no player in them are shown.</summary>
    public bool IncludeNonPlayers = true;

    public bool Ascending;

    /// <summary>Only the players who came within <see cref="NearRadius"/> of this point in the time window.</summary>
    public LogPoint? Near;

    public int NearRadius = 15;

    /// <summary>Whether a filter the database can't apply is set, so pages are filtered after reading.</summary>
    public bool NeedsPostFilter => Role != LogRole.Any || AdminInvolved || MinDamage != null || Prototype != null;

    public LogQuery Clone()
    {
        var copy = (LogQuery) MemberwiseClone();
        copy.Players = Players.ToArray();
        copy.Entities = Entities.ToArray();
        copy.ExcludePlayers = ExcludePlayers.ToArray();
        copy.Ids = Ids?.ToArray();
        copy.Types = Types == null ? null : new HashSet<LogType>(Types);
        copy.Impacts = Impacts == null ? null : new HashSet<LogImpact>(Impacts);
        return copy;
    }
}

/// <summary>The scripted reports the investigator can build.</summary>
[Serializable, NetSerializable]
public enum LogReportKind : byte
{
    /// <summary>The fights between players: who struck first, who hit whom, deaths, ship fire and what was said.</summary>
    Encounter,

    /// <summary>Players' rounds in phases.</summary>
    Timeline,

    /// <summary>Who was near a place at a moment.</summary>
    Nearby,

    /// <summary>A player's deaths and the hits on them before each.</summary>
    Deaths,

    /// <summary>A ship's buying and selling, who was aboard and who fired its guns.</summary>
    Ship,
}

/// <summary>Which request failed, so the window can undo what it was waiting for.</summary>
[Serializable, NetSerializable]
public enum LogRequestKind : byte
{
    Round,
    Search,
    More,
    Report,
}

/// <summary>A place and moment, for "who was nearby".</summary>
[Serializable, NetSerializable]
public sealed record LogPoint(int Map, int? Grid, float X, float Y, DateTime At);

/// <summary>
/// A titled block of report lines, and the logs behind it shown like the result list. <see cref="LineQueries"/>, when
/// set, has a search per line (or null) that shows the logs behind it.
/// </summary>
[Serializable, NetSerializable]
public sealed record LogReportSection(string Title, List<string> Lines, List<LogRow>? Rows = null, List<LogQuery?>? LineQueries = null);

/// <summary>A finished report; <see cref="Filter"/> is a search that narrows the results to what it found.</summary>
[Serializable, NetSerializable]
public sealed record LogReport(LogReportKind Kind, string Title, List<LogReportSection> Sections, LogQuery? Filter = null);

[Serializable, NetSerializable]
public sealed class LogInvestigatorEuiState : EuiStateBase
{
    public int RoundId;
    public int CurrentRound;

    /// <summary>UTC; null when the round has no recorded start. The moment the round began, not its lobby.</summary>
    public DateTime? RoundStart;

    public List<LogPlayer> Players = new();
    public bool Loading;

    /// <summary>What to fill in, once, when opened from a ticket, verb or panel; applied after the round is set.</summary>
    public LogQuery? Prefill;

    public LogReportKind? PrefillReport;

    /// <summary>Bumped per prefill, so a later state doesn't fill it in again.</summary>
    public int PrefillId;

    /// <summary>Why the prefill chose what it did, such as players named in a ticket.</summary>
    public List<string> PrefillNotes = new();
}

/// <summary>
/// Client to server: run a query, from the start or after the last log shown; with <see cref="Newer"/>, the logs
/// newer than <see cref="AfterId"/> instead, for keeping a newest-first list live.
/// </summary>
[Serializable, NetSerializable]
public sealed class LogInvestigatorQueryMsg(LogQuery query, int? afterId, bool newer = false, int poll = 0) : EuiMessageBase
{
    public readonly LogQuery Query = query;
    public readonly int? AfterId = afterId;
    public readonly bool Newer = newer;

    /// <summary>Names a live poll, so its reply can't be taken for another's.</summary>
    public readonly int Poll = poll;
}

/// <summary>Server to client: a page of results; <see cref="Newer"/> rows go above the ones shown.</summary>
[Serializable, NetSerializable]
public sealed class LogInvestigatorPageMsg(List<LogRow> rows, bool replace, bool hasMore, int? total, bool newer = false,
    Guid[]? resolvedPlayers = null, string? note = null, int poll = 0) : EuiMessageBase
{
    public readonly List<LogRow> Rows = rows;
    public readonly bool Replace = replace;
    public readonly bool HasMore = hasMore;
    public readonly bool Newer = newer;

    /// <summary>The live poll this answers, for <see cref="Newer"/> pages.</summary>
    public readonly int Poll = poll;

    /// <summary>How many logs match, counted with the first page only; null when not counted.</summary>
    public readonly int? Total = total;

    /// <summary>The players a Near or grid filter came to, so more pages and live updates use the same ones.</summary>
    public readonly Guid[]? ResolvedPlayers = resolvedPlayers;

    /// <summary>Something about the results worth saying, such as a filter that couldn't apply.</summary>
    public readonly string? Note = note;
}

/// <summary>Server to client: a request failed; the window stops waiting for it and says why.</summary>
[Serializable, NetSerializable]
public sealed class LogInvestigatorFailedMsg(LogRequestKind kind, string reason) : EuiMessageBase
{
    public readonly LogRequestKind Kind = kind;
    public readonly string Reason = reason;
}

/// <summary>Client to server: look at another round.</summary>
[Serializable, NetSerializable]
public sealed class LogInvestigatorRoundMsg(int roundId) : EuiMessageBase
{
    public readonly int RoundId = roundId;
}

/// <summary>Client to server: build a report.</summary>
[Serializable, NetSerializable]
public sealed class LogInvestigatorReportRequest(LogReportKind kind, LogQuery query, LogPoint? point, int radius) : EuiMessageBase
{
    public readonly LogReportKind Kind = kind;
    public readonly LogQuery Query = query;
    public readonly LogPoint? Point = point;
    public readonly int Radius = radius;
}

/// <summary>Server to client: a built report.</summary>
[Serializable, NetSerializable]
public sealed class LogInvestigatorReportMsg(LogReport report) : EuiMessageBase
{
    public readonly LogReport Report = report;
}
