using Robust.Shared.Configuration;

namespace Content.Shared._WG.QuickSignals;

/// <summary>Quick signal limits for the server and each player's own choices.</summary>
[CVarDefs]
public sealed class WGQuickSignalCVars
{
    /// <summary>Whether anyone can send quick signals.</summary>
    public static readonly CVarDef<bool> Enabled =
        CVarDef.Create("wg.quick_signals.enabled", true, CVar.SERVERONLY);

    /// <summary>Seconds a player waits between two signals.</summary>
    public static readonly CVarDef<float> Cooldown =
        CVarDef.Create("wg.quick_signals.cooldown", 5f, CVar.SERVERONLY);

    /// <summary>The most signals one player can send in any minute.</summary>
    public static readonly CVarDef<int> PerMinute =
        CVarDef.Create("wg.quick_signals.per_minute", 10, CVar.SERVERONLY);

    /// <summary>The most strangers a signal reaches, nearest first; crewmates don't count. 0 for no limit.</summary>
    public static readonly CVarDef<int> Reach =
        CVarDef.Create("wg.quick_signals.reach", 10, CVar.SERVERONLY);

    /// <summary>The same for an urgent signal.</summary>
    public static readonly CVarDef<int> UrgentReach =
        CVarDef.Create("wg.quick_signals.urgent_reach", 25, CVar.SERVERONLY);

    /// <summary>Whether the player is sent other people's signals at all; replicated so the server skips them.</summary>
    public static readonly CVarDef<bool> Receive =
        CVarDef.Create("wg.quick_signals.receive", true, CVar.CLIENT | CVar.ARCHIVE | CVar.REPLICATED);

    /// <summary>Where notices go, a <see cref="WGQuickSignalPlace"/>.</summary>
    public static readonly CVarDef<int> Place =
        CVarDef.Create("wg.quick_signals.place", (int) WGQuickSignalPlace.Top, CVar.ARCHIVE | CVar.CLIENTONLY);

    /// <summary>Plays a tone with each notice.</summary>
    public static readonly CVarDef<bool> Sound =
        CVarDef.Create("wg.quick_signals.sound", true, CVar.ARCHIVE | CVar.CLIENTONLY);

    /// <summary>Writes other people's signals in the chat log as well.</summary>
    public static readonly CVarDef<bool> Chat =
        CVarDef.Create("wg.quick_signals.chat", true, CVar.ARCHIVE | CVar.CLIENTONLY);
}

/// <summary>Where on the screen quick signal notices go. Saved in the player's settings by number.</summary>
public enum WGQuickSignalPlace
{
    /// <summary>The top centre, under any announcement.</summary>
    Top = 0,

    /// <summary>Above the hands, belt and bag.</summary>
    Hands = 1,

    /// <summary>Beside the chat.</summary>
    Chat = 2,
}
