using System.Numerics;
using Content.Shared.Guidebook;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Guidebook.UI;

/// <summary>A button on the guidebook's home page for one section: its icon, name and how many pages it holds.</summary>
public sealed class WGGuideHomeTile : ContainerButton
{
    /// <summary>The section this tile opens.</summary>
    public readonly ProtoId<GuideEntryPrototype> Entry;

    public WGGuideHomeTile(ProtoId<GuideEntryPrototype> entry, string name, int pages, Texture? icon)
    {
        Entry = entry;
        AddStyleClass(StyleClassButton);
        MinSize = new Vector2(220, 52);

        var row = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            Margin = new Thickness(6, 4),
        };

        if (icon != null)
        {
            row.AddChild(new TextureRect
            {
                Texture = icon,
                Stretch = TextureRect.StretchMode.KeepAspectCentered,
                SetSize = new Vector2(32, 32),
                VerticalAlignment = VAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0),
            });
        }

        var text = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            VerticalAlignment = VAlignment.Center,
            HorizontalExpand = true,
        };
        text.AddChild(new Label { Text = name, ClipText = true });
        text.AddChild(new Label
        {
            Text = Loc.GetString("wg-guide-home-tile-pages", ("count", pages)),
            FontColorOverride = Color.DarkGray,
        });
        row.AddChild(text);
        AddChild(row);
    }
}
