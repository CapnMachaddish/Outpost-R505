using Content.Shared._WG.RaceMoth;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Client._WG.RaceMoth;

/// <summary>Keeps the lights the server says this player felt until they fade.</summary>
public sealed partial class WGLampGlowSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlay = default!;
    [Dependency] private IPlayerManager _player = default!;

    private WGLampGlowsEvent? _glows;

    /// <summary>When the last glows began, in real time.</summary>
    public TimeSpan Start { get; private set; }

    /// <summary>The glows to draw, or null once they have faded.</summary>
    public WGLampGlowsEvent? Current => _glows != null && _timing.RealTime - Start < _glows.Duration ? _glows : null;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGLampGlowsEvent>(OnGlows);
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(OnDetached);
        _overlay.AddOverlay(new WGLampGlowOverlay(EntityManager, _player, _timing, this));
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlay.RemoveOverlay<WGLampGlowOverlay>();
    }

    private void OnGlows(WGLampGlowsEvent args)
    {
        _glows = args;
        Start = _timing.RealTime;
    }

    private void OnDetached(LocalPlayerDetachedEvent args)
    {
        _glows = null;
    }
}
