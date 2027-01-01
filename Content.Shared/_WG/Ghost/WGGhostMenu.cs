using Robust.Shared.Configuration;

namespace Content.Shared._WG.Ghost;

/// <summary>What the ghost menu does once the ghost is orbiting somebody.</summary>
public enum GhostMenuAfterWarp : byte
{
    StayOpen,
    FoldUp,
    SeparateBar,
}

/// <summary>What Next and Previous on the Now Watching bar step through.</summary>
public enum GhostMenuNext : byte
{
    ThisGroup,
    MostWatched,
    EveryoneAlive,
}

/// <summary>What the ghost menu groups people by.</summary>
public enum GhostMenuGrouping : byte
{
    Hull,
    Faction,
    Status,
    Company,
}

/// <summary>How a planet stands in the ghost menu's Places tab.</summary>
public enum GhostMenuPlanets : byte
{
    /// <summary>One line with a button for each layer.</summary>
    Buttons,

    /// <summary>One line that a click opens into a line for each layer.</summary>
    Lines,
}

/// <summary>The ghost menu's settings, all kept on the player's client.</summary>
[CVarDefs]
public sealed class WGGhostMenuCVars
{
    /// <summary>A <see cref="GhostMenuAfterWarp"/>.</summary>
    public static readonly CVarDef<int> AfterWarp =
        CVarDef.Create("wg.ghost_menu.after_warp", (int) GhostMenuAfterWarp.StayOpen, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>A <see cref="GhostMenuNext"/>.</summary>
    public static readonly CVarDef<int> Next =
        CVarDef.Create("wg.ghost_menu.next", (int) GhostMenuNext.ThisGroup, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>A <see cref="GhostMenuGrouping"/>, the one last picked.</summary>
    public static readonly CVarDef<int> Grouping =
        CVarDef.Create("wg.ghost_menu.grouping", (int) GhostMenuGrouping.Hull, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>The pin that keeps the menu open after a warp when it would fold up.</summary>
    public static readonly CVarDef<bool> KeepOpen =
        CVarDef.Create("wg.ghost_menu.keep_open", false, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>A <see cref="GhostMenuPlanets"/>.</summary>
    public static readonly CVarDef<int> Planets =
        CVarDef.Create("wg.ghost_menu.planets", (int) GhostMenuPlanets.Buttons, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>How large the menu's text is, as a share of its default size.</summary>
    public static readonly CVarDef<float> TextScale =
        CVarDef.Create("wg.ghost_menu.text_scale", 1f, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>How large the icon of an entry is, in virtual pixels.</summary>
    public static readonly CVarDef<int> IconSize =
        CVarDef.Create("wg.ghost_menu.icon_size", 28, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>The space over and under the text of an entry, in virtual pixels.</summary>
    public static readonly CVarDef<int> Spacing =
        CVarDef.Create("wg.ghost_menu.spacing", 3, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>How many entries of the list stand side by side. The wide table is only there with one.</summary>
    public static readonly CVarDef<int> ListColumns =
        CVarDef.Create("wg.ghost_menu.list_columns", 1, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>The columns of the wide table in order, by name, split by commas. Empty for the default ones.</summary>
    public static readonly CVarDef<string> TableColumns =
        CVarDef.Create("wg.ghost_menu.table_columns", string.Empty, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Where the dock was dragged to, in virtual pixels. Below 0 is its place at the left edge.</summary>
    public static readonly CVarDef<float> DockX =
        CVarDef.Create("wg.ghost_menu.dock_x", -1f, CVar.CLIENTONLY | CVar.ARCHIVE);

    public static readonly CVarDef<float> DockY =
        CVarDef.Create("wg.ghost_menu.dock_y", -1f, CVar.CLIENTONLY | CVar.ARCHIVE);
}
