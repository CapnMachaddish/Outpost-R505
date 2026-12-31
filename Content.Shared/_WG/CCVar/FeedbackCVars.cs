using Robust.Shared.Configuration;

namespace Content.Shared._WG.CCVar;

/// <summary>Settings for player bug reports and suggestions.</summary>
[CVarDefs]
public sealed class FeedbackCVars
{
    /// <summary>Whether players may send bug reports and suggestions.</summary>
    public static readonly CVarDef<bool> Enabled =
        CVarDef.Create("wg.feedback.enabled", true, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Whether a report may carry a screenshot.</summary>
    public static readonly CVarDef<bool> Screenshots =
        CVarDef.Create("wg.feedback.screenshots", true, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Seconds a player waits between two reports.</summary>
    public static readonly CVarDef<int> Cooldown =
        CVarDef.Create("wg.feedback.cooldown", 60, CVar.SERVERONLY);

    /// <summary>Most reports one player may send in a day. 0 for no limit.</summary>
    public static readonly CVarDef<int> DailyLimit =
        CVarDef.Create("wg.feedback.daily_limit", 20, CVar.SERVERONLY);

    /// <summary>How many minutes before the form was opened a report's logs start, 1 to 60.</summary>
    public static readonly CVarDef<int> LogMinutes =
        CVarDef.Create("wg.feedback.log_minutes", 10, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Whether players are offered the end of shift survey on going into cryo and on leaving.</summary>
    public static readonly CVarDef<bool> Surveys =
        CVarDef.Create("wg.feedback.surveys", true, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Set by the survey chip's Never show again button.</summary>
    public static readonly CVarDef<bool> SurveyNever =
        CVarDef.Create("wg.feedback.survey_never", false, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Whether online admins are told in chat when a report comes in.</summary>
    public static readonly CVarDef<bool> AdminNotice =
        CVarDef.Create("wg.feedback.admin_notice", true, CVar.SERVERONLY);
}
