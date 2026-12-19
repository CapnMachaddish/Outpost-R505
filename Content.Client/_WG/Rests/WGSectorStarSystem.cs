using Content.Shared._WG.Rests;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._WG.Rests;

/// <summary>Keeps the sector star overlay on while the client runs, and rebuilds it when the pockets change.</summary>
public sealed partial class WGSectorStarSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPrototypeManager _proto = default!;

    private WGSectorStarOverlay _overlay = default!;

    public override void Initialize()
    {
        base.Initialize();
        _overlay = new WGSectorStarOverlay(EntityManager, _proto, _cfg, _timing);
        _overlays.AddOverlay(_overlay);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnReloaded);
    }

    private void OnReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<WGPocketPrototype>())
            _overlay.Reset();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay(_overlay);
    }
}
