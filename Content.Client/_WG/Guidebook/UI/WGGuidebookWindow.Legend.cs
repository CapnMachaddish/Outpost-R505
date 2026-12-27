using System.Numerics;
using Content.Client._WG.Guidebook.Glossary;
using Content.Client._WG.Guidebook.Tags;
using Content.Client._WG.LoreBook;
using Content.Client.Resources;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Guidebook.UI;

public sealed partial class WGGuidebookWindow
{
    /// <summary>How wide the sample column of the home page legend is.</summary>
    private const float LegendSampleWidth = 150f;

    private readonly GridContainer _legendRows = new()
    {
        Columns = 2,
        HorizontalExpand = true,
        HSeparationOverride = 10,
        VSeparationOverride = 2,
        Margin = new Thickness(0, 4, 0, 10),
    };

    /// <summary>The legend at the bottom of the home page, which explains the coloured marks pages use.</summary>
    public BoxContainer HomeLegend { get; } = new()
    {
        Orientation = BoxContainer.LayoutOrientation.Vertical,
        HorizontalExpand = true,
    };

    /// <summary>
    /// Adds a row to the home page legend: a sample of the mark as pages draw it, and a sentence on what it does.
    /// Rows show in the order added.
    /// </summary>
    public void AddLegendRow(Control sample, string description)
    {
        sample.MinWidth = Math.Max(sample.MinWidth, LegendSampleWidth);
        sample.VerticalAlignment = VAlignment.Top;
        _legendRows.AddChild(sample);

        var text = new RichTextLabel { HorizontalExpand = true, VerticalAlignment = VAlignment.Top };
        text.SetMessage(description, Color.LightGray);
        _legendRows.AddChild(text);
    }

    /// <summary>Adds a legend row whose sample is a word in a colour.</summary>
    public void AddLegendRow(string sample, Color color, string description)
    {
        AddLegendRow(new Label { Text = sample, FontColorOverride = color }, description);
    }

    /// <summary>Adds the legend to the home page with the marks this module draws.</summary>
    private void InitLegend()
    {
        HomeLegend.AddChild(HomeHeading("wg-guide-legend-title"));
        HomeLegend.AddChild(_legendRows);
        HomeHost.AddChild(HomeLegend);

        AddLegendRow(Loc.GetString("wg-guide-legend-term"), WGTermTag.TermColor,
            Loc.GetString("wg-guide-legend-term-desc"));
        AddLegendRow(Loc.GetString("wg-guide-legend-page-link"), WGGuideFooterLink.LinkColor,
            Loc.GetString("wg-guide-legend-page-link-desc"));
        AddLegendRow(LoreLinkSample(), Loc.GetString("wg-guide-legend-lore-link-desc"));
        AddLegendRow(Loc.GetString("wg-guide-legend-card-link"), WGGuideFooterLink.LinkColor,
            Loc.GetString("wg-guide-legend-card-link-desc"));
        AddLegendRow(CalloutSample("wg-guidebook-callout-tip", Callout.TipColor), Loc.GetString("wg-guide-legend-tip-desc"));
        AddLegendRow(CalloutSample("wg-guidebook-callout-warning", Callout.WarningColor), Loc.GetString("wg-guide-legend-warning-desc"));
        AddLegendRow(CalloutSample("wg-guidebook-callout-note", Callout.NoteColor), Loc.GetString("wg-guide-legend-note-desc"));
    }

    /// <summary>A lore link as pages draw it: the book icon and a gold word.</summary>
    private Control LoreLinkSample()
    {
        var box = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal };
        box.AddChild(new TextureRect
        {
            Texture = _settingsResCache.GetTexture(WGLoreBookSystem.IconPath),
            TextureScale = new Vector2(0.25f, 0.25f),
            Stretch = TextureRect.StretchMode.KeepCentered,
            ModulateSelfOverride = WGLoreBookWindow.Gold,
            VerticalAlignment = VAlignment.Center,
            Margin = new Thickness(0, 0, 3, 0),
        });
        box.AddChild(new Label
        {
            Text = Loc.GetString("wg-guide-legend-lore-link"),
            FontColorOverride = WGLoreBookWindow.Gold,
            VerticalAlignment = VAlignment.Center,
        });
        return box;
    }

    /// <summary>A callout's label beside a bar in its edge colour.</summary>
    private static Control CalloutSample(string label, Color color)
    {
        var box = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal };
        box.AddChild(new PanelContainer
        {
            MinWidth = 4,
            VerticalExpand = true,
            Margin = new Thickness(0, 0, 6, 0),
            PanelOverride = new StyleBoxFlat { BackgroundColor = color },
        });
        box.AddChild(new Label
        {
            Text = Loc.GetString(label),
            FontColorOverride = color,
            StyleClasses = { "LabelKeyText" },
        });
        return box;
    }
}
