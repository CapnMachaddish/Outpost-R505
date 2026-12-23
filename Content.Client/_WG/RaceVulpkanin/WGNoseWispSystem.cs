using Content.Shared._WG.RaceVulpkanin;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Client._WG.RaceVulpkanin;

/// <summary>Keeps the wisps of smell the server sends this player, until they fade or new ones replace them.</summary>
public sealed partial class WGNoseWispSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IOverlayManager _overlay = default!;

    private readonly Dictionary<WGWispKind, WGWispGroup> _groups = new();

    /// <summary>The wisps to draw, by kind.</summary>
    public IReadOnlyDictionary<WGWispKind, WGWispGroup> Groups => _groups;

    /// <summary>One kind of wisp: where it lies and when it is gone.</summary>
    public sealed record WGWispGroup(EntityUid Grid, List<WGWisp> Wisps, TimeSpan Until);

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGNoseWispsEvent>(OnWisps);
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(OnDetached);
        _overlay.AddOverlay(new WGNoseWispOverlay(EntityManager, this, _timing));
    }

    /// <inheritdoc/>
    public override void Shutdown()
    {
        base.Shutdown();
        _overlay.RemoveOverlay<WGNoseWispOverlay>();
    }

    private void OnWisps(WGNoseWispsEvent args)
    {
        if (args.Wisps.Count == 0 || !TryGetEntity(args.Grid, out var grid))
        {
            _groups.Remove(args.Kind);
            return;
        }

        _groups[args.Kind] = new WGWispGroup(grid.Value, args.Wisps, _timing.RealTime + TimeSpan.FromSeconds(args.Seconds));
    }

    private void OnDetached(LocalPlayerDetachedEvent args)
    {
        _groups.Clear();
    }
}
