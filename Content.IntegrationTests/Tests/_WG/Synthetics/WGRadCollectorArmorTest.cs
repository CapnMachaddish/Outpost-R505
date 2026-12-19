#nullable enable
using Content.Server._WG.Synthetics;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Synthetics;

/// <summary>Radiation reaching a chassis goes through the armour it wears first, as an organic body's does.</summary>
[TestFixture]
[TestOf(typeof(WGRadCollectorSystem))]
public sealed class WGRadCollectorArmorTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: ClothingOuterBase
  id: WGRadCollectorTestSuit
  components:
  - type: Armor
    modifiers:
      coefficients:
        Radiation: 0.25
";

    [Test]
    public async Task SuitShieldsChassis()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var map = await pair.CreateTestMap();
        var collector = server.System<WGRadCollectorSystem>();
        var inventory = server.System<InventorySystem>();

        await server.WaitAssertion(() =>
        {
            var ipc = entities.SpawnAttachedTo("MobIPC", map.GridCoords);
            Assert.That(collector.Shielded(ipc, 10f), Is.EqualTo(10f).Within(0.01f), "A bare chassis was shielded.");

            var suit = entities.SpawnAttachedTo("WGRadCollectorTestSuit", map.GridCoords);
            Assert.That(inventory.TryEquip(ipc, suit, "outerClothing", silent: true, force: true), "The suit didn't go on.");
            Assert.Multiple(() =>
            {
                Assert.That(collector.Shielded(ipc, 10f), Is.EqualTo(2.5f).Within(0.05f), "The suit didn't cut the rads.");
                Assert.That(collector.Shielded(ipc, 0.2f), Is.EqualTo(0.05f).Within(0.005f), "A trickle wasn't cut in proportion.");
            });

            entities.DeleteEntity(ipc);
        });

        await pair.CleanReturnAsync();
    }
}
