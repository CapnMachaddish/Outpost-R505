#nullable enable
using Content.Shared._WG.Modsuits.Modules;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Modsuits;

/// <summary>The neck harness catches a dropped gun in suit storage while it is worn, without a modsuit.</summary>
[TestFixture]
[TestOf(typeof(ModMagneticHarnessSystem))]
public sealed class NeckHarnessTest
{
    [Test]
    public async Task NeckHarnessCatchesDroppedGun()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var hands = entMan.System<SharedHandsSystem>();
        var inventory = entMan.System<InventorySystem>();
        var map = await pair.CreateTestMap();
        EntityUid mob = default, gun = default;

        await server.WaitAssertion(() =>
        {
            mob = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            gun = entMan.SpawnAttachedTo("WeaponPistolMk58", map.GridCoords);
            var harness = entMan.SpawnAttachedTo("WGClothingNeckMagneticHarness", map.GridCoords);

            Assert.That(inventory.TryEquip(mob, harness, "neck", silent: true, force: true), Is.True);
            Assert.That(hands.TryPickupAnyHand(mob, gun), Is.True);
            Assert.That(hands.TryDrop(mob, gun, checkActionBlocker: false), Is.True);
        });

        await server.WaitRunTicks(60);

        await server.WaitAssertion(() =>
        {
            Assert.That(inventory.TryGetSlotEntity(mob, "suitstorage", out var caught) && caught == gun, Is.True,
                "The dropped gun did not come back to suit storage.");

            Assert.That(inventory.TryUnequip(mob, "neck", silent: true, force: true), Is.True);
            Assert.That(entMan.HasComponent<ModMagneticHarnessComponent>(mob), Is.False, "It still catches guns after coming off.");
        });

        await pair.CleanReturnAsync();
    }
}
