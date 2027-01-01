using System.Linq;
using System.Text.Json.Nodes;
using Content.Shared._WG.Mentors;

namespace Content.Server._WG.Mentors;

/// <summary>What the application checks know about a player, gathered from the database.</summary>
public sealed class MentorRecord
{
    public TimeSpan Playtime;

    /// <summary>A server ban, or a role ban other than a mentor ban, in force now.</summary>
    public bool ActiveBan;

    public bool MentorBanned;

    /// <summary>When the mentor ban ends; null for a permanent one.</summary>
    public DateTime? MentorBanUntil;

    /// <summary>Bans of any kind, a Mentor Help mute included, in force at some point inside the clean-record window.</summary>
    public int RecentBans;

    /// <summary>Bans inside the window that were pardoned: no block, but a reviewer looks.</summary>
    public int PardonedBans;

    /// <summary>Notes of Medium or worse inside the window that the player can see.</summary>
    public int SeriousNotes;

    /// <summary>Minor notes inside the window that the player can see: no block, but the record isn't spotless.</summary>
    public int MinorNotes;

    /// <summary>Secret notes of any severity inside the window: never a block the player sees, always a review.</summary>
    public int SecretNotes;

    /// <summary>Whether they were on the roster before and were revoked.</summary>
    public bool RevokedBefore;

    /// <summary>Whether they left the roster by resigning while suspended.</summary>
    public bool ResignedWhileSuspended;

    /// <summary>The latest of a denial's reapply date and the end of the wait after leaving the roster.</summary>
    public DateTime? ReapplyAfter;

    /// <summary>The reason of their latest application's denial, when that is the last thing that happened to it.</summary>
    public string? DenialReason;

    /// <summary>Whether an application of theirs is waiting for review.</summary>
    public bool HasPending;
}

/// <summary>The outcome of the application checks.</summary>
public sealed class MentorEligibilityResult
{
    public readonly List<MentorBlock> Blocks = new();

    /// <summary>No blocks and nothing for a reviewer to look at: approved at once in hybrid mode.</summary>
    public bool Spotless;

    /// <summary>Why it isn't spotless, for staff reviewers, when nothing blocks it.</summary>
    public readonly List<MentorConcernLine> Concerns = new();

    public bool CanApply => Blocks.Count == 0;
}

/// <summary>How one ban stands against the clean-record window.</summary>
public enum MentorBanInWindow : byte
{
    /// <summary>Over before the window started.</summary>
    Outside,

    /// <summary>In force at some point inside the window.</summary>
    Counts,

    /// <summary>Would count, but was pardoned.</summary>
    Pardoned,
}

/// <summary>The rules for applying to be a mentor (feature plan 4.8, D1 and D2). Pure, so it is unit tested.</summary>
public static class MentorEligibility
{
    public static MentorEligibilityResult Check(MentorRecord record, float minHours, DateTime now)
    {
        var result = new MentorEligibilityResult();

        if (record.Playtime < TimeSpan.FromHours(minHours))
            result.Blocks.Add(MentorBlock.Hours);

        if (record.ActiveBan)
            result.Blocks.Add(MentorBlock.Ban);

        if (record.MentorBanned && (record.MentorBanUntil == null || record.MentorBanUntil > now))
            result.Blocks.Add(MentorBlock.MentorBan);

        if (record.RecentBans > 0 || record.SeriousNotes > 0)
            result.Blocks.Add(MentorBlock.Record);

        if (record.ReapplyAfter > now)
            result.Blocks.Add(MentorBlock.Reapply);

        Concern(result, MentorConcern.MinorNotes, record.MinorNotes);
        Concern(result, MentorConcern.SecretNotes, record.SecretNotes);
        Concern(result, MentorConcern.PardonedBans, record.PardonedBans);
        Concern(result, MentorConcern.RevokedBefore, record.RevokedBefore ? 1 : 0);
        Concern(result, MentorConcern.ResignedWhileSuspended, record.ResignedWhileSuspended ? 1 : 0);

        result.Spotless = result.CanApply && result.Concerns.Count == 0;
        return result;
    }

    private static void Concern(MentorEligibilityResult result, MentorConcern kind, int count)
    {
        if (count > 0)
            result.Concerns.Add(new MentorConcernLine { Kind = kind, Count = count });
    }

    /// <summary>
    /// Whether a ban counts against the window that starts at <paramref name="cutoff"/>: it does when it was in force
    /// at any time since then, so a long ban that ended last week counts however long ago it was placed.
    /// </summary>
    public static MentorBanInWindow InWindow(DateTime banned, DateTime? expires, DateTime? pardoned, DateTime cutoff)
    {
        var ended = pardoned is { } unban && (expires == null || unban < expires) ? unban : expires;
        if (ended != null && ended < cutoff)
            return MentorBanInWindow.Outside;

        return pardoned != null ? MentorBanInWindow.Pardoned : MentorBanInWindow.Counts;
    }

    /// <summary>The stored code of a concern, in the application's record summary.</summary>
    public static string Code(MentorConcern kind)
    {
        return kind switch
        {
            MentorConcern.MinorNotes => "minor_notes",
            MentorConcern.SecretNotes => "secret_notes",
            MentorConcern.PardonedBans => "pardoned_bans",
            MentorConcern.RevokedBefore => "revoked_before",
            _ => "resigned_while_suspended",
        };
    }

    /// <summary>Reads the concerns back from a record summary; codes it doesn't know are left out.</summary>
    public static List<MentorConcernLine> ReadConcerns(JsonNode? summary)
    {
        var concerns = new List<MentorConcernLine>();
        if (summary?["concerns"] is not JsonArray list)
            return concerns;

        foreach (var node in list)
        {
            if (node is not JsonValue value || !value.TryGetValue<string>(out var code))
                continue;

            foreach (var kind in Enum.GetValues<MentorConcern>())
            {
                if (Code(kind) != code)
                    continue;

                var count = summary[code] is JsonValue stored && stored.TryGetValue<int>(out var number) ? number : 1;
                concerns.Add(new MentorConcernLine { Kind = kind, Count = Math.Max(1, count) });
            }
        }

        return concerns;
    }

    /// <summary>The stored code of a requirement a Staff tester applied past.</summary>
    public static string Code(MentorBlock block)
    {
        return block switch
        {
            MentorBlock.Hours => "hours",
            MentorBlock.Ban => "ban",
            MentorBlock.MentorBan => "mentor_ban",
            MentorBlock.Record => "record",
            _ => "reapply",
        };
    }

    /// <summary>Whether a record summary says a Staff tester applied past the requirements.</summary>
    public static bool RequirementsSkipped(JsonNode? summary)
    {
        return summary?["requirements_skipped"] is JsonArray { Count: > 0 };
    }

    /// <summary>
    /// The record as stored with an application, for reviewers and the panel. With <paramref name="skipped"/>, the
    /// requirements it fails are stored as ones a Staff tester applied past.
    /// </summary>
    public static string Summary(MentorRecord record, MentorEligibilityResult result, bool skipped = false)
    {
        var concerns = new JsonArray();
        foreach (var code in result.Concerns.Select(c => Code(c.Kind)))
        {
            concerns.Add(code);
        }

        var summary = new JsonObject
        {
            ["hours"] = Math.Round(record.Playtime.TotalHours, 1),
            ["recent_bans"] = record.RecentBans,
            ["pardoned_bans"] = record.PardonedBans,
            ["serious_notes"] = record.SeriousNotes,
            ["minor_notes"] = record.MinorNotes,
            ["secret_notes"] = record.SecretNotes,
            ["revoked_before"] = record.RevokedBefore,
            ["resigned_while_suspended"] = record.ResignedWhileSuspended,
            ["spotless"] = result.Spotless,
            ["concerns"] = concerns,
        };

        if (skipped && result.Blocks.Count > 0)
        {
            var blocks = new JsonArray();
            foreach (var block in result.Blocks)
            {
                blocks.Add(Code(block));
            }

            summary["requirements_skipped"] = blocks;
        }

        return summary.ToJsonString();
    }

    /// <summary>Whether a Trainee has earned promotion to Mentor (D3).</summary>
    public static bool Promotable(int resolved, int rated, int helpful, TimeSpan onRoster,
        int needTickets, float needRating, int needDays)
    {
        if (resolved < needTickets || onRoster < TimeSpan.FromDays(needDays))
            return false;

        // With no ratings at all there is nothing to fall short of.
        return rated == 0 || (float) helpful / rated >= needRating;
    }
}
