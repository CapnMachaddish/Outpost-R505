using Robust.Shared.Configuration;

namespace Content.Shared._WG.Guidebook;

/// <summary>The player's guidebook settings and remembered state. All client-side and saved.</summary>
[CVarDefs]
public sealed class WGGuidebookSettingsCVars
{
    /// <summary>The start page that opens the home page.</summary>
    public const string StartHome = "home";

    /// <summary>The start page that reopens the last page read.</summary>
    public const string StartLast = "last";

    /// <summary>The start page the stock guidebook uses: the page left open this session, else the server's default guide.</summary>
    public const string StartDefault = "default";

    /// <summary>The smallest page text scale.</summary>
    public const float MinTextScale = 0.8f;

    /// <summary>The largest page text scale.</summary>
    public const float MaxTextScale = 1.6f;

    /// <summary>The deepest tree level the depth setting opens.</summary>
    public const int MaxTreeDepth = 3;

    /// <summary>Shows a preview of a linked page when the cursor rests on its link.</summary>
    public static readonly CVarDef<bool> HoverPreviews =
        CVarDef.Create("wg.guidebook.hover_previews", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Turns mentions of other pages' titles into links to them.</summary>
    public static readonly CVarDef<bool> AutoLinks =
        CVarDef.Create("wg.guidebook.auto_links", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Scales page body text, from <see cref="MinTextScale"/> to <see cref="MaxTextScale"/>.</summary>
    public static readonly CVarDef<float> TextScale =
        CVarDef.Create("wg.guidebook.text_scale", 1f, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>What the guidebook opens on when no page is asked for: <see cref="StartHome"/>, <see cref="StartLast"/> or <see cref="StartDefault"/>.</summary>
    public static readonly CVarDef<string> StartPage =
        CVarDef.Create("wg.guidebook.start_page", StartHome, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>The last page shown, for the <see cref="StartLast"/> start page.</summary>
    public static readonly CVarDef<string> LastPage =
        CVarDef.Create("wg.guidebook.last_page", string.Empty, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// How many levels below the top sections show when the contents are built. 0, the default, keeps every section
    /// collapsed but the path to the open page.
    /// </summary>
    public static readonly CVarDef<int> TreeDepth =
        CVarDef.Create("wg.guidebook.tree_depth", 0, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>The window's saved width; 0 uses the default size.</summary>
    public static readonly CVarDef<int> WindowWidth =
        CVarDef.Create("wg.guidebook.window_width", 0, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>The window's saved height; 0 uses the default size.</summary>
    public static readonly CVarDef<int> WindowHeight =
        CVarDef.Create("wg.guidebook.window_height", 0, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Opens the guidebook in the lobby for players with little playtime.</summary>
    public static readonly CVarDef<bool> AutoOpenNewPlayers =
        CVarDef.Create("wg.guidebook.auto_open_new", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Top-level sections left out of the contents, as comma-separated entry IDs.</summary>
    public static readonly CVarDef<string> HiddenSections =
        CVarDef.Create("wg.guidebook.hidden_sections", string.Empty, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>The recent pages list, newest first, as comma-separated entry IDs.</summary>
    public static readonly CVarDef<string> Recent =
        CVarDef.Create("wg.guidebook.recent", string.Empty, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Start-here pages already read, as comma-separated entry IDs.</summary>
    public static readonly CVarDef<string> ChecklistRead =
        CVarDef.Create("wg.guidebook.checklist_read", string.Empty, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>True once the player hid the start-here list.</summary>
    public static readonly CVarDef<bool> ChecklistDismissed =
        CVarDef.Create("wg.guidebook.checklist_dismissed", false, CVar.CLIENTONLY | CVar.ARCHIVE);
}
