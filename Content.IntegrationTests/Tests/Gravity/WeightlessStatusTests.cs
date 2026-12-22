using Content.Server.Gravity;
using Content.Shared.Alert;
using Content.Shared.Gravity;
using Content.Shared.Inventory; // WOLFGATE: moon boots test
using Content.Shared.Item.ItemToggle; // WOLFGATE: moon boots test
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests.Gravity
{
    [TestFixture]
    [TestOf(typeof(GravitySystem))]
    [TestOf(typeof(GravityGeneratorComponent))]
    public sealed class WeightlessStatusTests
    {
        [TestPrototypes]
        private const string Prototypes = @"
- type: entity
  name: HumanWeightlessDummy
  id: HumanWeightlessDummy
  components:
  - type: Alerts
  - type: Physics
    bodyType: Dynamic
  - type: GravityAffected

- type: entity
  name: WeightlessGravityGeneratorDummy
  id: WeightlessGravityGeneratorDummy
  components:
  - type: GravityGenerator
  - type: PowerCharge
    windowTitle: gravity-generator-window-title
    idlePower: 50
    chargeRate: 1000000000 # Set this really high so it discharges in a single tick.
    activePower: 500
  - type: ApcPowerReceiver
    needsPower: false
  - type: UserInterface
";
        [Test]
        public async Task WeightlessStatusTest()
        {
            await using var pair = await PoolManager.GetServerClient();
            var server = pair.Server;

            var entityManager = server.ResolveDependency<IEntityManager>();
            var alertsSystem = server.ResolveDependency<IEntitySystemManager>().GetEntitySystem<AlertsSystem>();
            var weightlessAlert = SharedGravitySystem.WeightlessAlert;

            EntityUid human = default;

            var testMap = await pair.CreateTestMap();

            await server.WaitAssertion(() =>
            {
                human = entityManager.SpawnEntity("HumanWeightlessDummy", testMap.GridCoords);

                Assert.That(entityManager.TryGetComponent(human, out AlertsComponent alerts));
            });

            // Let WeightlessSystem and GravitySystem tick
            await pair.RunTicksSync(30);
            var generatorUid = EntityUid.Invalid;
            await server.WaitAssertion(() =>
            {
                // No gravity without a gravity generator
                Assert.That(alertsSystem.IsShowingAlert(human, weightlessAlert));

                generatorUid = entityManager.SpawnEntity("WeightlessGravityGeneratorDummy", entityManager.GetComponent<TransformComponent>(human).Coordinates);
            });

            // Let WeightlessSystem and GravitySystem tick
            await pair.RunTicksSync(60); // WOLFGATE(Performance): weightlessness now refreshes half a second after gravity changes

            await server.WaitAssertion(() =>
            {
                Assert.That(alertsSystem.IsShowingAlert(human, weightlessAlert), Is.False);

                // This should kill gravity
                entityManager.DeleteEntity(generatorUid);
            });

            await pair.RunTicksSync(60); // WOLFGATE(Performance): batched weightlessness refresh

            await server.WaitAssertion(() =>
            {
                Assert.That(alertsSystem.IsShowingAlert(human, weightlessAlert));
            });

            await pair.RunTicksSync(30);

            await pair.CleanReturnAsync();
        }

        // WOLFGATE START: moon boots change the cached weightlessness as they are toggled and taken off
        /// <summary>Moon boots make their wearer float on a grid with gravity, only while they are on.</summary>
        [Test]
        public async Task MoonBootsToggleWeightlessness()
        {
            await using var pair = await PoolManager.GetServerClient();
            var server = pair.Server;
            var entMan = server.EntMan;
            var gravity = server.System<GravitySystem>();
            var inventory = server.System<InventorySystem>();
            var toggle = server.System<ItemToggleSystem>();
            var testMap = await pair.CreateTestMap();
            EntityUid human = default;

            await server.WaitPost(() =>
            {
                gravity.EnableGravity(testMap.Grid);
                human = entMan.SpawnAttachedTo("MobHuman", testMap.GridCoords);
            });
            await pair.RunTicksSync(60);

            await server.WaitAssertion(() =>
            {
                Assert.That(gravity.IsWeightless(human), Is.False, "The grid has no gravity to cancel.");

                var boots = entMan.SpawnAttachedTo("NFClothingShoesBootsMoon", testMap.GridCoords);
                Assert.That(inventory.TryEquip(human, boots, "shoes", silent: true, force: true));
                Assert.That(gravity.IsWeightless(human), Is.False, "Boots that are off lifted their wearer.");

                Assert.That(toggle.TryActivate(boots, human));
                Assert.That(gravity.IsWeightless(human), Is.True, "Boots that are on do nothing.");

                Assert.That(toggle.TryDeactivate(boots, human));
                Assert.That(gravity.IsWeightless(human), Is.False, "Their wearer still floats once they are off.");

                Assert.That(toggle.TryActivate(boots, human));
                Assert.That(inventory.TryUnequip(human, "shoes", silent: true, force: true));
                Assert.That(gravity.IsWeightless(human), Is.False, "Their wearer still floats without them.");
            });

            await pair.CleanReturnAsync();
        }
        // WOLFGATE END
    }
}
