using Content.Server._Crescent.ShipShields;
using Content.Server._WG.ShipShields;
using Content.Server.Power.Components;
using Content.Shared._Crescent.ShipShields;
using Content.Shared._WG.ShipShields;
using Content.Shared.VendingMachines;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.ShipShields;

/// <summary>Checks the Rampart's field only stands on a ship with no gun bolted down.</summary>
[TestFixture]
public sealed class WGShipShieldUnarmedTest
{
    [TestCase("WeaponTurretL85Autocannon")]
    [TestCase("WeaponTurretSyndicate")]
    public async Task AnyGunHoldsTheFieldDown(string gunId)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var map = await pair.CreateTestMap();
        await pair.Server.WaitAssertion(() =>
        {
            var entities = pair.Server.EntMan;
            var transform = entities.System<SharedTransformSystem>();
            var system = entities.System<ShipShieldsSystem>();
            var panel = entities.System<WGShipShieldShuntSystem>();
            var grid = map.Grid.Owner;
            var uid = entities.SpawnAttachedTo("WGShieldGeneratorUnarmed", map.GridCoords);
            var emitter = entities.GetComponent<ShipShieldEmitterComponent>(uid);
            entities.GetComponent<ApcPowerReceiverComponent>(uid).Powered = true;

            system.Update(1.5f);
            Assert.That(emitter.Shield, Is.Not.Null, "An unarmed ship gets its field.");

            var gun = entities.SpawnAttachedTo(gunId, map.GridCoords);
            var gunXform = entities.GetComponent<TransformComponent>(gun);
            Assert.That(gunXform.Anchored, Is.True);
            system.Update(0.5f);
            Assert.Multiple(() =>
            {
                Assert.That(emitter.Shield, Is.Null, "A gun bolted down drops the field.");
                Assert.That(entities.HasComponent<ShipShieldedComponent>(grid), Is.False);
                Assert.That(system.GetWolfgateGunLockSeconds(grid), Is.Zero, "The interlock is no collapse.");
                Assert.That(panel.GetState(grid).RecoveryStatus, Is.EqualTo(WGShipShieldRecoveryStatus.Armed));
            });

            system.Update(1.5f);
            Assert.That(emitter.Shield, Is.Null, "The field stays down while the gun is there.");

            transform.Unanchor(gun, gunXform);
            system.Update(1.5f);
            Assert.That(emitter.Shield, Is.Not.Null, "With the gun unbolted the field comes back.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HoldsMoreThanASentinelAndIsSold()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        var map = await pair.CreateTestMap();
        await pair.Server.WaitAssertion(() =>
        {
            var entities = pair.Server.EntMan;
            var prototypes = pair.Server.ResolveDependency<IPrototypeManager>();
            var system = entities.System<ShipShieldsSystem>();
            var rampart = entities.SpawnAttachedTo("WGShieldGeneratorUnarmed", map.GridCoords);
            var capacity = system.GetWolfgateGeneratorStats(rampart, entities.GetComponent<ShipShieldEmitterComponent>(rampart)).Capacity;
            entities.DeleteEntity(rampart);
            var sentinel = entities.SpawnAttachedTo("ShieldGeneratorSmall", map.GridCoords);
            var plain = system.GetWolfgateGeneratorStats(sentinel, entities.GetComponent<ShipShieldEmitterComponent>(sentinel)).Capacity;
            entities.DeleteEntity(sentinel);

            Assert.Multiple(() =>
            {
                Assert.That(capacity, Is.EqualTo(40000f).Within(1f), "The power cap must not cut the capacity short.");
                Assert.That(capacity, Is.GreaterThan(plain));
                foreach (var vendor in new[] { "FlatpackVendInventory", "FlatpackVendPremiumInventory" })
                {
                    Assert.That(prototypes.Index<VendingMachineInventoryPrototype>(vendor).StartingInventory,
                        Does.ContainKey("WGFlatpackShieldUnarmed"), vendor);
                }
            });
        });
        await pair.CleanReturnAsync();
    }
}