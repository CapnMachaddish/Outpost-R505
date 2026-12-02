using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.Storage.EntitySystems;

/// <summary>
/// Prices each item a <see cref="Components.SpawnItemsOnUseComponent"/> can give from a sample spawned at most once
/// every <see cref="WGPriceLifetime"/>, instead of spawning and deleting a sample of every item each time a holder is
/// priced. Filling storage at map init priced every box this way.
/// </summary>
public sealed partial class SpawnItemsOnUseSystem
{
    [Dependency] private IGameTiming _wgTiming = default!;

    /// <summary>How long a sampled price is kept, so prices that move with the market are picked up again.</summary>
    private static readonly TimeSpan WGPriceLifetime = TimeSpan.FromMinutes(5);

    private readonly Dictionary<EntProtoId, (double Price, TimeSpan Until)> _wgSpawnedPrices = new();

    /// <summary>The price of a freshly spawned <paramref name="proto"/>, sampled again once the kept one is old.</summary>
    private double WGSpawnedPrice(EntProtoId? proto)
    {
        if (proto is not { } id)
            return 0;

        var now = _wgTiming.CurTime;
        if (_wgSpawnedPrices.TryGetValue(id, out var kept) && now < kept.Until)
            return kept.Price;

        var sample = Spawn(id, MapCoordinates.Nullspace);
        var price = _pricing.GetPrice(sample);
        EntityManager.DeleteEntity(sample);
        _wgSpawnedPrices[id] = (price, now + WGPriceLifetime);
        return price;
    }

    private void WGOnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<EntityPrototype>())
            _wgSpawnedPrices.Clear();
    }
}
