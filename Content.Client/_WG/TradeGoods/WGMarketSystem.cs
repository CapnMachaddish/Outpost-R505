using Content.Shared._WG.TradeGoods;
using Content.Shared.CartridgeLoader;
using Robust.Client.Player;

namespace Content.Client._WG.TradeGoods;

/// <summary>Keeps the full Market app state the server sent this player privately, per PDA.</summary>
public sealed partial class WGMarketSystem : EntitySystem
{
    [Dependency] private IPlayerManager _player = default!;
    private readonly Dictionary<EntityUid, (WGMarketUiState State, int Version)> _private = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<WGMarketPrivateStateEvent>(OnPrivateState);
        SubscribeLocalEvent<CartridgeLoaderComponent, EntParentChangedMessage>(OnParentChanged);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _private.Clear();
    }

    private bool Holding(EntityUid loader) => _player.LocalEntity is { } holder
        && TryComp(loader, out TransformComponent? transform) && transform.ParentUid == holder;

    private void OnParentChanged(Entity<CartridgeLoaderComponent> ent, ref EntParentChangedMessage args)
    {
        if (!Holding(ent))
            Forget(ent);
    }

    private void OnPrivateState(WGMarketPrivateStateEvent ev)
    {
        var loader = GetEntity(ev.Loader);
        if (!Holding(loader))
            return;

        var version = _private.TryGetValue(loader, out var last) ? last.Version + 1 : 1;
        _private[loader] = (ev.State, version);
    }

    /// <summary>The latest private state for a PDA and a counter that changes with each one, or null.</summary>
    public (WGMarketUiState State, int Version)? Private(EntityUid loader)
    {
        return Holding(loader) && _private.TryGetValue(loader, out var entry) ? entry : null;
    }

    /// <summary>Drops a PDA's private state once its holder no longer gets one.</summary>
    public void Forget(EntityUid loader)
    {
        _private.Remove(loader);
    }
}
