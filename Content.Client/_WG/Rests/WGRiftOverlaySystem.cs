using Robust.Client.Graphics;
using Robust.Shared.Prototypes;

namespace Content.Client._WG.Rests;

/// <summary>Keeps the rift overlay on while the client runs.</summary>
public sealed partial class WGRiftOverlaySystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    private WGRiftOverlay _overlay = default!;

    public override void Initialize()
    {
        base.Initialize();
        _overlay = new WGRiftOverlay(EntityManager, _proto);
        _overlays.AddOverlay(_overlay);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnReloaded);
    }

    private void OnReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<ShaderPrototype>())
            _overlay.Reset();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay(_overlay);
    }
}
