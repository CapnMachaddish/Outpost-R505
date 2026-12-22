namespace Content.Client.Viewport;

/// <summary>Keeps the world sharp in a view narrower than the picture it shows.</summary>
public sealed partial class ScalingViewport
{
    private bool _wgSharpWhenCropped;

    /// <summary>
    /// Renders at the scale the picture is drawn at even when its sides are cut off. Without it a view narrower than the
    /// whole picture renders at the scale that would fit its width, then stretches that to its height.
    /// </summary>
    public bool WgSharpWhenCropped
    {
        get => _wgSharpWhenCropped;
        set
        {
            if (_wgSharpWhenCropped == value)
                return;

            _wgSharpWhenCropped = value;
            InvalidateViewport();
        }
    }

    /// <summary>The ratio the render scale is picked from.</summary>
    private float WgRenderRatio(float ratioX, float ratioY)
    {
        if (!_wgSharpWhenCropped)
            return Math.Min(ratioX, ratioY);

        return _ignoreDimension switch
        {
            ScalingViewportIgnoreDimension.Horizontal => ratioY,
            ScalingViewportIgnoreDimension.Vertical => ratioX,
            _ => Math.Min(ratioX, ratioY),
        };
    }
}