using Robust.Client.Graphics;
using Robust.Client.UserInterface;

namespace Content.Client._WG.ChatInput;

/// <summary>
/// The bar along the channel selector's foot: the share of the channel's limit still free. Drawn white, so the
/// selector's tint makes it the channel's colour or the warning's.
/// </summary>
public sealed class WGRemainingBar : Control
{
    private float _fill = 1;

    /// <summary>How much of the bar is filled, from 0 to 1.</summary>
    public float Fill
    {
        get => _fill;
        set => _fill = Math.Clamp(value, 0, 1);
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        var box = PixelSizeBox;
        handle.DrawRect(box, Color.Black.WithAlpha(0.45f));
        if (_fill > 0)
            handle.DrawRect(new UIBox2(box.Left, box.Top, box.Left + box.Width * _fill, box.Bottom), Color.White.WithAlpha(0.9f));
    }
}
