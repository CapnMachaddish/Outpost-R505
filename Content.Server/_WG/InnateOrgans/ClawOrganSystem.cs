using Content.Shared._DV.Weapons.Ranged.Components;
using Content.Shared._Mono.Claws.Components;
using Content.Shared._WG.InnateOrgans;
using Content.Shared.Damage;
using Content.Shared.Weapons.Melee;

namespace Content.Server._WG.InnateOrgans;

/// <summary>
/// Has a body with picked claws hit as a Reptilian does, and puts back its own hit and aim once they are gone. The claws
/// themselves are the Reptilians' Claws component, which the organ grants.
/// </summary>
public sealed partial class ClawOrganSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGClawOrganComponent, InnateOrganWorkingEvent>(OnWorking);
    }

    private void OnWorking(Entity<WGClawOrganComponent> ent, ref InnateOrganWorkingEvent args)
    {
        if (args.Working)
            Grow(ent, args.Body);
        else if (!HasComp<ClawsComponent>(args.Body))
            Lose(args.Body);
    }

    private void Grow(Entity<WGClawOrganComponent> ent, EntityUid body)
    {
        // A body with claws of its own keeps them, and gets nothing from the organ.
        if (HasComp<WGClawedComponent>(body)
            || !TryComp<WGOrganGrantsComponent>(body, out var grants)
            || !grants.Sources.TryGetValue("Claws", out var sources)
            || !sources.Contains(ent)
            || !TryComp<MeleeWeaponComponent>(body, out var melee))
            return;

        var old = AddComp<WGClawedComponent>(body);
        old.Damage = melee.Damage;
        old.AttackRate = melee.AttackRate;
        old.HitSound = melee.HitSound;
        old.Animation = melee.Animation;
        old.CanWideSwing = melee.CanWideSwing;
        old.AltDisarm = melee.AltDisarm;
        old.Spread = CompOrNull<PlayerAccuracyModifierComponent>(body)?.SpreadMultiplier;

        melee.Damage = new DamageSpecifier(ent.Comp.Damage);
        melee.AttackRate = ent.Comp.AttackRate;
        melee.HitSound = ent.Comp.HitSound;
        melee.Animation = ent.Comp.Animation;
        Dirty(body, melee);
    }

    private void Lose(EntityUid body)
    {
        if (!TryComp<WGClawedComponent>(body, out var old))
            return;

        if (TryComp<MeleeWeaponComponent>(body, out var melee))
        {
            melee.Damage = old.Damage;
            melee.AttackRate = old.AttackRate;
            melee.HitSound = old.HitSound;
            melee.Animation = old.Animation;
            melee.CanWideSwing = old.CanWideSwing;
            melee.AltDisarm = old.AltDisarm;
            Dirty(body, melee);
        }

        if (old.Spread is not { } spread)
            RemComp<PlayerAccuracyModifierComponent>(body);
        else if (TryComp<PlayerAccuracyModifierComponent>(body, out var accuracy))
            accuracy.SpreadMultiplier = spread;

        RemComp(body, old);
    }
}
