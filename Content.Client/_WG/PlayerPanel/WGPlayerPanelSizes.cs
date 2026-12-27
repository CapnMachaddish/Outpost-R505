using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.PlayerPanel;

/// <summary>Every measure of the Player Panel, in layout pixels at UI scale 1. Texts are measured where they are drawn.</summary>
public static class WGPlayerPanelSizes
{
    // The window, and the widths of its columns by its own width.
    public const float Width = 1200;
    public const float Height = 720;
    public const float MinWidth = 820;
    public const float MinHeight = 480;
    public const float ListWide = 264;
    public const float ListNarrow = 224;
    public const float ListWideFrom = 1100;
    public const float RailWide = 148;
    public const float RailWideFrom = 880;
    public const float QuickWide = 184;
    public const float QuickWideFrom = 1040;
    public const float Icons = 40;

    /// <summary>The page content from which its two columns stand side by side.</summary>
    public const float TwoColumns = 560;

    // Regions.
    public const float Header = 84;
    public const float HeaderPadding = 8;
    public const float PictureWidth = 60;
    public const float PictureHeight = 68;
    public const float NameRow = 30;
    public const float StatusRow = 22;
    public const float StatusBar = 30;
    public const float PagePadding = 12;
    public const int BlockGap = 14;
    public const float QuickPadding = 8;
    public const float QuickPaddingIcons = 6;
    public const float QuickTitle = 24;

    // Parts.
    public const float Button = 28;
    public const float Key = 24;
    public const float Line = 22;
    public const float Caption = 18;
    public const float IconBox = 18;
    public const int IconGap = 4;
    public const int WideIconGap = 6;
    public const int Icon = 11;
    public const int SmallIcon = 10;
    public const int NoticeIcon = 12;
    public const float RailRow = 30;
    public const float RailEdge = 3;
    public const float ListRow = 44;
    public const float ListCaption = 20;
    public const float Filter = 22;
    public const float Flag = 14;
    public const float HealButton = 150;
    public const float KickButton = 90;
    public const float SearchMin = 160;
    public const float SearchMax = 280;
    public const float NamesMax = 160;
    public const float ToolTip = 300;

    /// <summary>The least room for a time and for a date. Both grow with the skin's mono face, which is measured.</summary>
    public const float Time = 68;
    public const float Date = 88;

    public static float ListAt(float window) => window >= ListWideFrom ? ListWide : ListNarrow;

    public static float RailAt(float window) => window >= RailWideFrom ? RailWide : Icons;

    public static float QuickAt(float window) => window >= QuickWideFrom ? QuickWide : Icons;

    /// <summary>The width of the page inside its padding: what the columns and the three lines between them leave.</summary>
    public static float PageAt(float window)
    {
        return window - ListAt(window) - RailAt(window) - QuickAt(window) - 3 - 2 * PagePadding;
    }
}
