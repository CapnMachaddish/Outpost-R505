using Content.Shared._Rat.Overwatch;
using Content.Shared._WG.Shuttles;
using Robust.Client.Graphics;

namespace Content.Client.Silicons.StationAi;

public sealed partial class StationAiOverlay
{
    /// <summary>
    /// Skips the camera static while the AI views an overwatch feed, which is usually off the core's grid, or flies
    /// from the external ship camera, which roofs over every hull and hides whoever is aboard.
    /// </summary>
    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        // No texture can be made for a view without a size.
        if (args.Viewport.Size.X <= 0 || args.Viewport.Size.Y <= 0)
            return false;

        if (_entManager.TryGetComponent(_player.LocalEntity, out ShuttleCameraComponent? camera)
            && camera.View == ShuttleCameraView.External)
            return false;

        return !_entManager.TryGetComponent(_player.LocalEntity, out RatOverwatchWatchingComponent? watching)
            || watching.Watching == null;
    }
}
