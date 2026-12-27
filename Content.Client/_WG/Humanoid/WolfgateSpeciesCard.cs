using System.Numerics;
using Content.Client._WG.Stylesheets;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._WG.Humanoid;

/// <summary>
/// One species in the species tab: a small full-body preview, the name, a few key facts, and a button to
/// its guidebook page. All are the same size, except that a summary too long for it makes its card taller, and the
/// grid gives that row the height.
/// </summary>
public sealed class WolfgateSpeciesCard : ContainerButton
{
    public const float CardWidth = 296f;

    /// <summary>The height of a card, unless its summary needs more. Four lines fit at every UI scale from 0.5.</summary>
    public const float CardHeight = 132f;

    private const float PreviewSize = 72f;
    private const float Padding = 12f;
    private const int Gap = 8;

    /// <summary>Raised when the info button is clicked.</summary>
    public Action? OnInfoRequested;

    public WolfgateSpeciesCard(string species, string title, string facts, Control preview, bool hasGuide)
    {
        AddStyleClass(WolfgateMarkingTile.StyleClassTile);
        ToggleMode = true;
        SetWidth = CardWidth;
        // Fonts round to whole pixels, so how many lines a summary takes depends on the UI scale.
        MinHeight = CardHeight;
        // A sprite wider than the card would otherwise bleed over the next one.
        RectClipContent = true;

        var name = new Label
        {
            Text = title,
            ClipText = true,
            HorizontalExpand = true,
            StyleClasses = { StyleWolfgate.StyleClassCreatorCardTitle },
        };

        var header = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 4,
            HorizontalExpand = true,
            Children = { name },
        };

        // A species with no guidebook entry gets no button rather than one that lands on the generic page.
        if (hasGuide)
        {
            var info = new TextureButton
            {
                StyleClasses = { "SpeciesInfoDefault" },
                Scale = new Vector2(0.3f, 0.3f),
                VerticalAlignment = VAlignment.Center,
                ToolTip = Loc.GetString("humanoid-profile-editor-guidebook-button-tooltip"),
            };
            // The button stops the mouse itself, so clicking it does not also toggle the card.
            info.OnPressed += _ => OnInfoRequested?.Invoke();
            header.AddChild(info);
        }

        var summary = new RichTextLabel { HorizontalExpand = true };
        summary.SetMessage(FormattedMessage.FromMarkupPermissive(facts));

        var text = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 2,
            VerticalAlignment = VAlignment.Center,
            // RichTextLabel only wraps inside a bounded width, so the column is measured, not expanded.
            SetWidth = CardWidth - Padding - PreviewSize - Gap,
            Children = { header, summary },
        };

        AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = Gap,
            Margin = new Thickness(6, 4),
            Children = { preview, text },
        });
    }

    /// <summary>Box the preview sprite is drawn into; a sprite larger than the box is clipped.</summary>
    public static Vector2 PreviewBox => new(PreviewSize, PreviewSize);

    /// <summary>
    /// Pixel scale of every preview: the size a fitted 32 px sprite used to get (its rotated bounding box, 32√2,
    /// fitted to the box), about 0.7 of the box.
    /// </summary>
    public static float PreviewScale => PreviewSize / (32f * MathF.Sqrt(2f));
}
