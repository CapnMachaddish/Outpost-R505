#nullable enable
using Content.Server.Cargo.Systems;
using Content.Shared._WG.RMCCore.Shields;
using Content.Shared._WG.Xenonids;
using Content.Shared._WG.Xenonids.Fortify;
using Content.Shared._WG.Xenonids.Movement;
using Content.Shared._WG.Xenonids.Plasma;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Projectiles;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Xenonids;

/// <summary>Checks caste durability, equipped movement, recovery and the sale value of hive spoils.</summary>
[TestFixture]
public sealed class XenoBalanceTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGTestRecoveringDrone
  parent: CMXenoDrone
  components:
  - type: XenoRegen
    maxHealthDivisorHeal: 110
  - type: XenoPlasma
    plasma: 0
";

    /// <summary>Every playable strain and wild variant takes ordinary damage and honors full penetration.</summary>
    [Test]
    public async Task CasteDamage()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var damage = server.System<DamageableSystem>();
            var count = 0;
            foreach (var proto in server.ProtoMan.EnumeratePrototypes<EntityPrototype>())
            {
                if (proto.Abstract || !proto.HasComp<XenoComponent>(entities.ComponentFactory) ||
                    !proto.HasComp<DamageableComponent>(entities.ComponentFactory))
                    continue;

                var uid = entities.SpawnEntity(proto.ID, map.GridCoords);
                // Vanguard starts shielded. Measure the carapace after that shield is spent.
                entities.RemoveComponent<XenoShieldComponent>(uid);
                var body = entities.GetComponent<DamageableComponent>(uid);
                foreach (var type in new[] { "Piercing", "Slash", "Blunt", "Heat" })
                {
                    var hit = new DamageSpecifier { DamageDict = { [type] = 23 } };
                    damage.TryChangeDamage(uid, hit);
                    var normal = body.TotalDamage.Float();
                    Assert.That(normal, Is.InRange(1f, 23f), $"{proto.ID} {type}");
                    if (type == "Heat")
                        Assert.That(normal, Is.EqualTo(23f), proto.ID);
                    damage.SetAllDamage(uid, body, 0);
                    damage.TryChangeDamage(uid, hit, armorPenetration: 1f);
                    Assert.That(body.TotalDamage.Float(), Is.EqualTo(23f), $"{proto.ID} {type} with penetration");
                    damage.SetAllDamage(uid, body, 0);
                }

                entities.DeleteEntity(uid);
                count++;
            }

            Assert.That(count, Is.GreaterThanOrEqualTo(30));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Ordinary rounds still hurt a fortified Defender, and its armor responds to fractional penetration.</summary>
    [TestCase("CMXenoDefender")]
    [TestCase("CMXenoDefenderSteelcrest")]
    public async Task DefenderArmor(string id)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var uid = entities.SpawnEntity(id, map.GridCoords);
            var bullet = entities.SpawnEntity("Bullet556x45mmFMJ", map.GridCoords);
            var projectile = entities.GetComponent<ProjectileComponent>(bullet);
            var damage = server.System<DamageableSystem>();
            float Hit(float penetration) => damage.TryChangeDamage(uid, projectile.Damage,
                armorPenetration: penetration, tool: bullet)!.GetTotal().Float();

            Assert.That(server.System<MobThresholdSystem>().GetThresholdForState(uid, MobState.Critical).Float(),
                Is.EqualTo(350f));
            var plain = Hit(0);
            Assert.That(plain, Is.InRange(10f, 11f));
            Assert.That(Hit(-0.25f), Is.LessThan(plain));
            var standard = Hit(projectile.ArmorPenetration);
            Assert.That(standard, Is.GreaterThan(plain));
            entities.EventBus.RaiseLocalEvent(uid, new XenoFortifyActionEvent { Performer = uid });
            Assert.That(entities.GetComponent<XenoFortifyComponent>(uid).Fortified);
            Assert.That(Hit(projectile.ArmorPenetration), Is.InRange(1f, standard - 1f));
            Assert.That(Hit(1), Is.EqualTo(23f));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Changing a suit without moving switches to and from the armored weed multiplier.</summary>
    [TestCase("WGXenoWeedsWild", 0.9f, 0.95f)]
    [TestCase("XenoWeeds", 0.8f, 0.85f)]
    [TestCase("WGXenoHiveWeedsCoreWild", 0.65f, 0.75f)]
    public async Task WeedSpeed(string id, float bare, float armored)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        var inventory = server.System<InventorySystem>();
        EntityUid human = default;
        float Speed() => entities.GetComponent<MovementSpeedModifierComponent>(human).CurrentSprintSpeed;
        float dry = 0, suited = 0;
        await server.WaitAssertion(() =>
        {
            human = entities.SpawnEntity("MobHuman", map.GridCoords);
            dry = Speed();
            var suit = entities.SpawnEntity("ClothingOuterHardsuitM82c", map.GridCoords);
            Assert.That(inventory.TryEquip(human, suit, "outerClothing", force: true));
        });
        await pair.RunTicksSync(5);
        await server.WaitPost(() =>
        {
            suited = Speed();
            entities.SpawnEntity(id, map.GridCoords);
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(Speed(), Is.EqualTo(suited * armored).Within(0.01f));
            Assert.That(inventory.TryUnequip(human, "outerClothing", force: true));
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() => Assert.That(Speed(), Is.EqualTo(dry * bare).Within(0.01f)));
        await pair.CleanReturnAsync();
    }

    /// <summary>Taking another hit restarts the health delay, while plasma continues to refill.</summary>
    [TestCase("WGXenoWeedsWild", 0.25f)]
    [TestCase("WGXenoHiveWeedsCoreWild", 0.5f)]
    public async Task WeedRecovery(string id, float perTick)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid drone = default;
        void Hit() => server.System<DamageableSystem>().TryChangeDamage(drone,
            new DamageSpecifier { DamageDict = { ["Blunt"] = 20 } }, true);
        float Damage() => entities.GetComponent<DamageableComponent>(drone).TotalDamage.Float();
        await server.WaitPost(() =>
        {
            entities.SpawnEntity(id, map.GridCoords);
            drone = entities.SpawnEntity("WGTestRecoveringDrone", map.GridCoords);
            entities.RemoveComponent<WGXenoVacuumComponent>(drone);
            Hit();
        });
        await pair.RunSeconds(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.GetComponent<XenoPlasmaComponent>(drone).Plasma, Is.GreaterThan(FixedPoint2.Zero));
            Assert.That(Damage(), Is.EqualTo(20));
            Hit();
        });
        await pair.RunSeconds(4);
        await server.WaitAssertion(() => Assert.That(Damage(), Is.EqualTo(40)));
        await pair.RunSeconds(4);
        await server.WaitAssertion(() =>
            Assert.That(40 - Damage(), Is.InRange(3 * perTick, 4 * perTick)));
        await pair.CleanReturnAsync();
    }

    /// <summary>A wounded drone has half a second of grace and cannot stand back up during the healing delay.</summary>
    [Test]
    public async Task CriticalRecovery()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        var states = server.System<MobStateSystem>();
        EntityUid drone = default;
        await server.WaitPost(() =>
        {
            entities.SpawnEntity("WGXenoWeedsWild", map.GridCoords);
            drone = entities.SpawnEntity("CMXenoDrone", map.GridCoords);
            entities.RemoveComponent<WGXenoVacuumComponent>(drone);
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            server.System<DamageableSystem>().TryChangeDamage(drone,
                new DamageSpecifier { DamageDict = { ["Blunt"] = 220 } }, true);
            Assert.That(states.IsAlive(drone));
        });
        await pair.RunSeconds(1);
        await server.WaitAssertion(() => Assert.That(states.IsCritical(drone)));
        await pair.RunSeconds(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(states.IsCritical(drone));
            Assert.That(entities.GetComponent<DamageableComponent>(drone).TotalDamage.Float(), Is.EqualTo(220));
        });
        await pair.RunSeconds(3);
        await server.WaitAssertion(() => Assert.That(states.IsAlive(drone)));
        await pair.CleanReturnAsync();
    }

    /// <summary>Only xenonid chitin receives the premium. A specimen can be sold instead of researched.</summary>
    [Test]
    public async Task SpoilsPrices()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            double Price(string id) => server.System<PricingSystem>().GetPrice(server.EntMan.SpawnEntity(id, map.GridCoords));
            Assert.That(Price("ChitinChunk"), Is.EqualTo(2500));
            Assert.That(Price("WGXenoChitinChunk"), Is.EqualTo(6000));
            Assert.That(Price("WGXenoRoyalJellyJar"), Is.GreaterThanOrEqualTo(13500));
            Assert.That(Price("WGXenoEggStasisCaseSealed"), Is.GreaterThanOrEqualTo(22500));
            Assert.That(Price("WGXenoHeartSpecimenT1"), Is.GreaterThanOrEqualTo(13500));
            Assert.That(Price("WGXenoHeartSpecimenT2"), Is.GreaterThanOrEqualTo(27000));
            Assert.That(Price("WGXenoHeartSpecimenT3"), Is.GreaterThanOrEqualTo(45000));
            Assert.That(Price("WGXenoHeartSpecimenTQ"), Is.GreaterThanOrEqualTo(108000));
        });
        await pair.CleanReturnAsync();
    }
}
