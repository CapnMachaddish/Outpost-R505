using System.Numerics;
using Content.Client._WG.Stylesheets;
using Content.Client.UserInterface.Controls;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._WG.UserInterface.WindowHeader;

/// <summary>
/// Fits the title bar buttons of FancyWindow and DefaultWindow (close, help, pop-out) inside the header strip, with
/// an even gap above and below. Their textures are 22 px, as tall as the strip's whole inner band or taller.
/// </summary>
public static class WGWindowHeaderButtons
{
    public const float ButtonSize = 15;
    public const float Gap = 2;

    /// <summary>Sizes every button in <paramref name="row"/>, the header row holding the window's close button.</summary>
    public static void Fit(BaseWindow window, Control row)
    {
        float bottomInset;
        if (window is DefaultWindow && row.Parent is PanelContainer)
            bottomInset = 0; // The header panel's own content margins already clear its border lines.
        else if (window is FancyWindow && row.Parent is not PanelContainer)
            bottomInset = StyleWolfgate.HeaderInsetBottom; // The row overlays the strip, down to its bottom edge.
        else
            return;

        foreach (var child in row.Children)
        {
            if (child is not TextureButton button)
                continue;

            button.SetSize = new Vector2(ButtonSize, ButtonSize);
            button.Margin = new Thickness(button.Margin.Left, Gap, button.Margin.Right, Gap + bottomInset);
        }
    }
}
