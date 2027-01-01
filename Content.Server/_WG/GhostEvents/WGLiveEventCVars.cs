using Robust.Shared.Configuration;

namespace Content.Server._WG.GhostEvents;

/// <summary>Server cvars for the live events ghosts see.</summary>
[CVarDefs]
public sealed class WGLiveEventCVars
{
    /// <summary>Whether live events are looked for and listed at all.</summary>
    public static readonly CVarDef<bool> Enabled =
        CVarDef.Create("wg.ghost.events", true, CVar.SERVERONLY);

    /// <summary>Seconds between two looks at where the living players are and what goes on around them.</summary>
    public static readonly CVarDef<float> SampleSeconds =
        CVarDef.Create("wg.ghost.events_sample_seconds", 5f, CVar.SERVERONLY);

    /// <summary>The most events one ghost is shown, the most urgent first.</summary>
    public static readonly CVarDef<int> Max =
        CVarDef.Create("wg.ghost.events_max", 12, CVar.SERVERONLY);

    /// <summary>The most events of one kind shown.</summary>
    public static readonly CVarDef<int> PerKind =
        CVarDef.Create("wg.ghost.events_per_kind", 3, CVar.SERVERONLY);

    /// <summary>Hits ships must land on each other before it is a fight and not a stray shot.</summary>
    public static readonly CVarDef<int> ShipFightHits =
        CVarDef.Create("wg.ghost.events_ship_fight_hits", 3, CVar.SERVERONLY);

    /// <summary>Seconds after its last hit that a ship fight is over.</summary>
    public static readonly CVarDef<float> ShipFightSeconds =
        CVarDef.Create("wg.ghost.events_ship_fight_seconds", 60f, CVar.SERVERONLY);

    /// <summary>Hits on players in one place before it is a fight on foot.</summary>
    public static readonly CVarDef<int> CombatHits =
        CVarDef.Create("wg.ghost.events_combat_hits", 6, CVar.SERVERONLY);

    /// <summary>Seconds after its last hit that a fight on foot is over.</summary>
    public static readonly CVarDef<float> CombatSeconds =
        CVarDef.Create("wg.ghost.events_combat_seconds", 30f, CVar.SERVERONLY);

    /// <summary>Living players at a planetary site before it is listed.</summary>
    public static readonly CVarDef<int> SitePeople =
        CVarDef.Create("wg.ghost.events_site_people", 1, CVar.SERVERONLY);

    /// <summary>Living players aboard a station or outpost before it is listed.</summary>
    public static readonly CVarDef<int> StationPeople =
        CVarDef.Create("wg.ghost.events_station_people", 3, CVar.SERVERONLY);

    /// <summary>Living players close together that make a gathering.</summary>
    public static readonly CVarDef<int> GatheringPeople =
        CVarDef.Create("wg.ghost.events_gathering_people", 8, CVar.SERVERONLY);

    /// <summary>How close together they must be, in metres from the one in the middle.</summary>
    public static readonly CVarDef<float> GatheringRange =
        CVarDef.Create("wg.ghost.events_gathering_range", 8f, CVar.SERVERONLY);

    /// <summary>The closing speed, in metres a second, from which a collision is a ship crash.</summary>
    public static readonly CVarDef<float> CrashSpeed =
        CVarDef.Create("wg.ghost.events_crash_speed", 15f, CVar.SERVERONLY);

    /// <summary>Seconds a ghost's ping stays listed.</summary>
    public static readonly CVarDef<float> PingSeconds =
        CVarDef.Create("wg.ghost.ping_seconds", 90f, CVar.SERVERONLY);

    /// <summary>Seconds a ghost waits between two pings.</summary>
    public static readonly CVarDef<float> PingCooldown =
        CVarDef.Create("wg.ghost.ping_cooldown", 30f, CVar.SERVERONLY);

    /// <summary>The most pings up at once, of all ghosts. No more than <see cref="PerKind"/> are ever shown.</summary>
    public static readonly CVarDef<int> PingMax =
        CVarDef.Create("wg.ghost.ping_max", 3, CVar.SERVERONLY);
}
