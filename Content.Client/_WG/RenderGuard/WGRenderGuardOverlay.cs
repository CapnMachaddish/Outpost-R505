using Robust.Client.Graphics;
using Robust.Shared.Enums;

namespace Content.Client._WG.RenderGuard;

/// <summary>
/// Draws nothing. Its two spaces are drawn right before a viewport's sprites and right after them, so a viewport that
/// comes round to the first again without the second had an exception in between.
/// </summary>
public sealed class WGRenderGuardOverlay : Overlay
{
    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowEntities | OverlaySpace.WorldSpaceBelowFOV;

    private readonly WGRenderGuardSystem _guard;

    /// <summary>The viewports whose sprites are being drawn.</summary>
    private readonly HashSet<long> _drawing = new();

    /// <summary>Between frames, whether a viewport's last one stopped while its sprites were drawn.</summary>
    public bool Failed => _drawing.Count > 0;

    public WGRenderGuardOverlay(WGRenderGuardSystem guard)
    {
        _guard = guard;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.Space == OverlaySpace.WorldSpaceBelowFOV)
            _drawing.Remove(args.Viewport.Id);
        else if (!_drawing.Add(args.Viewport.Id))
            _guard.OnDrawFailed();
    }
}
