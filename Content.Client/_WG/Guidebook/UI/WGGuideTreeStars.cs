using Content.Client._WG.FontAwesome;

namespace Content.Client._WG.Guidebook.UI;

/// <summary>What the favourite star at the end of a contents row shows.</summary>
public enum WGGuideStarState : byte
{
    Hidden,

    /// <summary>The outline star: not a favourite, cursor on the row.</summary>
    Hollow,

    /// <summary>The solid star: a favourite.</summary>
    Filled,
}

/// <summary>The rules for the contents tree's favourite stars, kept apart from the controls so they can be tested.</summary>
public static class WGGuideTreeStars
{
    /// <summary>The Font Awesome icon the stars draw.</summary>
    public const string Icon = "star";

    /// <summary>
    /// A row's star: filled for a favourite, hollow while the cursor is on the row, else hidden. Hidden until the
    /// player's data has come, since a click couldn't change anything before then.
    /// </summary>
    public static WGGuideStarState StateFor(bool loaded, bool favorite, bool hovered)
    {
        if (!loaded)
            return WGGuideStarState.Hidden;

        if (favorite)
            return WGGuideStarState.Filled;

        return hovered ? WGGuideStarState.Hollow : WGGuideStarState.Hidden;
    }

    /// <summary>The Font Awesome style a state draws in.</summary>
    public static WGFontAwesomeStyle StyleFor(WGGuideStarState state)
    {
        return state == WGGuideStarState.Filled ? WGFontAwesomeStyle.Solid : WGFontAwesomeStyle.Regular;
    }

    /// <summary>The tooltip of a star or the toolbar's favourite button: what a click will do.</summary>
    public static string TooltipKey(bool favorite)
    {
        return favorite ? "wg-guide-account-star-remove" : "wg-guide-account-star-add";
    }
}
