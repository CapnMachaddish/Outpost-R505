using System.Linq;
using Content.Client._WG.FontAwesome;
using Content.Client.UserInterface.Controls;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client._WG.MentorHelp;

/// <summary>
/// A Font Awesome glyph in place of a menu bar button's texture icon. The button's own icon is hidden; the glyph takes
/// its tint each frame, so it greys, darkens and turns white with the other buttons.
/// </summary>
public sealed class WGMenuButtonGlyph : Label
{
    private TextureRect? _icon;

    private WGMenuButtonGlyph(string name, int size)
    {
        WGFontAwesome.SetIcon(this, name, size);
        HorizontalAlignment = HAlignment.Center;
        VerticalAlignment = VAlignment.Center;
        VerticalExpand = true;
        Margin = new Thickness(0, 8);
    }

    /// <summary>Puts the glyph on <paramref name="button"/>, once.</summary>
    public static void Apply(MenuButton button, string name, int size)
    {
        var root = button.ButtonRoot;
        if (root.Children.Any(c => c is WGMenuButtonGlyph))
            return;

        var glyph = new WGMenuButtonGlyph(name, size) { _icon = root.Children.OfType<TextureRect>().FirstOrDefault() };
        if (glyph._icon != null)
            glyph._icon.Visible = false;

        root.AddChild(glyph);
        glyph.SetPositionFirst();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_icon != null)
            ModulateSelfOverride = _icon.ModulateSelfOverride;
    }
}
