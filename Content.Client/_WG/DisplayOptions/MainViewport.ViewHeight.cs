using Robust.Client.Graphics;

namespace Content.Client.UserInterface.Controls;

public sealed partial class MainViewport
{
    /// <summary>The widest shape of the world view, in tiles across and up. A normal widescreen monitor has the same shape.</summary>
    private static readonly Vector2i WgWidestShape = (16, 9);

    /// <summary>The size the scale is picked for, in unscaled pixels. Null until the view has been sized.</summary>
    private Vector2i? _wgSize;

    /// <summary>How tall the view may get to fill bars above and below it, in unscaled pixels.</summary>
    private int _wgTallest;

    /// <summary>Tiles a view of this width shows from top to bottom, at least <paramref name="minimum"/>.</summary>
    public static int WgHeightFor(int width, int minimum)
    {
        return Math.Max(minimum, (int) MathF.Round((float) width * WgWidestShape.Y / WgWidestShape.X));
    }

    /// <summary>Sizes the view, in tiles. A vertically fitted view can grow up to <paramref name="tallest"/> to fill bars.</summary>
    public void WgSetSize(int width, int height, int tallest)
    {
        _wgSize = new Vector2i(width, height) * EyeManager.PixelsPerMeter;
        _wgTallest = tallest * EyeManager.PixelsPerMeter;
        UpdateCfg();
    }

    /// <summary>Puts back the size the scale is picked for.</summary>
    private void WgResetHeight()
    {
        if (_wgSize is { } size && Viewport.ViewportSize != size)
            Viewport.ViewportSize = size;
    }

    /// <summary>Fills the bars above and below a view drawn at a whole scale, without changing that scale.</summary>
    private void WgFillHeight(int scale)
    {
        if (_wgSize is not { } size)
            return;

        // Kept even, so the middle of the view stays on a whole pixel.
        var rows = (int) MathF.Ceiling(PixelSize.Y / (2f * scale)) * 2;
        Viewport.ViewportSize = new Vector2i(size.X, Math.Clamp(rows, size.Y, Math.Max(size.Y, _wgTallest)));
    }
}
