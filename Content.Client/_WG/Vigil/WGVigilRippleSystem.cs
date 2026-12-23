using Content.Shared._WG.Vigil;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Client._WG.Vigil;

/// <summary>Keeps the ripples the server sends this player until they have faded.</summary>
public sealed partial class WGVigilRippleSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlay = default!;
    [Dependency] private IPlayerManager _player = default!;

    /// <summary>How long a ripple takes to spread and fade.</summary>
    public static readonly TimeSpan Life = TimeSpan.FromSeconds(1.4);

    private readonly List<(WGVigilContact Contact, TimeSpan Start)> _ripples = new();

    /// <summary>The ripples to draw, with when each began.</summary>
    public IReadOnlyList<(WGVigilContact Contact, TimeSpan Start)> Ripples => _ripples;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGVigilRipplesEvent>(OnRipples);
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(OnDetached);
        _overlay.AddOverlay(new WGVigilRippleOverlay(EntityManager, _player, _timing, this));
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlay.RemoveOverlay<WGVigilRippleOverlay>();
    }

    private void OnRipples(WGVigilRipplesEvent args)
    {
        var now = _timing.RealTime;
        _ripples.RemoveAll(ripple => now - ripple.Start > Life);
        foreach (var contact in args.Ripples)
        {
            _ripples.Add((contact, now));
        }
    }

    private void OnDetached(LocalPlayerDetachedEvent args)
    {
        _ripples.Clear();
    }
}
