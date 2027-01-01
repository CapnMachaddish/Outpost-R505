using System.Numerics;
using Content.Client._WG.Stylesheets;
using Content.Client.Stylesheets;
using Content.Shared._WG.LobbyManifest;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.LobbyManifest;

/// <summary>One character on the lobby manifest, boxed like a ghost warp tile: faction stripe, icon, name, role and faction.</summary>
public sealed class WGLobbyManifestTile : ContainerButton
{
    public const float TileWidth = 236;

    /// <summary>Lower-case name, role and faction, matched against the search text.</summary>
    public readonly string SearchText;

    public WGLobbyManifestTile(WGLobbyManifestEntry entry, Texture? icon, Color accent, WolfgateSkin skin)
    {
        AddStyleClass(StyleClassButton);
        SetWidth = TileWidth;
        MinHeight = 44;

        var detail = Loc.GetString("wg-lobby-manifest-detail", ("role", entry.Role), ("faction", entry.Faction));
        SearchText = $"{entry.Name} {entry.Role} {entry.Faction}".ToLowerInvariant();
        ToolTip = $"{entry.Name}\n{detail}";

        var row = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 6,
        };
        AddChild(row);

        row.AddChild(new PanelContainer
        {
            SetWidth = 3,
            VerticalExpand = true,
            PanelOverride = new StyleBoxFlat(accent),
        });

        row.AddChild(new TextureRect
        {
            Texture = icon,
            SetSize = new Vector2(32, 32),
            Stretch = TextureRect.StretchMode.KeepAspectCentered,
            VerticalAlignment = VAlignment.Center,
        });

        var text = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            VerticalAlignment = VAlignment.Center,
            Margin = new Thickness(0, 2, 4, 2),
        };
        row.AddChild(text);

        text.AddChild(new Label
        {
            Text = entry.Name,
            ClipText = true,
            FontColorOverride = skin.Text,
        });

        text.AddChild(new Label
        {
            Text = detail,
            ClipText = true,
            StyleClasses = { StyleNano.StyleClassLabelSmall },
            FontColorOverride = skin.TextMuted,
        });
    }
}
