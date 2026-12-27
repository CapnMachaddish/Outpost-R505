using Content.Shared._WG.RaceOni.Weapons;
using Content.Shared.Damage;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Containers;

namespace Content.Server._WG.RaceOni.Weapons;

/// <summary>An arrow in flight from a war bow, with the damage it has by itself.</summary>
[RegisterComponent]
public sealed partial class WGWarArrowComponent : Component
{
    /// <summary>Saved with the arrow, which would otherwise come back without its damage.</summary>
    [DataField]
    public DamageSpecifier Usual = new();
}

/// <summary>Drives an arrow harder for one shot. Picked up and nocked again, it is an ordinary arrow.</summary>
public sealed partial class WGWarBowSystem : EntitySystem
{
    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGWarBowComponent, AmmoShotEvent>(OnShot);
        SubscribeLocalEvent<WGWarArrowComponent, EntGotInsertedIntoContainerMessage>(OnPickedUp);
    }

    private void OnShot(Entity<WGWarBowComponent> ent, ref AmmoShotEvent args)
    {
        foreach (var arrow in args.FiredProjectiles)
        {
            if (!TryComp<ProjectileComponent>(arrow, out var projectile) || HasComp<WGWarArrowComponent>(arrow))
                continue;

            AddComp(arrow, new WGWarArrowComponent { Usual = projectile.Damage });
            projectile.Damage *= ent.Comp.Damage;
        }
    }

    private void OnPickedUp(Entity<WGWarArrowComponent> ent, ref EntGotInsertedIntoContainerMessage args)
    {
        if (TryComp<ProjectileComponent>(ent, out var projectile))
            projectile.Damage = ent.Comp.Usual;

        RemCompDeferred<WGWarArrowComponent>(ent);
    }
}
