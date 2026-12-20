using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Guidebook.UI;

/// <summary>
/// One page in a guidebook list such as the favourites: an optional icon or mark, the page name as a link, and
/// optional buttons after it.
/// </summary>
public sealed class WGGuideAccountPageRow : BoxContainer
{
    /// <summary>The entry this row opens.</summary>
    public readonly string Entry;

    public WGGuideAccountPageRow(string entry, string name, Texture? icon, Action opened)
    {
        Entry = entry;
        Orientation = LayoutOrientation.Horizontal;
        HorizontalExpand = true;
        Margin = new Thickness(2, 1);

        if (icon != null)
        {
            AddChild(new TextureRect
            {
                Texture = icon,
                Stretch = TextureRect.StretchMode.KeepAspectCentered,
                SetSize = new Vector2(16, 16),
                VerticalAlignment = VAlignment.Center,
                Margin = new Thickness(0, 0, 4, 0),
            });
        }

        AddChild(new WGGuideFooterLink(name, opened)
        {
            HorizontalExpand = true,
            VerticalAlignment = VAlignment.Center,
        });
    }

    /// <summary>Adds a coloured label before the name, such as a page's New or Updated mark.</summary>
    public void AddTag(string text, Color color)
    {
        var tag = new Label
        {
            Text = text,
            FontColorOverride = color,
            VerticalAlignment = VAlignment.Center,
            Margin = new Thickness(0, 0, 6, 0),
        };
        AddChild(tag);
        tag.SetPositionInParent(0);
    }

    /// <summary>Adds a small button after the name.</summary>
    public Button AddButton(string text, string tooltip, Action pressed)
    {
        var button = new Button
        {
            Text = text,
            ToolTip = tooltip,
            StyleClasses = { "OpenBoth" },
            Margin = new Thickness(2, 0, 0, 0),
        };
        button.OnPressed += _ => pressed();
        AddChild(button);
        return button;
    }
}
