using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;

namespace Content.Client._WG.Guidebook.UI;

/// <summary>A page name drawn as a link, coloured like the guidebook's text links, that runs an action when clicked.</summary>
public sealed class WGGuideFooterLink : Label
{
    /// <summary>The colour of a link at rest, as text links use.</summary>
    public static readonly Color LinkColor = Color.CornflowerBlue;

    /// <summary>The colour of a link under the mouse.</summary>
    public static readonly Color LinkHoverColor = Color.LightSkyBlue;

    public WGGuideFooterLink(string text, Action pressed)
    {
        Text = text;
        ClipText = true;
        FontColorOverride = LinkColor;
        MouseFilter = MouseFilterMode.Stop;
        DefaultCursorShape = CursorShape.Hand;

        OnMouseEntered += _ => FontColorOverride = LinkHoverColor;
        OnMouseExited += _ => FontColorOverride = LinkColor;
        OnKeyBindDown += args =>
        {
            if (args.Function != EngineKeyFunctions.UIClick)
                return;

            args.Handle();
            pressed();
        };
    }
}
