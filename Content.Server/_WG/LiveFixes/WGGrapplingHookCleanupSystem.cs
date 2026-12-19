using Content.Shared.Projectiles;
using Content.Shared.Weapons.Misc;
using Content.Shared.Weapons.Ranged.Components;

namespace Content.Server._WG.LiveFixes;

/// <summary>
/// Ungrapples a grappling gun whose hook is deleted some other way than by ungrappling, such as despawning in flight.
/// The gun kept pointing at the deleted hook, so every state sent for it failed to resolve the hook, and the gun stayed
/// unloaded until used.
/// </summary>
public sealed partial class WGGrapplingHookCleanupSystem : EntitySystem
{
    [Dependency] private SharedGrapplingGunSystem _grappling = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<GrapplingProjectileComponent, EntityTerminatingEvent>(OnHookTerminating);
    }

    private void OnHookTerminating(Entity<GrapplingProjectileComponent> ent, ref EntityTerminatingEvent args)
    {
        if (!TryComp(ent, out ProjectileComponent? projectile) || projectile.Weapon is not { } weapon
            || !TryComp(weapon, out GrapplingGunComponent? gun) || gun.Projectile != ent.Owner)
            return;

        _grappling.Ungrapple((weapon, gun), false);
    }
}
