using System.Numerics;
using Content.Client.Resources;
using Content.Shared.Chat;
using Content.Shared.Radio;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._WG.ChatInput;

/// <summary>
/// The chat's icons: one per chat channel, one per radio channel, and the input's buttons. They are white Font Awesome
/// glyphs, tinted the channel's colour where they are drawn; see Tools/_WG/ChatInput/gen_chat_icons.py.
/// </summary>
public static class WGChatChannelIcons
{
    private const string Folder = "/Textures/_WG/ChatInput/Icons/";

    public const string Compose = "pen-to-square";
    public const string Help = "circle-question";
    public const string Filter = "filter";

    /// <summary>A radio channel without an icon of its own.</summary>
    public const string Radio = "headset";

    /// <summary>The Anti-Ghost Subtle, which has no channel of its own.</summary>
    public const string Ags = "user-secret";

    /// <summary>A ghost; crossed out, it marks an AGS in the composer's target list.</summary>
    public const string Ghost = "ghost";

    /// <summary>The texture path of the icon <paramref name="name"/>.</summary>
    public static ResPath PathOf(string name)
    {
        return new ResPath($"{Folder}{name}.svg.192dpi.png");
    }

    /// <summary>The icon of a chat channel.</summary>
    public static string NameOf(ChatSelectChannel channel)
    {
        return channel switch
        {
            ChatSelectChannel.Local => "comment",
            ChatSelectChannel.Whisper => "ear-listen",
            ChatSelectChannel.Emotes => "masks-theater",
            ChatSelectChannel.Subtle => "eye-low-vision",
            ChatSelectChannel.SubtleOOC => "comment-dots",
            ChatSelectChannel.LOOC => "street-view",
            ChatSelectChannel.OOC => "globe",
            ChatSelectChannel.Dead => "ghost",
            ChatSelectChannel.Admin => "shield-halved",
            ChatSelectChannel.Event => "wand-magic-sparkles",
            ChatSelectChannel.Radio => "radio",
            ChatSelectChannel.CollectiveMind => "brain",
            ChatSelectChannel.Console => "terminal",
            _ => "comment",
        };
    }

    public static Texture Get(string name)
    {
        return IoCManager.Resolve<IResourceCache>().GetTexture(PathOf(name));
    }

    public static Texture Get(ChatSelectChannel channel)
    {
        return Get(NameOf(channel));
    }

    /// <summary>An icon drawn at 16 virtual pixels, centred, as the chat's buttons and rows show them.</summary>
    public static TextureRect Glyph(Texture texture)
    {
        return new TextureRect
        {
            Texture = texture,
            Stretch = TextureRect.StretchMode.KeepCentered,
            TextureScale = new Vector2(0.5f),
            MinSize = new Vector2(16, 16),
            HorizontalAlignment = Control.HAlignment.Center,
            VerticalAlignment = Control.VAlignment.Center,
        };
    }

    /// <summary>
    /// Puts <paramref name="texture"/> before a button's label, tinted <paramref name="tint"/> on top of the button's
    /// own colour.
    /// </summary>
    public static TextureRect AddIcon(Button button, Texture texture, Color? tint = null)
    {
        var label = button.Label;
        button.RemoveChild(label);
        label.HorizontalExpand = true;

        var icon = Glyph(texture);
        icon.Margin = new Thickness(0, 0, 6, 0);
        if (tint is { } color)
            icon.Modulate = color;

        var row = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal };
        row.AddChild(icon);
        row.AddChild(label);
        button.AddChild(row);
        return icon;
    }

    /// <summary>A radio channel's own icon, or the headset.</summary>
    public static Texture Get(RadioChannelPrototype radio)
    {
        if (radio.WgIcon is { } icon)
            return IoCManager.Resolve<IEntityManager>().System<SpriteSystem>().Frame0(icon);

        return Get(Radio);
    }
}
