using Content.Shared.Weapons.Ranged.Components;

namespace Content.Shared._WG.AmmoLoader;

/// <summary>Tells a loader's part-used magazines from its full ones.</summary>
public static class WGAmmoLoaderMagazines
{
    /// <summary>Whether this is a magazine or box with some of its rounds gone, but not all.</summary>
    public static bool IsPartUsed(IEntityManager entities, EntityUid ammo)
    {
        return entities.TryGetComponent(ammo, out BallisticAmmoProviderComponent? ballistic)
               && !ballistic.InfiniteUnspawned
               && ballistic.Count > 0
               && ballistic.Count < ballistic.Capacity;
    }
}
