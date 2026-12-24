using Robust.Client.Graphics;

namespace Content.Client._WG.RaceOni;

/// <summary>Keeps the overlay for rings on the floor.</summary>
public sealed partial class WGOniRingOverlaySystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;

    private WGOniRingOverlay? _overlay;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        _overlay = new WGOniRingOverlay(EntityManager);
        _overlays.AddOverlay(_overlay);
    }

    /// <inheritdoc/>
    public override void Shutdown()
    {
        base.Shutdown();
        if (_overlay != null)
            _overlays.RemoveOverlay(_overlay);
    }
}
