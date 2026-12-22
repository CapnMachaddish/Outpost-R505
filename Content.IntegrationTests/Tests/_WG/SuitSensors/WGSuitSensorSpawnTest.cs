#nullable enable
using Content.Server._WG.SuitSensors;
using Content.Server.Medical.SuitSensors;
using Content.Shared._WG.SuitSensors;
using Content.Shared.Inventory;
using Content.Shared.Medical.SuitSensor;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.SuitSensors;

/// <summary>A player's sensor setting reaches the uniform they wear, but not locked sensors or values not on offer.</summary>
[TestFixture]
[TestOf(typeof(WGSuitSensorSpawnSystem))]
public sealed class WGSuitSensorSpawnTest
{
    private const string Locked = "WGTestLockedSensorUniform";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGTestLockedSensorUniform
  parent: ClothingUniformJumpsuitColorGrey
  components:
  - type: SuitSensor
    randomMode: false
    controlsLocked: true
    mode: SensorCords
";

    [Test]
    public async Task SettingReachesTheUniform()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var system = server.System<WGSuitSensorSpawnSystem>();
            var inventory = server.System<InventorySystem>();
            var body = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var uniform = entMan.SpawnAttachedTo("ClothingUniformJumpsuitColorGrey", map.GridCoords);
            Assert.That(inventory.TryEquip(body, uniform, "jumpsuit", silent: true, force: true));
            var sensor = entMan.GetComponent<SuitSensorComponent>(uniform);

            foreach (var mode in new[] { SuitSensorMode.SensorOff, SuitSensorMode.SensorVitals, SuitSensorMode.SensorCords })
            {
                system.Apply(body, (int) mode);
                Assert.That(sensor.Mode, Is.EqualTo(mode));
            }

            system.Apply(body, WGSuitSensorCVars.AsMade);
            Assert.That(sensor.Mode, Is.EqualTo(SuitSensorMode.SensorCords), "as issued must change nothing.");
            system.Apply(body, 250);
            Assert.That(sensor.Mode, Is.EqualTo(SuitSensorMode.SensorCords), "a value not on offer must change nothing.");

            Assert.That(inventory.TryUnequip(body, "jumpsuit", silent: true, force: true));
            var locked = entMan.SpawnAttachedTo(Locked, map.GridCoords);
            Assert.That(inventory.TryEquip(body, locked, "jumpsuit", silent: true, force: true));
            system.Apply(body, (int) SuitSensorMode.SensorOff);
            Assert.That(entMan.GetComponent<SuitSensorComponent>(locked).Mode, Is.EqualTo(SuitSensorMode.SensorCords), "locked sensors must stay.");

            entMan.DeleteEntity(body);
            entMan.DeleteEntity(uniform);
        });

        await pair.CleanReturnAsync();
    }
}
