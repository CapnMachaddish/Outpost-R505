using Content.Shared.Projectiles;
using Content.Shared.Weapons.Misc;
using Content.Shared.Weapons.Ranged.Components;

namespace Content.Server._WG.LiveFixes;

/// <summary>
/// Ungrapples a grappling gun whose hook is deleted some other way than by ungrappling, such as despawning in flight.
/// The gun kept pointing at the deleted hook, so every state sent for it failed to resolve the hook, and the gun stayed
/// unloaded until used. Deletes a gun's hook along with the gun, too: one still in flight has no rope to go with, and would
/// fly on for good with the area around it loaded.
/// </summary>
public sealed partial class WGGrapplingHookCleanupSystem : EntitySystem
{
    [Dependency] private SharedGrapplingGunSystem _grappling = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<GrapplingProjectileComponent, EntityTerminatingEvent>(OnHookTerminating);
        SubscribeLocalEvent<GrapplingGunComponent, EntityTerminatingEvent>(OnGunTerminating);
    }

    private void OnGunTerminating(Entity<GrapplingGunComponent> ent, ref EntityTerminatingEvent args)
    {
        if (ent.Comp.Projectile is { } hook && !TerminatingOrDeleted(hook))
            QueueDel(hook);
    }

    private void OnHookTerminating(Entity<GrapplingProjectileComponent> ent, ref EntityTerminatingEvent args)
    {
        if (!TryComp(ent, out ProjectileComponent? projectile) || projectile.Weapon is not { } weapon
            || !TryComp(weapon, out GrapplingGunComponent? gun) || gun.Projectile != ent.Owner)
            return;

        _grappling.Ungrapple((weapon, gun), false);
    }
}
