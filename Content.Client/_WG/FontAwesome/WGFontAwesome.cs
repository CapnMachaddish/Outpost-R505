using System.Globalization;
using System.Numerics;
using Content.Client.Resources;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.ContentPack;
using Robust.Shared.Utility;

namespace Content.Client._WG.FontAwesome;

/// <summary>A Font Awesome Free style; each has its own font and texture folder.</summary>
public enum WGFontAwesomeStyle : byte
{
    Solid,
    Regular,
    Brands,
}

/// <summary>
/// Wolfgate's one copy of Font Awesome Free: any icon as a font glyph by its name, and the icons rendered to textures
/// for places that need a texture or a <see cref="SpriteSpecifier"/>.
/// </summary>
public static class WGFontAwesome
{
    public const string SolidFont = "WGFontAwesomeSolid";
    public const string RegularFont = "WGFontAwesomeRegular";
    public const string BrandsFont = "WGFontAwesomeBrands";

    private const string FontFolder = "/Fonts/_WG/FontAwesome/";
    private const string TextureFolder = "/Textures/_WG/FontAwesome/";
    private static readonly ResPath MapPath = new($"{FontFolder}icons.txt");

    /// <summary>Icon name or alias to its glyph and the styles that have it (s, r, b).</summary>
    private static Dictionary<string, (string Glyph, string Styles)>? _icons;

    /// <summary>The glyph of icon <paramref name="name"/>, a Font Awesome name such as "house" or an alias.</summary>
    public static bool TryGetGlyph(string name, out string glyph)
    {
        if (Icons().TryGetValue(name, out var icon))
        {
            glyph = icon.Glyph;
            return true;
        }

        glyph = string.Empty;
        return false;
    }

    /// <summary>Whether icon <paramref name="name"/> is drawn in <paramref name="style"/>.</summary>
    public static bool HasStyle(string name, WGFontAwesomeStyle style)
    {
        return Icons().TryGetValue(name, out var icon) && icon.Styles.Contains(Letter(style));
    }

    /// <summary>The font of a style at a size.</summary>
    public static Font Font(WGFontAwesomeStyle style, int size)
    {
        return IoCManager.Resolve<IResourceCache>().GetFont(FontPath(style), size);
    }

    /// <summary>
    /// A label showing icon <paramref name="name"/>, in <paramref name="style"/> or else the first style that has it.
    /// Colour it with FontColorOverride or Modulate.
    /// </summary>
    public static Label Label(string name, int size = 12, WGFontAwesomeStyle? style = null)
    {
        var label = new Label();
        SetIcon(label, name, size, style);
        return label;
    }

    /// <summary>Makes <paramref name="label"/> show icon <paramref name="name"/>, as <c>Label</c> does.</summary>
    public static void SetIcon(Label label, string name, int size = 12, WGFontAwesomeStyle? style = null)
    {
        if (!Icons().TryGetValue(name, out var icon))
        {
            Logger.GetSawmill("wg.fontawesome").Error($"No Font Awesome icon named {name}");
            label.Text = string.Empty;
            return;
        }

        var drawn = style is { } wanted && icon.Styles.Contains(Letter(wanted)) ? wanted : StyleOf(icon.Styles[0]);
        label.FontOverride = Font(drawn, size);
        label.Text = icon.Glyph;
    }

    /// <summary>
    /// The path of a rendered icon. Only the icons listed in Tools/_WG/FontAwesome/font_awesome.py are rendered.
    /// </summary>
    public static ResPath TexturePath(string name, WGFontAwesomeStyle style = WGFontAwesomeStyle.Solid)
    {
        return new ResPath($"{TextureFolder}{style}/{name}.svg.192dpi.png");
    }

    public static SpriteSpecifier.Texture Sprite(string name, WGFontAwesomeStyle style = WGFontAwesomeStyle.Solid)
    {
        return new SpriteSpecifier.Texture(TexturePath(name, style));
    }

    public static Texture Texture(string name, WGFontAwesomeStyle style = WGFontAwesomeStyle.Solid)
    {
        return IoCManager.Resolve<IResourceCache>().GetTexture(TexturePath(name, style));
    }

    /// <summary>A rendered icon drawn at <paramref name="size"/> virtual pixels, centred.</summary>
    public static TextureRect TextureRect(string name, float size = 16, WGFontAwesomeStyle style = WGFontAwesomeStyle.Solid)
    {
        var texture = Texture(name, style);
        return new TextureRect
        {
            Texture = texture,
            Stretch = Robust.Client.UserInterface.Controls.TextureRect.StretchMode.KeepCentered,
            TextureScale = new Vector2(size / texture.Width),
            MinSize = new Vector2(size, size),
            HorizontalAlignment = Robust.Client.UserInterface.Control.HAlignment.Center,
            VerticalAlignment = Robust.Client.UserInterface.Control.VAlignment.Center,
        };
    }

    private static ResPath FontPath(WGFontAwesomeStyle style)
    {
        return style switch
        {
            WGFontAwesomeStyle.Regular => new ResPath($"{FontFolder}fa-regular-400.ttf"),
            WGFontAwesomeStyle.Brands => new ResPath($"{FontFolder}fa-brands-400.ttf"),
            _ => new ResPath($"{FontFolder}fa-solid-900.ttf"),
        };
    }

    private static char Letter(WGFontAwesomeStyle style)
    {
        return style switch
        {
            WGFontAwesomeStyle.Regular => 'r',
            WGFontAwesomeStyle.Brands => 'b',
            _ => 's',
        };
    }

    private static WGFontAwesomeStyle StyleOf(char letter)
    {
        return letter switch
        {
            'r' => WGFontAwesomeStyle.Regular,
            'b' => WGFontAwesomeStyle.Brands,
            _ => WGFontAwesomeStyle.Solid,
        };
    }

    /// <summary>The name map from icons.txt, read once.</summary>
    private static Dictionary<string, (string Glyph, string Styles)> Icons()
    {
        if (_icons != null)
            return _icons;

        var icons = new Dictionary<string, (string Glyph, string Styles)>();
        var text = IoCManager.Resolve<IResourceManager>().ContentFileReadAllText(MapPath);
        foreach (var line in text.Split('\n'))
        {
            var parts = line.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 3 || parts[0][0] == '#')
                continue;

            var codepoint = int.Parse(parts[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            icons[parts[0]] = (((char) codepoint).ToString(), parts[2]);
        }

        _icons = icons;
        return icons;
    }
}
