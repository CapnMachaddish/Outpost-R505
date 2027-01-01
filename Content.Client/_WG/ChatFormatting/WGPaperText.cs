using Content.Shared._WG.ChatFormatting;
using Robust.Shared.Configuration;

namespace Content.Client._WG.ChatFormatting;

/// <summary>Written paper's text as the paper window draws it, under the server's limits for styled text.</summary>
public static class WGPaperText
{
    /// <summary>The markup of a page with its gradients and effects ready to draw; see <see cref="WGPaperStyle"/>.</summary>
    public static string Markup(string typed)
    {
        var cfg = IoCManager.Resolve<IConfigurationManager>();
        var letters = cfg.GetCVar(WGChatStyleCVars.Motion) ? cfg.GetCVar(WGChatStyleCVars.MotionLetters) : 0;
        return WGPaperStyle.Markup(typed, letters, cfg.GetCVar(WGChatStyleCVars.Enabled));
    }
}
