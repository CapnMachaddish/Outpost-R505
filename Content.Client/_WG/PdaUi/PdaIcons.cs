using System.Numerics;
using Content.Client._WG.FontAwesome;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._WG.PdaUi;

/// <summary>
/// Window chrome glyphs from the shared Font Awesome set, as <see cref="PdaProgramIcons"/> are, so every
/// button has the same visual weight whatever its source art.
/// </summary>
public static class PdaIcons
{
    public static readonly SpriteSpecifier Home = WGFontAwesome.Sprite("house");
    public static readonly SpriteSpecifier Settings = WGFontAwesome.Sprite("gear");
    public static readonly SpriteSpecifier Info = WGFontAwesome.Sprite("circle-info");
    public static readonly SpriteSpecifier Light = WGFontAwesome.Sprite("lightbulb");
    public static readonly SpriteSpecifier Pen = WGFontAwesome.Sprite("pen-nib");
    public static readonly SpriteSpecifier Id = WGFontAwesome.Sprite("id-card");
    public static readonly SpriteSpecifier Pai = WGFontAwesome.Sprite("robot");
    public static readonly SpriteSpecifier Close = WGFontAwesome.Sprite("xmark");
    public static readonly SpriteSpecifier Clock = WGFontAwesome.Sprite("clock");
    public static readonly SpriteSpecifier Power = WGFontAwesome.Sprite("power-off");
    public static readonly SpriteSpecifier Program = WGFontAwesome.Sprite("table-list");
    public static readonly SpriteSpecifier Disk = WGFontAwesome.Sprite("hard-drive");
    public static readonly SpriteSpecifier Eject = WGFontAwesome.Sprite("eject");

    public static readonly SpriteSpecifier Logo = WGFontAwesome.Sprite("paw");

    /// <summary>Sets the sprite and scales it to fit the given square, whatever the source resolution.</summary>
    public static void Apply(AnimatedTextureRect target, SpriteSpecifier specifier, float size)
    {
        target.SetFromSpriteSpecifier(specifier);
        target.DisplayRect.Stretch = TextureRect.StretchMode.KeepCentered;

        var texture = target.DisplayRect.Texture;
        if (texture == null)
            return;

        target.DisplayRect.TextureScale = new Vector2(size / texture.Width, size / texture.Height);
    }
}
