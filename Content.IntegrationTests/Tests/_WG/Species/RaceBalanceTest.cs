#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Shared._Onyx.Wounds;
using Content.Shared.Atmos.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Species;

/// <summary>How hard a moth burns, and the passive healing the guide pages state.</summary>
[TestFixture]
public sealed class RaceBalanceTest
{
    [Test]
    public async Task MothBurnsThreeTimesAsHard()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            FixedPoint2 Burn(EntProtoId mob)
            {
                Assert.That(server.ProtoMan.Index(mob)
                    .TryComp<FlammableComponent>(out var flammable, server.EntMan.ComponentFactory), Is.True, mob.Id);
                return flammable!.Damage.GetTotal();
            }

            Assert.That(Burn("MobMoth"), Is.EqualTo(FixedPoint2.New(1.5f)));
            Assert.That(Burn("MobHuman"), Is.EqualTo(FixedPoint2.New(0.5f)));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>SlimePerson.md and Vox.md state these numbers: change them together.</summary>
    [TestCase("MobSlimePerson", 0.14f, 0.14f, 0f, 65)]
    [TestCase("MobVox", 0.07f, 0.07f, 0.2f, 20)]
    public async Task PassiveHealingMatchesTheGuide(string mob, float brute, float heat, float poison, int cap)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            Assert.That(server.ProtoMan.Index<EntityPrototype>(mob)
                .TryComp<PassiveDamageComponent>(out var passive, server.EntMan.ComponentFactory), Is.True);
            var damage = passive!.Damage.DamageDict;
            Assert.Multiple(() =>
            {
                Assert.That(damage["Blunt"] + damage["Slash"] + damage["Piercing"], Is.EqualTo(FixedPoint2.New(-brute)));
                Assert.That(damage["Heat"], Is.EqualTo(FixedPoint2.New(-heat)));
                Assert.That(damage.GetValueOrDefault("Poison"), Is.EqualTo(FixedPoint2.New(-poison)));
                Assert.That(passive.DamageCap, Is.EqualTo(FixedPoint2.New(cap)));
                Assert.That(passive.AllowedStates, Is.EquivalentTo(new[] { MobState.Alive }));
            });
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>A minute of passive healing, shared out over four hurt limbs, still takes off all the guide says.</summary>
    [TestCase("MobSlimePerson")]
    [TestCase("MobVox")]
    public async Task PassiveHealingIsWholeOverManyParts(string mob)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var body = entMan.SpawnAttachedTo(mob, map.GridCoords);
            var types = new[] { "Blunt", "Slash", "Piercing", "Heat" };
            var hurt = new DamageSpecifier();
            foreach (var type in types)
                hurt.DamageDict[type] = FixedPoint2.New(6);

            var routing = entMan.System<WoundDamageRoutingSystem>();
            foreach (var (part, _) in entMan.System<SharedBodySystem>().GetBodyChildren(body).Take(4).ToList())
                Assert.That(routing.TryApplyPartDamage(body, part, new DamageSpecifier(hurt), null, ignoreResistances: true), Is.True);

            var damageable = entMan.GetComponent<DamageableComponent>(body);
            var before = types.ToDictionary(type => type, type => damageable.Damage.DamageDict[type]);
            var passive = entMan.GetComponent<PassiveDamageComponent>(body).Damage;
            for (var second = 0; second < 60; second++)
            {
                entMan.System<DamageableSystem>().TryChangeDamage(body, passive, true, false, damageable,
                    originFlag: DamageableSystem.DamageOriginFlag.PassiveRecovery);
            }

            Assert.Multiple(() =>
            {
                foreach (var type in types)
                    Assert.That(before[type] - damageable.Damage.DamageDict[type], Is.EqualTo(passive.DamageDict[type] * -60), type);
            });
            entMan.DeleteEntity(body);
        });
        await pair.CleanReturnAsync();
    }
}
