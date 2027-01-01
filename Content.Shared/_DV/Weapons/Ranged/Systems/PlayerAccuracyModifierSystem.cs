using Content.Shared.Weapons.Ranged.Events;
using Content.Shared._DV.Weapons.Ranged.Components;

namespace Content.Shared._DV.Weapons.Ranged.Systems;

public sealed class GunAccuracyModifierSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PlayerAccuracyModifierComponent, GunRefreshModifiersEvent>(OnGunRefreshModifiers);
        SubscribeLocalEvent<PlayerAccuracyModifierComponent, Content.Shared._WG.Weapons.WGHeldGunSpreadEvent>(WgOnHeldGunSpread); // WOLFGATE(Weapons)
    }

    // WOLFGATE(Weapons) START: the multiplier applies to the spread the gun has in hand
    private void WgOnHeldGunSpread(Entity<PlayerAccuracyModifierComponent> ent, ref Content.Shared._WG.Weapons.WGHeldGunSpreadEvent args)
    {
        if (ent.Comp.BeforeGrip || HasComp<SkipPlayerAccuracyModifierComponent>(args.Gun))
            return;

        var most = MathHelper.DegreesToRadians(ent.Comp.MaxSpreadAngle);
        args.MinAngle = Math.Clamp(args.MinAngle * ent.Comp.SpreadMultiplier, 0f, most);
        args.MaxAngle = Math.Clamp(args.MaxAngle * ent.Comp.SpreadMultiplier, 0f, most);
        args.AngleIncrease *= ent.Comp.SpreadMultiplier;
    }
    // WOLFGATE END

    private void OnGunRefreshModifiers(Entity<PlayerAccuracyModifierComponent> ent, ref GunRefreshModifiersEvent args)
    {
        if (!ent.Comp.BeforeGrip) // WOLFGATE(Weapons)
            return;

        // MONO: Content.Shared._Mono.Weapons.Ranged.Components.SkipAccuracyModifierComponent.css
        // Skip modifications if - type: SkipPlayerAccuracyModifier is present in a weapon
        if (HasComp<SkipPlayerAccuracyModifierComponent>(args.Gun))
			return;
		
        var maxSpread = MathHelper.DegreesToRadians(ent.Comp.MaxSpreadAngle);
        args.MinAngle = Math.Clamp(args.MinAngle * ent.Comp.SpreadMultiplier, 0f, maxSpread);
        args.MaxAngle = Math.Clamp(args.MaxAngle * ent.Comp.SpreadMultiplier, 0f, maxSpread);

        args.AngleIncrease *= ent.Comp.SpreadMultiplier;
    }
}
