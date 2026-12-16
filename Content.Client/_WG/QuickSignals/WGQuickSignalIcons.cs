using System.Numerics;
using Content.Shared._WG.QuickSignals;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.QuickSignals;

/// <summary>Draws a signal's glyph, a white Font Awesome icon already in the repo, tinted the signal's colour.</summary>
public static class WGQuickSignalIcons
{
    /// <summary>The signal's glyph in a square of <paramref name="size"/> virtual pixels, or null if it has none.</summary>
    public static TextureRect? Glyph(WGQuickSignalPrototype signal, float size)
    {
        if (signal.Icon is not { } icon)
            return null;

        return new TextureRect
        {
            Texture = IoCManager.Resolve<IEntityManager>().System<SpriteSystem>().Frame0(icon),
            Stretch = TextureRect.StretchMode.KeepAspectCentered,
            SetSize = new Vector2(size, size),
            Modulate = signal.Color,
            HorizontalAlignment = Control.HAlignment.Center,
            VerticalAlignment = Control.VAlignment.Center,
            MouseFilter = Control.MouseFilterMode.Ignore,
        };
    }
}
