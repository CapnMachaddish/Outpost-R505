using System.Linq;
using Content.Client._WG.Guidebook.Layout;
using Content.Client._WG.Guidebook.UI;
using Content.Client._WG.LoreBook;
using Content.Client.UserInterface.Systems.Info;
using Content.Shared._WG.Guidebook;
using Content.Shared.Guidebook;
using Robust.Client.UserInterface;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Guidebook.Settings;

/// <summary>Parsing, formatting and choices for the guidebook settings, kept free of UI so they can be tested.</summary>
public static class WGGuideSettings
{
    /// <summary>The page text size at a scale of 1, the stock body text size.</summary>
    public const int BaseTextSize = 12;

    /// <summary>The smallest window size a saved size is raised to.</summary>
    public const int MinWindowWidth = 700;

    /// <inheritdoc cref="MinWindowWidth"/>
    public const int MinWindowHeight = 500;

    /// <summary>The largest window size a saved size is cut to.</summary>
    public const int MaxWindowSize = 4096;

    /// <summary>The text scales the guidebook's own settings window offers.</summary>
    public static readonly float[] TextScaleSteps = { 0.8f, 0.9f, 1f, 1.1f, 1.2f, 1.3f, 1.4f, 1.5f, 1.6f };

    /// <summary>The start page values, in the order the drop-downs list them.</summary>
    public static readonly string[] StartPages =
    {
        WGGuidebookSettingsCVars.StartHome,
        WGGuidebookSettingsCVars.StartLast,
        WGGuidebookSettingsCVars.StartDefault,
    };

    /// <summary>Splits a comma-separated ID list, trimming each part and dropping blanks and repeats.</summary>
    public static List<string> ParseList(string? value)
    {
        var list = new List<string>();
        if (string.IsNullOrWhiteSpace(value))
            return list;

        foreach (var part in value.Split(','))
        {
            var id = part.Trim();
            if (id.Length > 0 && !list.Contains(id))
                list.Add(id);
        }

        return list;
    }

    /// <summary>Joins IDs into the comma-separated form the list cvars hold.</summary>
    public static string FormatList(IEnumerable<string> ids)
    {
        return string.Join(",", ids.Select(id => id.Trim()).Where(id => id.Length > 0).Distinct());
    }

    /// <summary>The hidden section IDs from a cvar value that are among the known sections; unknown IDs are ignored.</summary>
    public static HashSet<string> ParseHidden(string? value, IEnumerable<string> sections)
    {
        var known = sections.ToHashSet();
        return ParseList(value).Where(known.Contains).ToHashSet();
    }

    /// <summary>A text scale clamped to the allowed range; anything unreadable is 1.</summary>
    public static float ClampTextScale(float scale)
    {
        if (float.IsNaN(scale) || float.IsInfinity(scale))
            return 1f;

        return Math.Clamp(scale, WGGuidebookSettingsCVars.MinTextScale, WGGuidebookSettingsCVars.MaxTextScale);
    }

    /// <summary>The body text font size for a text scale.</summary>
    public static int TextSize(float scale)
    {
        return (int) MathF.Round(BaseTextSize * ClampTextScale(scale));
    }

    /// <summary>
    /// The page the whole guidebook opens on when no page was asked for, or null for the home page. <paramref name="mode"/>
    /// is the start page setting; <paramref name="sessionLast"/> the page left open this session; <paramref name="savedLast"/>
    /// the last page saved across sessions; <paramref name="listed"/> says whether an ID is in the book; and
    /// <paramref name="defaultGuide"/> is the server's default guide. Unknown modes open the home page.
    /// </summary>
    public static string? ChooseStart(
        string mode,
        string? sessionLast,
        string? savedLast,
        Func<string, bool> listed,
        string defaultGuide)
    {
        switch (mode)
        {
            case WGGuidebookSettingsCVars.StartLast:
                return !string.IsNullOrEmpty(savedLast) && listed(savedLast) ? savedLast : null;
            case WGGuidebookSettingsCVars.StartDefault:
                return !string.IsNullOrEmpty(sessionLast) && listed(sessionLast) ? sessionLast : defaultGuide;
            default:
                return null;
        }
    }

    /// <summary>
    /// The top-level sections of the whole book in stock order, without lore, single rules or entries a layout hides:
    /// the same list as the window's own (<c>WGGuidebookWindow.SectionRoots</c>), for when no window has been built.
    /// </summary>
    public static List<ProtoId<GuideEntryPrototype>> StockSections(
        IPrototypeManager prototypes,
        WGLoreBookSystem lore,
        IUserInterfaceManager ui)
    {
        var entries = prototypes.EnumeratePrototypes<GuideEntryPrototype>()
            .Where(e => !lore.IsLore(e.ID))
            .ToDictionary(e => new ProtoId<GuideEntryPrototype>(e.ID), e => (GuideEntry) e);
        var coreRule = ui.GetUIController<InfoUIController>().GetCoreRuleEntry().ID;
        var shape = WGGuideTreeShape.FromChildren(entries);
        foreach (var layout in prototypes.EnumeratePrototypes<WGGuideLayoutPrototype>().OrderBy(l => l.ID, StringComparer.Ordinal))
        {
            WGGuideLayoutSystem.Apply(shape, layout);
        }

        return shape.Roots
            .Where(id => !entries[id].RuleEntry || id.Id == coreRule)
            .ToList();
    }
}
