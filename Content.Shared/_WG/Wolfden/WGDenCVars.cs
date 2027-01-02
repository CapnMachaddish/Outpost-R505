using Content.Shared._WG.Dials;
using Robust.Shared.Configuration;

namespace Content.Shared._WG.Wolfden;

/// <summary>Settings of Wolfden, the colony server.</summary>
[CVarDefs]
public sealed class WGDenCVars
{
    private const string HomeDials = "den-homes";
    private const string EventDials = "den-events";

    /// <summary>Whether this server has a hub. It needs <c>wg.shards.enabled</c>.</summary>
    public static readonly CVarDef<bool> Enabled =
        CVarDef.Create("wg.den.enabled", false, CVar.SERVERONLY);

    /// <summary>The season's number. The middle of the hub and what has become of its stone belong to it.</summary>
    public static readonly CVarDef<int> Season =
        CVarDef.Create("wg.den.season", 1, CVar.SERVERONLY);

    /// <summary>The number everything beyond the middle of the next hub comes from. 0 takes a new one each time.</summary>
    public static readonly CVarDef<int> HubNumber =
        CVarDef.Create("wg.den.hub_number", 0, CVar.SERVERONLY);

    /// <summary>What the next hub is, as the id of a <c>wgHubForm</c>. Empty leaves it to the number.</summary>
    public static readonly CVarDef<string> HubForm =
        CVarDef.Create("wg.den.hub_form", "", CVar.SERVERONLY);

    /// <summary>Who lives in the next hub: Residents, Few or PlayersOnly. Empty leaves it to the number.</summary>
    public static readonly CVarDef<string> HubFolk =
        CVarDef.Create("wg.den.hub_folk", "", CVar.SERVERONLY);

    /// <summary>Hours until the land around a home is made anew, the next time somebody comes home. 0 leaves it.</summary>
    [WGDial(HomeDials, Min = 0, Max = 1000)]
    public static readonly CVarDef<float> ResetHours =
        CVarDef.Create("wg.den.reset_hours", 12f, CVar.SERVERONLY);

    /// <summary>About how many minutes pass in a zone with people in it until something happens. 0 leaves it to gamemasters.</summary>
    [WGDial(EventDials, Min = 0, Max = 1440)]
    public static readonly CVarDef<float> EventMinutes =
        CVarDef.Create("wg.den.event_minutes", 40f, CVar.SERVERONLY);

    /// <summary>How much of what harms the stone heals in an hour.</summary>
    public static readonly CVarDef<float> StoneHeals =
        CVarDef.Create("wg.den.stone_heals", 6f, CVar.SERVERONLY);
}