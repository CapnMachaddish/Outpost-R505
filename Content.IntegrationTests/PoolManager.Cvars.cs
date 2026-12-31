#nullable enable
using Content.Shared.CCVar;

namespace Content.IntegrationTests;

// Partial class containing test cvars
// This could probably be merged into the main file, but I'm keeping it separate to reduce
// conflicts for forks.
public static partial class PoolManager
{
    public static readonly (string cvar, string value)[] TestCvars =
    {
        // @formatter:off
        // ES START
        (CCVars.ExcitedGroups.Name,     "true"),
        // ES END
        (CCVars.DatabaseSynchronous.Name,     "true"),
        (CCVars.DatabaseSqliteDelay.Name,     "0"),
        (CCVars.HolidaysEnabled.Name,         "false"),
        (CCVars.GameMap.Name,                 TestMap),
        (CCVars.AdminLogsQueueSendDelay.Name, "0"),
        (CCVars.NPCMaxUpdates.Name,           "999999"),
        (CCVars.GameRoleTimers.Name,          "false"),
        (CCVars.GameRoleWhitelist.Name,       "false"),
        (CCVars.GridFill.Name,                "false"),
        (CCVars.PreloadGrids.Name,            "false"),
        (CCVars.ArrivalsShuttles.Name,        "false"),
        (CCVars.EmergencyShuttleEnabled.Name, "false"),
        (CCVars.ProcgenPreload.Name,          "false"),
        (CCVars.WorldgenEnabled.Name,         "false"),
        (CCVars.GatewayGeneratorEnabled.Name, "false"),
        (CCVars.GameDummyTicker.Name, "true"),
        (CCVars.GameLobbyEnabled.Name, "false"),
        (CCVars.ConfigPresetDevelopment.Name, "false"),
        (CCVars.AdminLogsEnabled.Name, "false"),
        (CCVars.AutosaveEnabled.Name, "false"),
        (CCVars.InteractionRateLimitCount.Name, "9999999"),
        (CCVars.InteractionRateLimitPeriod.Name, "0.1"),
        (CCVars.MovementMobPushing.Name, "false"),
        (CCVars.GameLobbyDefaultPreset.Name, "secret"), // Frontier: Adventure takes ages, default to secret
        (CCVars.StaticStorageUI.Name, "true"),// Frontier: causes storage test failures
        ("wg.encounters.simulate", "false"), // WOLFGATE(Encounters): tests spawn real ships unless they turn simulation on
        ("wg.planet_site_stash", "false"), // WOLFGATE(Dormancy): tests look at a formed world's sites with nobody near
        ("wg.planet_cargo_hub_chance", "0"), // WOLFGATE(PlanetCargoHubs): a hub would take the room other tests' sites expect
        ("wg.caverns", "false"), // WOLFGATE(Caverns): tests that want a cavern turn caverns on themselves
        ("wg.coda_sites.auto_place", "false"), // WOLFGATE(CodaSites): every test with a Lattice would have the sites, a second Central among them, loading behind it
        ("wg.planet_warrants", "false"), // WOLFGATE(PlanetWarrants): warrants would spawn hunted creatures on other tests' worlds
        ("wg.net.map_scoped_grids", "false"), // WOLFGATE(NetTraffic): test maps have no viewer, and the pair waits for the client to get them
        ("wg.encounters.vote", "false"), // WOLFGATE(Encounters): a round-restart vote throws on a dummy session's join
        (CCVars.AutoVoteEnabled.Name, "false"), // WOLFGATE: a round-restart vote throws on a dummy session's join
        ("wg.startup.popups", "true"), // WOLFGATE(StartupPopups): the debug preset turns them off, and tests load that one
        ("wg.newbie.welcome", "false"), // WOLFGATE(Newbie): welcome popups would open over other tests' windows
        ("wg.lorebook.seen_edition", "1000"), // WOLFGATE(LoreBook): a new edition's lore book would open over other tests' windows
        ("wg.npc.numob", "true"), // WOLFGATE(Numob): tests run with numob on
        ("wg.npc.numob_decision_log", "true"), // WOLFGATE(Numob): tests read the mobs' decision counts
        ("wg.companies.create_hours", "0"), // WOLFGATE(Companies): test players have no playtime
        ("wolfmed.arrest_collapse_seconds", "0"), // WOLFGATE(Wolfmed): arrest tests expect the collapse at once; the collapse test turns it on
        ("wg.companies.create_fee", "0"), // WOLFGATE(Companies): tests check balances without the creation fee
        ("wg.ghost.orbit_share_seconds", "0"), // WOLFGATE(Ghost): tests read the orbit list right after changing the world
        ("wg.atmos.unattended_slowdown", "1"), // WOLFGATE(Performance): test grids have nobody near and expect full-speed atmos
        ("wg.shipyard.async_purchase", "false"), // WOLFGATE(Performance): purchase tests check the ship the moment they buy it
        ("wg.pathfinding.idle_build_seconds", "0"), // WOLFGATE(Performance): tests read a navmesh with no NPC near it soon after changing it
        ("wg.pathfinding.build_budget_ms", "0"), // WOLFGATE(Performance): how much a slow test machine builds in a tick shouldn't decide a test; the navmesh test turns it on
        ("wg.perf.round_prebuild", "false"), // WOLFGATE(RoundPrebuild): a lobby test has no use for the stations; the prebuild test turns it on
        ("wg.grid_delete_budget_ms", "0"), // WOLFGATE(Performance): tests check a removed hull is gone the tick it goes; spread deletion has its own tests
        ("wolfmed.well_body_rest_seconds", "0"), // WOLFGATE(Dormancy): tests watch bodies with no player near; WellBodyTest turns it on
        ("wolfmed.infection_slow_seconds", "5"), // WOLFGATE(Wolfmed): tests watch a corpse's infection over a few seconds of ticks
        ("wg.unstuck.auto_seconds", "0"), // WOLFGATE(Unstuck): tests put players in walls; the unstuck test turns it on
        ("wg.speech.vacuum_whisper", "false"), // WOLFGATE(Speech): test maps have no air; the vacuum speech test turns it on
        ("wg.faction_lock.record", "false"), // WOLFGATE(FactionLock): a faction spawn would lock the pooled character for later tests
        ("wg.body_rig.frames_ahead", "false"), // WOLFGATE(BodyRig): tests count ticks until a frame shows, which another thread doesn't keep to; its own tests turn it on
        (CCVars.StorageLimit.Name, "1")// Frontier: test failures with multiple storage
    };
}
