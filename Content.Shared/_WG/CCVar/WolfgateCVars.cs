using Robust.Shared.Configuration;

namespace Content.Shared._WG.CCVar;

/// <summary>
/// Wolfgate settings.
/// </summary>
[CVarDefs]
public sealed class WolfgateCVars
{
    /// <summary>
    /// Which Wolfgate UI skin the client draws. Matches a <c>WolfgateSkin</c> id: "WolfgateRetro", the default, is the
    /// Aphelion cassette-futurism look and "Wolfgate" the hyper-futurist one. Changing it restyles the client
    /// immediately. Keep the default in step with <c>WolfgateSkins.Default</c>.
    /// </summary>
    public static readonly CVarDef<string> UiStyle =
        CVarDef.Create("wg.ui_style", "WolfgateRetro", CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Enters the cockpit by itself when the shuttle console is opened while buckled into a seat.
    /// </summary>
    public static readonly CVarDef<bool> CockpitAutoEnter =
        CVarDef.Create("wg.cockpit_auto_enter", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// The MFD page the cockpit last showed, as its page key. Empty or unknown means the NAV page.
    /// </summary>
    public static readonly CVarDef<string> CockpitMfdPage =
        CVarDef.Create("wg.cockpit_mfd_page", string.Empty, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Whether the cockpit was left with the MFD and the world view swapped.
    /// </summary>
    public static readonly CVarDef<bool> CockpitMfdSwapped =
        CVarDef.Create("wg.cockpit_mfd_swapped", false, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Whether the cockpit was left with the MFD expanded to an even split.
    /// </summary>
    public static readonly CVarDef<bool> CockpitMfdExpanded =
        CVarDef.Create("wg.cockpit_mfd_expanded", false, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Whether the cockpit was left with the MFD maximised over the world view.
    /// </summary>
    public static readonly CVarDef<bool> CockpitMfdMaximised =
        CVarDef.Create("wg.cockpit_mfd_maximised", false, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Server-wide switch for all adult features, including existing anatomy.</summary>
    public static readonly CVarDef<bool> IntimacyNsfwEnabled =
        CVarDef.Create("wg.intimacy_nsfw_enabled", true, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Private interaction sessions for consenting adults.</summary>
    public static readonly CVarDef<bool> IntimacyEnabled =
        CVarDef.Create("wg.intimacy_enabled", false, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Enable contextual posture controls, facing and private motion during interactions.</summary>
    public static readonly CVarDef<bool> IntimacyPositions =
        CVarDef.Create("wg.intimacy_positions", false, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Enable character-specific interaction settings and finite fluid reserves.</summary>
    public static readonly CVarDef<bool> IntimacyPhysiology =
        CVarDef.Create("wg.intimacy_physiology", false, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Enable reactions features within adult interactions.</summary>
    public static readonly CVarDef<bool> IntimacyReactions =
        CVarDef.Create("wg.intimacy_reactions", false, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Enable species features within adult interactions.</summary>
    public static readonly CVarDef<bool> IntimacySpecies =
        CVarDef.Create("wg.intimacy_species", false, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Enable pairing features within adult interactions.</summary>
    public static readonly CVarDef<bool> IntimacyPairing =
        CVarDef.Create("wg.intimacy_pairing", false, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Enable continuity features within adult interactions.</summary>
    public static readonly CVarDef<bool> IntimacyContinuity =
        CVarDef.Create("wg.intimacy_continuity", false, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Interaction equipment, personal crafting and keyed accessories.</summary>
    public static readonly CVarDef<bool> IntimacyEquipment =
        CVarDef.Create("wg.intimacy_equipment", false, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Allow eligible adults to access the private vending catalogue.</summary>
    public static readonly CVarDef<bool> IntimacyLustVendor =
        CVarDef.Create("wg.intimacy_lust_vendor", false, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Shared prerequisites for the Lust vendor.</summary>
    public static bool AllowsLustVendor(IConfigurationManager cfg) =>
        AllowsAnatomy(cfg) && cfg.GetCVar(IntimacyEnabled) && cfg.GetCVar(IntimacyLustVendor);

    /// <summary>Enable optional bladder simulation and release.</summary>
    public static readonly CVarDef<bool> IntimacyUrinationEnabled =
        CVarDef.Create("wg.intimacy_urination_enabled", false, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Require the same gates as physical interaction fluids.</summary>
    public static bool AllowsUrination(IConfigurationManager cfg) =>
        AllowsClimax(cfg) && cfg.GetCVar(IntimacyFluids) && cfg.GetCVar(IntimacyUrinationEnabled);

    /// <summary>Enable periodic, separately opted-in public spills.</summary>
    public static readonly CVarDef<bool> IntimacyLeaks =
        CVarDef.Create("wg.intimacy_leaks", false, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Allow optional aphrodisiac effects for consenting adults.</summary>
    public static readonly CVarDef<bool> IntimacyAphrodisiacsEnabled =
        CVarDef.Create("wg.intimacy_aphrodisiacs_enabled", false, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Shared prerequisites for mixing and using aphrodisiacs.</summary>
    public static bool AllowsAphrodisiacs(IConfigurationManager cfg)
    {
        return AllowsAnatomy(cfg) && cfg.GetCVar(IntimacyEnabled) && cfg.GetCVar(IntimacyAphrodisiacsEnabled);
    }

    /// <summary>Allow climax and ejaculation within an active interaction.</summary>
    public static readonly CVarDef<bool> IntimacyClimaxEnabled =
        CVarDef.Create("wg.intimacy_climax_enabled", false, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Seconds at maximum during active intimate contact before automatic climax. Zero disables it.</summary>
    public static readonly CVarDef<int> IntimacyAutomaticClimaxSeconds =
        CVarDef.Create("wg.intimacy_automatic_climax_seconds", 10, CVar.SERVERONLY);

    /// <summary>Allow consenting players to handle physical fluid deposits.</summary>
    public static readonly CVarDef<bool> IntimacyFluids =
        CVarDef.Create("wg.intimacy_fluids", false, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Allow opt-in temporary attachment during a confirmed internal climax.</summary>
    public static readonly CVarDef<bool> IntimacyKnottingEnabled =
        CVarDef.Create("wg.intimacy_knotting_enabled", false, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Attachment duration in seconds, limited to 1 through 300.</summary>
    public static readonly CVarDef<int> IntimacyKnottingSeconds =
        CVarDef.Create("wg.intimacy_knotting_seconds", 30, CVar.SERVERONLY);

    /// <summary>Shared prerequisites for all climax outcomes.</summary>
    public static bool AllowsClimax(IConfigurationManager cfg)
    {
        return AllowsAnatomy(cfg) && cfg.GetCVar(IntimacyEnabled) && cfg.GetCVar(IntimacyClimaxEnabled);
    }

    /// <summary>Allow mutually confirmed, round-local pregnancies.</summary>
    public static readonly CVarDef<bool> IntimacyReproductionEnabled =
        CVarDef.Create("wg.intimacy_reproduction_enabled", false, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Allow a recipient to choose egg laying instead of a regular pregnancy.</summary>
    public static readonly CVarDef<bool> IntimacyOvipositionEnabled =
        CVarDef.Create("wg.intimacy_oviposition_enabled", false, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Delay before the first egg, in minutes (1 to 1440).</summary>
    public static readonly CVarDef<int> IntimacyEggDelayMinutes =
        CVarDef.Create("wg.intimacy_egg_delay_minutes", 5, CVar.SERVERONLY);

    /// <summary>The most eggs a character can choose to have in a clutch (1 to 24).</summary>
    public static readonly CVarDef<int> IntimacyEggMax =
        CVarDef.Create("wg.intimacy_egg_max", 12, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Seconds between consecutive eggs (1 to 3600).</summary>
    public static readonly CVarDef<int> IntimacyEggIntervalSeconds =
        CVarDef.Create("wg.intimacy_egg_interval_seconds", 60, CVar.SERVERONLY);

    /// <summary>Minutes per pregnancy stage, clamped to 1 through 1440.</summary>
    public static readonly CVarDef<int> IntimacyPregnancyStageMinutes =
        CVarDef.Create("wg.intimacy_pregnancy_stage_minutes", 15, CVar.SERVERONLY);

    /// <summary>Allow metabolic, movement and stamina changes and optional symptoms.</summary>
    public static readonly CVarDef<bool> IntimacyPregnancyEffects =
        CVarDef.Create("wg.intimacy_pregnancy_effects", true, CVar.SERVER | CVar.REPLICATED);

    /// <summary>Allow the stage overlay for the owner and any opted-in viewers.</summary>
    public static readonly CVarDef<bool> IntimacyPregnancyVisuals =
        CVarDef.Create("wg.intimacy_pregnancy_visuals", true, CVar.SERVER | CVar.REPLICATED);

    /// <summary>All server switches required for reproduction.</summary>
    public static bool AllowsReproduction(IConfigurationManager cfg)
    {
        return AllowsClimax(cfg) && cfg.GetCVar(IntimacyReproductionEnabled);
    }

    /// <summary>Both server switches must allow anatomy.</summary>
    public static bool AllowsAnatomy(IConfigurationManager cfg)
    {
        return cfg.GetCVar(IntimacyNsfwEnabled) && cfg.GetCVar(AnatomyEnabled);
    }

    /// <summary>
    /// Kill switch for the anatomy system. When false every anatomy gate fails and every anatomy UI is hidden.
    /// </summary>
    public static readonly CVarDef<bool> AnatomyEnabled =
        CVarDef.Create("wg.anatomy_enabled", true, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    /// Version of the adult content notice this client has acknowledged; 0 means never.
    /// </summary>
    public static readonly CVarDef<int> AnatomyNoticeSeen =
        CVarDef.Create("wg.anatomy_notice_seen", 0, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Shows the title bar button that pops in-game windows out into their own OS window.
    /// </summary>
    public static readonly CVarDef<bool> WindowPopout =
        CVarDef.Create("wg.ui_window_popout", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Whether radar screens label their contacts. Set by the IFF toggle on any radar and shared by all of them.
    /// </summary>
    public static readonly CVarDef<bool> RadarShowIff =
        CVarDef.Create("wg.radar_show_iff", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Whether radar labels carry their detail lines. Set by the detailed IFF toggle on any radar.
    /// </summary>
    public static readonly CVarDef<bool> RadarShowIffDetailed =
        CVarDef.Create("wg.radar_show_iff_detailed", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// The radar's bearing marks: 0 at the edge, 1 as a ring, 2 off.
    /// </summary>
    public static readonly CVarDef<int> RadarAzimuth =
        CVarDef.Create("wg.radar_azimuth", 0, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Whether scrolling on a radar zooms toward the cursor instead of the screen centre.
    /// </summary>
    public static readonly CVarDef<bool> RadarZoomToMouse =
        CVarDef.Create("wg.radar_zoom_to_mouse", false, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// With smart radar tags, every contact on the scope shows its name; the cursor's lens then only adds details.
    /// </summary>
    public static readonly CVarDef<bool> RadarAllNames =
        CVarDef.Create("wg.radar_all_names", false, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Smart radar tags: quiet by default, every tag and its details round the cursor, overlapping tags stacked. Off,
    /// every tag sits whole by its contact as it always did.
    /// </summary>
    public static readonly CVarDef<bool> RadarSmartTags =
        CVarDef.Create("wg.radar_smart_tags", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Radar contacts show as icons alone: no name or crowd count unless revealed by the cursor or the all-names toggle.</summary>
    public static readonly CVarDef<bool> RadarIconsOnly =
        CVarDef.Create("wg.radar_icons_only", false, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Hovering the radar reveals tags: the lens round the cursor, or with icons only, the contact under it.</summary>
    public static readonly CVarDef<bool> RadarHoverReveal =
        CVarDef.Create("wg.radar_hover_reveal", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// The player's chat tabs: <c>name=channel,channel</c> entries separated by <c>|</c>, with <c>*</c> for every
    /// channel. Empty means the default tabs.
    /// </summary>
    public static readonly CVarDef<string> ChatTabs =
        CVarDef.Create("wg.chat_tabs", string.Empty, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Whether saved chat tabs have had the Subtle channel added to an old default Local tab, done once.</summary>
    public static readonly CVarDef<bool> ChatTabsSubtleAdded =
        CVarDef.Create("wg.chat_tabs_subtle_added", false, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Whether saved chat tabs that show LOOC have had the SOOC channel added, done once.</summary>
    public static readonly CVarDef<bool> ChatTabsSubtleOocAdded =
        CVarDef.Create("wg.chat_tabs_subtle_ooc_added", false, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Whether saved chat tabs on every channel have had OOC taken off, as the default All tab has, done once.</summary>
    public static readonly CVarDef<bool> ChatTabsAllOocRemoved =
        CVarDef.Create("wg.chat_tabs_all_ooc_removed", false, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Whether saved chat tabs that show OOC have had the Discord OOC channel added, done once.</summary>
    public static readonly CVarDef<bool> ChatTabsDiscordOocAdded =
        CVarDef.Create("wg.chat_tabs_discord_ooc_added", false, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Comma separated entity prototype ids starred in the spawn menu's Favourites folder.
    /// </summary>
    public static readonly CVarDef<string> SpawnFavourites =
        CVarDef.Create("wg.spawn_favourites", string.Empty, CVar.CLIENTONLY | CVar.ARCHIVE);
}
