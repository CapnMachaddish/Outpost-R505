using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Content.Server.Database;
using Content.Shared._WG.Mentors;

namespace Content.Server._WG.Mentors;

/// <summary>The values stored in <c>wolfgate_mentor</c> and the history list kept on each row.</summary>
public static class MentorRows
{
    public const string StateActive = "active";
    public const string StateInactive = "inactive";
    public const string StateSuspended = "suspended";
    public const string StateRevoked = "revoked";
    public const string StateResigned = "resigned";

    public const string SourceAuto = "auto";
    public const string SourceStaff = "staff";
    public const string SourcePanel = "panel";

    /// <summary>A Moderator who joined from the Mentoring page's Staff Testing section.</summary>
    public const string SourceStaffTest = "staff-test";

    /// <summary>Whether a row's player is on the roster, active or not.</summary>
    public static bool OnRoster(WolfgateMentor row)
    {
        return OnRoster(row.State);
    }

    /// <summary>Whether a stored state is on the roster.</summary>
    public static bool OnRoster(string state)
    {
        return state is StateActive or StateInactive or StateSuspended;
    }

    public static string TierToDb(MentorTier tier)
    {
        return tier switch
        {
            MentorTier.Senior => "senior",
            MentorTier.Mentor => "mentor",
            _ => "trainee",
        };
    }

    public static MentorTier TierFromDb(string tier)
    {
        return tier switch
        {
            "senior" => MentorTier.Senior,
            "mentor" => MentorTier.Mentor,
            _ => MentorTier.Trainee,
        };
    }

    /// <summary>Reads a tier typed in a command or sent by the panel.</summary>
    public static bool TryParseTier(string text, out MentorTier tier)
    {
        switch (text.Trim().ToLowerInvariant())
        {
            case "trainee":
                tier = MentorTier.Trainee;
                return true;
            case "mentor":
                tier = MentorTier.Mentor;
                return true;
            case "senior":
                tier = MentorTier.Senior;
                return true;
            default:
                tier = default;
                return false;
        }
    }

    /// <summary>A UTC time for a chat message, which can't know the reader's time zone, so it says UTC.</summary>
    public static string Utc(DateTime time)
    {
        return $"{time:yyyy-MM-dd HH:mm} UTC";
    }

    /// <summary>The tier's player-facing name.</summary>
    public static string TierName(MentorTier tier)
    {
        return Loc.GetString($"wg-mentor-tier-{TierToDb(tier)}");
    }

    /// <summary>History codes; tier changes are <c>granted &lt;tier&gt;</c> and <c>tier &lt;tier&gt;</c>.</summary>
    public const string HistoryPromoted = "promoted mentor";
    public const string HistoryRestored = "restored";
    public const string HistoryBanEnded = "restored ban-ended";
    public const string HistoryReactivated = "reactivated";
    public const string HistorySuspendedBan = "suspended ban";
    public const string HistorySuspendedMentorBan = "suspended mentor-ban";

    /// <summary>One entry of a row's history. <see cref="Via"/> names a panel user when the panel made it.</summary>
    public readonly record struct HistoryEntry(DateTime At, Guid? By, string What, string? Why, string? Via = null);

    /// <summary>A row's history, oldest first. Entries that don't parse are skipped.</summary>
    public static List<HistoryEntry> History(WolfgateMentor row)
    {
        var entries = new List<HistoryEntry>();
        JsonArray? list;
        try
        {
            list = JsonNode.Parse(row.History) as JsonArray;
        }
        catch (JsonException)
        {
            return entries;
        }

        if (list == null)
            return entries;

        foreach (var node in list)
        {
            if (node is not JsonObject entry
                || entry["what"]?.GetValue<string>() is not { } what
                || !DateTime.TryParse(entry["at"]?.GetValue<string>(), null, DateTimeStyles.RoundtripKind, out var at))
            {
                continue;
            }

            Guid? by = Guid.TryParse(entry["by"]?.GetValue<string>(), out var parsed) ? parsed : null;
            entries.Add(new HistoryEntry(at.ToUniversalTime(), by, what, entry["why"]?.GetValue<string>(),
                entry["via"]?.GetValue<string>()));
        }

        return entries;
    }

    /// <summary>
    /// When the row last became a Trainee: its latest grant as Trainee or change down to Trainee. Promotion counts
    /// tickets and days from here, so a Staff demotion or a fresh grant starts the count again. The grant time when
    /// the history doesn't say.
    /// </summary>
    public static DateTime TraineeSince(WolfgateMentor row)
    {
        DateTime? since = null;
        string? tier = null;
        foreach (var entry in History(row))
        {
            string? next = null;
            if (entry.What.StartsWith("granted ", StringComparison.Ordinal))
            {
                next = entry.What["granted ".Length..];
                if (next == TierToDb(MentorTier.Trainee))
                    since = entry.At;
            }
            else if (entry.What.StartsWith("tier ", StringComparison.Ordinal))
            {
                next = entry.What["tier ".Length..];
                if (next == TierToDb(MentorTier.Trainee) && tier != next)
                    since = entry.At;
            }
            else if (entry.What == HistoryPromoted)
            {
                next = TierToDb(MentorTier.Mentor);
            }

            tier = next ?? tier;
        }

        return since ?? row.GrantedAt;
    }

    /// <summary>Whether the row's latest suspension came from a ban, which lifts by itself once the ban is over.</summary>
    public static bool SuspendedByBan(WolfgateMentor row)
    {
        var history = History(row);
        for (var i = history.Count - 1; i >= 0; i--)
        {
            if (history[i].What.StartsWith("suspended", StringComparison.Ordinal))
                return history[i].What is HistorySuspendedBan or HistorySuspendedMentorBan;
        }

        return false;
    }

    /// <summary>Whether the player was suspended when they last resigned.</summary>
    public static bool ResignedWhileSuspended(WolfgateMentor row)
    {
        var suspended = false;
        var atResign = false;
        foreach (var entry in History(row))
        {
            if (entry.What.StartsWith("suspended", StringComparison.Ordinal))
                suspended = true;
            else if (entry.What.StartsWith(HistoryRestored, StringComparison.Ordinal)
                     || entry.What == HistoryReactivated
                     || entry.What.StartsWith("granted ", StringComparison.Ordinal))
                suspended = false;
            else if (entry.What == StateResigned)
                atResign = suspended;
        }

        return atResign;
    }

    /// <summary>When the latest history entry with this text was made, or null.</summary>
    public static DateTime? LastEntryTime(WolfgateMentor row, string what)
    {
        var history = History(row);
        for (var i = history.Count - 1; i >= 0; i--)
        {
            if (history[i].What == what)
                return history[i].At;
        }

        return null;
    }

    /// <summary>
    /// Adds an entry to a row's history: when, who (user id, or null for the server, with the panel user's name in
    /// <paramref name="via"/>), what and why.
    /// </summary>
    public static void AddHistory(WolfgateMentor row, DateTime when, Guid? by, string what, string? why = null, string? via = null)
    {
        JsonArray list;
        try
        {
            list = JsonNode.Parse(row.History) as JsonArray ?? new JsonArray();
        }
        catch (JsonException)
        {
            list = new JsonArray();
        }

        var entry = new JsonObject
        {
            ["at"] = when.ToUniversalTime().ToString("O"),
            ["by"] = by?.ToString(),
            ["what"] = what,
        };

        if (!string.IsNullOrWhiteSpace(why))
            entry["why"] = why;

        if (!string.IsNullOrWhiteSpace(via))
            entry["via"] = via;

        list.Add(entry);
        row.History = list.ToJsonString();
    }
}
