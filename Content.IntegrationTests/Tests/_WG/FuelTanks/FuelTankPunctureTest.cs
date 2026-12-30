#nullable enable
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._WG.FuelTanks;
using Content.Server.Projectiles;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.Explosion.Components;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Melee;
using Robust.Shared.GameObjects;
using Robust.Shared.Physics.Components;

namespace Content.IntegrationTests.Tests._WG.FuelTanks;

/// <summary>Bullets, blasts and heat set off a fuel tank; swinging a tool at it only breaks it open.</summary>
[TestOf(typeof(WGPunctureSystem))]
public sealed class FuelTankPunctureTest : InteractionTest
{
    private const string Tank = "WeldingFuelTankFull";
    private const string Bullet = "Bullet9x19mmFMJ";

    protected override string PlayerPrototype => "MobHuman";

    /// <summary>Swung until the tank breaks, no tool sets it off.</summary>
    [TestCase("Drill")]
    [TestCase("PowerDrill")]
    [TestCase("MiningDrill")]
    [TestCase("Crowbar")]
    public async Task SwungToolsBreakItWithoutAnExplosion(string tool)
    {
        await SpawnTarget(Tank);
        var tank = STarget!.Value;
        var weapon = ToServer(await PlaceInHands(tool));

        var broken = false;
        for (var swing = 0; swing < 20 && !broken; swing++)
        {
            await Server.WaitAssertion(() =>
            {
                Swing(weapon, tank);
                Assert.That(SEntMan.GetComponent<ExplosiveComponent>(tank).Exploded, Is.False, $"Swing {swing + 1} set the tank off.");
                broken = SEntMan.IsQueuedForDeletion(tank);
            });
            await RunTicks(1);
        }

        Assert.That(broken, "The tank never broke.");
    }

    [Test]
    public async Task ABulletSetsItOff()
    {
        await SpawnTarget(Tank);
        await Server.WaitAssertion(() =>
        {
            Shoot(STarget!.Value);
            Assert.That(Comp<ExplosiveComponent>().Exploded, "The bullet didn't set the tank off.");
        });
    }

    /// <summary>A tank that a drill has already holed still goes up when it is shot.</summary>
    [Test]
    public async Task ABulletSetsOffADrilledTank()
    {
        await SpawnTarget(Tank);
        var drill = ToServer(await PlaceInHands("Drill"));
        await Server.WaitAssertion(() =>
        {
            Swing(drill, STarget!.Value);
            Assert.That(Comp<ExplosiveComponent>().Exploded, Is.False, "The drill set the tank off.");
            Shoot(STarget!.Value);
            Assert.That(Comp<ExplosiveComponent>().Exploded, "The bullet didn't set the tank off.");
        });
    }

    /// <summary>Heat, and the piercing part of a blast, which comes with no tool.</summary>
    [TestCase("Heat")]
    [TestCase("Piercing")]
    public async Task HeatAndBlastsSetItOff(string type)
    {
        await SpawnTarget(Tank);
        await Server.WaitAssertion(() =>
        {
            var damage = new DamageSpecifier { DamageDict = { [type] = 6 } };
            SEntMan.System<DamageableSystem>().TryChangeDamage(STarget!.Value, damage, ignoreResistances: true);
            Assert.That(Comp<ExplosiveComponent>().Exploded, $"{type} didn't set the tank off.");
        });
    }

    private void Swing(EntityUid weapon, EntityUid target)
    {
        SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(SPlayer, true);
        var melee = SEntMan.GetComponent<MeleeWeaponComponent>(weapon);
        melee.NextAttack = STiming.CurTime; // A weapon just picked up or swung isn't ready yet.
        var before = SEntMan.GetComponent<DamageableComponent>(target).TotalDamage;
        Assert.That(SEntMan.System<SharedMeleeWeaponSystem>().AttemptLightAttack(SPlayer, weapon, melee, target), "No swing was made.");
        Assert.That(SEntMan.GetComponent<DamageableComponent>(target).TotalDamage, Is.GreaterThan(before), "The swing did no damage.");
    }

    private void Shoot(EntityUid target)
    {
        var shot = SEntMan.SpawnAtPosition(Bullet, SEntMan.GetComponent<TransformComponent>(target).Coordinates);
        SEntMan.System<ProjectileSystem>()
            .ProjectileCollide((shot, SEntMan.GetComponent<ProjectileComponent>(shot), SEntMan.GetComponent<PhysicsComponent>(shot)), target);
    }
}
