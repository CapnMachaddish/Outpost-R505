using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.CharacterPreview;

/// <summary>Draws a soft dark shadow behind its children, so text stays readable over a busy background.</summary>
public sealed class WGSoftShadow : Control
{
    /// <summary>How far the shadow fades out past the children, in UI units.</summary>
    public float Spread { get; set; } = 18f;

    /// <summary>Darkness of the shadow's middle, from 0 to 1.</summary>
    public float Strength { get; set; } = 0.55f;

    /// <summary>Draws nothing while no label inside has text, so an emptied line leaves no smudge.</summary>
    public bool SkipWhenBlank { get; set; }

    private const int Steps = 10;

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        if (SkipWhenBlank && !HasText(this))
            return;

        // Nested rects, each a thin layer of black, darken towards the middle.
        var layer = 1f - MathF.Pow(1f - Strength, 1f / Steps);
        var color = Color.Black.WithAlpha(layer);
        var box = PixelSizeBox;
        for (var i = 0; i < Steps; i++)
        {
            var grow = (Spread - Spread * 1.2f * i / Steps) * UIScale;
            handle.DrawRect(new UIBox2(box.Left - grow, box.Top - grow, box.Right + grow, box.Bottom + grow), color);
        }
    }

    /// <summary>Whether any label inside has text.</summary>
    private static bool HasText(Control control)
    {
        foreach (var child in control.Children)
        {
            if (child is Label { Text.Length: > 0 } || HasText(child))
                return true;
        }

        return false;
    }
}
