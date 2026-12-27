using Robust.Client.Graphics;

namespace Content.Client._WG.AiCoreCell;

/// <summary>Covers the view of an AI whose core has no power.</summary>
public sealed partial class WGAiAsleepSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;

    public override void Initialize()
    {
        base.Initialize();
        _overlays.AddOverlay(new WGAiAsleepOverlay());
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay<WGAiAsleepOverlay>();
    }
}
