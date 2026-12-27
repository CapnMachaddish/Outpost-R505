using Robust.Shared.Configuration;

namespace Content.Shared._WG.Guidebook;

/// <summary>Server settings for guidebook reading totals, the visit log, ratings, page reports and page links.</summary>
[CVarDefs]
public sealed class WGGuidebookServerCVars
{
    /// <summary>
    /// The web guidebook's address, such as https://panel.example/guide/wolfgate. When set, pages get a Copy link button
    /// that copies this with ?page=EntryId. Empty hides the button.
    /// </summary>
    public static readonly CVarDef<string> WebUrl =
        CVarDef.Create("wg.guidebook.web_url", string.Empty, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Whether clients send reading time, searches that found nothing and page ratings.</summary>
    public static readonly CVarDef<bool> Signals =
        CVarDef.Create("wg.guidebook.signals", true, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Seconds between writes of the day's reading totals and missed searches to the database.</summary>
    public static readonly CVarDef<int> FlushSeconds =
        CVarDef.Create("wg.guidebook.stats_flush_seconds", 300, CVar.SERVERONLY);

    /// <summary>Whether each counted page view is also stored with its player and reading time, for the panel.</summary>
    public static readonly CVarDef<bool> VisitLog =
        CVarDef.Create("wg.guidebook.visit_log", true, CVar.SERVERONLY);

    /// <summary>Days a stored visit is kept; older ones are deleted at most once a day. 0 keeps every visit.</summary>
    public static readonly CVarDef<int> VisitLogDays =
        CVarDef.Create("wg.guidebook.visit_log_days", 90, CVar.SERVERONLY);

    /// <summary>The most page reports a player may send in a day.</summary>
    public static readonly CVarDef<int> ReportsPerDay =
        CVarDef.Create("wg.guidebook.reports_per_day", 3, CVar.SERVERONLY);
}
