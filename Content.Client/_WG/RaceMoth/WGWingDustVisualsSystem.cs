using Robust.Client.Graphics;
using Robust.Shared.Timing;

namespace Content.Client._WG.RaceMoth;

/// <summary>Keeps the wing dust overlay on.</summary>
public sealed partial class WGWingDustVisualsSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlay = default!;

    public override void Initialize()
    {
        base.Initialize();
        _overlay.AddOverlay(new WGWingDustOverlay(EntityManager, _timing));
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlay.RemoveOverlay<WGWingDustOverlay>();
    }
}
