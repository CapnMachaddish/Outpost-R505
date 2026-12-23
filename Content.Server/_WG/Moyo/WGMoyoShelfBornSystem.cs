using Content.Server.Atmos.Components;
using Content.Server.Body.Components;
using Content.Server.Temperature.Components;
using Content.Shared._WG.Warmth;
using Content.Shared.Damage;
using Content.Shared.Temperature.Systems;

namespace Content.Server._WG.Moyo;

/// <summary>Takes the deep out of a Shelf-Born Moyo, at spawn and on every clone (<see cref="WGMoyoShelfBornComponent"/>).</summary>
public sealed partial class WGMoyoShelfBornSystem : EntitySystem
{
    [Dependency] private SharedTemperatureSystem _slowdown = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WGMoyoShelfBornComponent, ComponentStartup>(OnStartup);
    }

    private void OnStartup(Entity<WGMoyoShelfBornComponent> ent, ref ComponentStartup args)
    {
        // Vacuum: nothing seals, and pressure hurts.
        RemComp<WGSealedMembraneComponent>(ent);
        RemComp<PressureImmunityComponent>(ent);
        if (TryComp(ent, out BarotraumaComponent? barotrauma))
            barotrauma.Damage = new DamageSpecifier(ent.Comp.PressureDamage);

        // Cold: Wolfmed's hypothermia lines and the warmth warnings follow the damage line on their own.
        if (TryComp(ent, out TemperatureComponent? temperature))
        {
            temperature.ColdDamageThreshold = ent.Comp.ColdDamageThreshold;
            temperature.ColdDamage = new DamageSpecifier(ent.Comp.ColdDamage);
        }

        _slowdown.WGSetThresholds(ent, ent.Comp.ColdSlowdown);

        // Its shutdown takes the action off the bar.
        RemComp<WGMoyoCoreChargeComponent>(ent);

        // No slot grows back. The component stays: it also dresses a hollow head sewn on by hand.
        if (TryComp(ent, out WGMoyoRegrowthComponent? regrowth))
        {
            regrowth.Slots = new Dictionary<string, float>();
            regrowth.Growing = null;
            regrowth.Progress = 0f;
        }

        // Heat: a cooler core, free running, and no word on clothes that hold heat in.
        RemComp<WGMoyoExertionComponent>(ent);
        if (TryComp(ent, out ThermalRegulatorComponent? regulator))
            regulator.MetabolismHeat = MathF.Min(regulator.MetabolismHeat, ent.Comp.MetabolismHeat);
        if (TryComp(ent, out WGWarmthComponent? warmth))
            warmth.OwnHeatTrapped = null;
    }
}