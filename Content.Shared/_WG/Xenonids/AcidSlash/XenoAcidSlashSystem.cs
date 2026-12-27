using Content.Shared._WG.Xenonids.Acid;
using Content.Shared.Weapons.Melee.Events;

namespace Content.Shared._WG.Xenonids.AcidSlash;

public sealed partial class XenoAcidSlashSystem : EntitySystem
{
    [Dependency] private XenoSystem _xeno = default!;
    [Dependency] private SharedXenoAcidSystem _acid = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<XenoAcidSlashComponent, MeleeHitEvent>(OnMeleeHit);
    }

    private void OnMeleeHit(Entity<XenoAcidSlashComponent> xeno, ref MeleeHitEvent args)
    {
        if (!args.IsHit)
            return;

        foreach (var hit in args.HitEntities)
        {
            if (_acid.IsAcidSurface(hit))
            {
                _acid.CoatSurface(hit, xeno.Owner);
                break;
            }

            if (!_xeno.CanAbilityAttackTarget(xeno.Owner, hit))
                continue;

            if (HasComp<XenoComponent>(hit))
                continue;

            if (xeno.Comp.Acid is { } add)
                EntityManager.AddComponents(hit, add);

            break;
        }
    }
}
