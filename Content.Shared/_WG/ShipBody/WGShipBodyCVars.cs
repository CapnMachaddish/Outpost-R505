using Robust.Shared.Configuration;

namespace Content.Shared._WG.ShipBody;

/// <summary>Limits for ships that move, and each player's own choices.</summary>
[CVarDefs]
public sealed class WGShipBodyCVars
{
    /// <summary>Whether ships make gestures at all.</summary>
    public static readonly CVarDef<bool> Enabled =
        CVarDef.Create("wg.ship_body.enabled", true, CVar.SERVERONLY);

    /// <summary>Whether ships breathe, flinch and move by themselves.</summary>
    public static readonly CVarDef<bool> Reflexes =
        CVarDef.Create("wg.ship_body.reflexes", true, CVar.SERVERONLY);

    /// <summary>Whether people can knock on walls and touch the ship.</summary>
    public static readonly CVarDef<bool> Touch =
        CVarDef.Create("wg.ship_body.touch", true, CVar.SERVERONLY);

    /// <summary>Gestures a ship can make at once before it has to wait.</summary>
    public static readonly CVarDef<int> Budget =
        CVarDef.Create("wg.ship_body.budget", 6, CVar.SERVERONLY);

    /// <summary>Seconds until one of them comes back.</summary>
    public static readonly CVarDef<float> Refill =
        CVarDef.Create("wg.ship_body.refill", 4f, CVar.SERVERONLY);

    /// <summary>Minutes a shushed room or ship stays quiet.</summary>
    public static readonly CVarDef<float> ShushMinutes =
        CVarDef.Create("wg.ship_body.shush_minutes", 5f, CVar.SERVERONLY);

    /// <summary>What the player sees of gestures, a <see cref="WGShipGestureView"/>.</summary>
    public static readonly CVarDef<int> View =
        CVarDef.Create("wg.ship_body.view", (int) WGShipGestureView.Full, CVar.ARCHIVE | CVar.CLIENTONLY);

    /// <summary>What the player sees of a ship moving by itself, a <see cref="WGShipReflexView"/>.</summary>
    public static readonly CVarDef<int> ReflexView =
        CVarDef.Create("wg.ship_body.reflex_view", (int) WGShipReflexView.Full, CVar.ARCHIVE | CVar.CLIENTONLY);

    /// <summary>Writes each gesture in the chat log as well.</summary>
    public static readonly CVarDef<bool> Words =
        CVarDef.Create("wg.ship_body.words", false, CVar.ARCHIVE | CVar.CLIENTONLY);

    /// <summary>How loud a ship's body is.</summary>
    public static readonly CVarDef<float> Volume =
        CVarDef.Create("wg.ship_body.volume", 0.7f, CVar.ARCHIVE | CVar.CLIENTONLY);
}

/// <summary>How a player sees gestures. Saved in their settings by number.</summary>
public enum WGShipGestureView
{
    Full = 0,

    /// <summary>One slow fade for each, and nothing shakes. Reduced motion does the same.</summary>
    SlowFades = 1,

    /// <summary>A line in chat and nothing else.</summary>
    WordsOnly = 2,
    Off = 3,
}

/// <summary>How a player sees a ship's reflexes. Saved in their settings by number.</summary>
public enum WGShipReflexView
{
    Full = 0,

    /// <summary>Half as strong and without sound.</summary>
    Quiet = 1,
    Off = 2,
}
