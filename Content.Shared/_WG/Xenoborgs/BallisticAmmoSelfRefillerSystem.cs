using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;

namespace Content.Shared._WG.Xenoborgs;

/// <summary>
/// Ticks <see cref="BallisticAmmoSelfRefillerComponent"/>; the refill itself lives in a <see cref="SharedGunSystem"/> partial.
/// </summary>
public sealed partial class BallisticAmmoSelfRefillerSystem : EntitySystem
{
    [Dependency] private SharedGunSystem _gun = default!;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        // A query walks its first component's table: the few refillers, not every gun, magazine and box of ammo.
        var query = EntityQueryEnumerator<BallisticAmmoSelfRefillerComponent, BallisticAmmoProviderComponent>();
        while (query.MoveNext(out var uid, out var refiller, out var ammo))
        {
            _gun.BallisticSelfRefillerUpdate((uid, ammo, refiller));
        }
    }
}
