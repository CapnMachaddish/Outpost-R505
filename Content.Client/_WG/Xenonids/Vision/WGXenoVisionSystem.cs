using Robust.Client.Graphics;

namespace Content.Client._WG.Xenonids.Vision;

/// <summary>Registers <see cref="WGXenoVisionOverlay"/>, which checks the local entity itself every frame.</summary>
public sealed partial class WGXenoVisionSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlay = default!;

    public override void Initialize()
    {
        if (!_overlay.HasOverlay<WGXenoVisionOverlay>())
            _overlay.AddOverlay(new WGXenoVisionOverlay());
    }

    public override void Shutdown()
    {
        _overlay.RemoveOverlay<WGXenoVisionOverlay>();
    }
}
