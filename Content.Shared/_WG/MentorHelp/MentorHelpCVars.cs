using Robust.Shared.Configuration;

namespace Content.Shared._WG.MentorHelp;

/// <summary>Settings for Mentor Help tickets.</summary>
[CVarDefs]
public sealed class MentorHelpCVars
{
    /// <summary>Seconds a player waits between opening two tickets.</summary>
    public static readonly CVarDef<int> TicketCooldown =
        CVarDef.Create("wg.mentor.ticket_cooldown", 30, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Minutes an unclaimed ticket waits before it is offered to staff as a Gameplay ahelp.</summary>
    public static readonly CVarDef<float> FallbackMinutes =
        CVarDef.Create("wg.mentor.fallback_minutes", 5f, CVar.SERVERONLY);

    /// <summary>Minutes without a message after which a ticket closes.</summary>
    public static readonly CVarDef<float> IdleCloseMinutes =
        CVarDef.Create("wg.mentor.idle_close_minutes", 20f, CVar.SERVERONLY);

    /// <summary>Discord webhook that gets a one-way copy of ticket lines. Empty turns it off.</summary>
    public static readonly CVarDef<string> DiscordWebhook =
        CVarDef.Create("wg.mentor.discord_webhook", string.Empty, CVar.SERVERONLY | CVar.CONFIDENTIAL);

    /// <summary>Whether this responder hears a sound for a new question or message in the queue.</summary>
    public static readonly CVarDef<bool> Sound =
        CVarDef.Create("wg.mentor.sound", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Whether askers see this member of Staff as "Staff" beside their replies, rather than as a Mentor.</summary>
    public static readonly CVarDef<bool> ShowStaff =
        CVarDef.Create("wg.mentor.show_staff", false, CVar.CLIENT | CVar.REPLICATED | CVar.ARCHIVE);

    /// <summary>Days a ticket's transcript is kept before its text is deleted. 0 keeps it for good.</summary>
    public static readonly CVarDef<int> TranscriptDays =
        CVarDef.Create("wg.mentor.transcript_days", 180, CVar.SERVERONLY);

    /// <summary>
    /// Minutes a claimer may leave the player waiting for a reply before the claim lapses and the question goes back
    /// to the queue. 0 never lapses.
    /// </summary>
    public static readonly CVarDef<float> ClaimMinutes =
        CVarDef.Create("wg.mentor.claim_minutes", 10f, CVar.SERVERONLY);

    /// <summary>Seconds over which a player's Mentor Help requests (questions, replies, actions) are counted.</summary>
    public static readonly CVarDef<float> RateLimitPeriod =
        CVarDef.Create("wg.mentor.rate_limit_period", 10f, CVar.SERVERONLY);

    /// <summary>Mentor Help requests a player may make in <see cref="RateLimitPeriod"/>; staff aren't limited.</summary>
    public static readonly CVarDef<int> RateLimitCount =
        CVarDef.Create("wg.mentor.rate_limit_count", 10, CVar.SERVERONLY);

    /// <summary>Seconds over which typing marks and refreshes are counted.</summary>
    public static readonly CVarDef<float> QuietRateLimitPeriod =
        CVarDef.Create("wg.mentor.typing_rate_limit_period", 10f, CVar.SERVERONLY);

    /// <summary>Typing marks and refreshes a player may send in <see cref="QuietRateLimitPeriod"/>.</summary>
    public static readonly CVarDef<int> QuietRateLimitCount =
        CVarDef.Create("wg.mentor.typing_rate_limit_count", 20, CVar.SERVERONLY);
}
