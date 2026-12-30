#nullable enable
using Content.Shared._WG.Modsuits.Modules;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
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

    /// <summary>A mech or vehicle weapon carried to be mounted stays where it is put down.</summary>
    [TestCase("WeaponMechCombatMissileRack6")]
    [TestCase("VehicleTankFlamer")]
    public async Task NeckHarnessLeavesMountedWeapons(string weapon)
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
            gun = entMan.SpawnAttachedTo(weapon, map.GridCoords);
            var harness = entMan.SpawnAttachedTo("WGClothingNeckMagneticHarness", map.GridCoords);

            Assert.That(inventory.TryEquip(mob, harness, "neck", silent: true, force: true), Is.True);
            Assert.That(hands.TryPickupAnyHand(mob, gun), Is.True, "Precondition: it can't be carried.");
            Assert.That(entMan.HasComponent<ModMagnetizedGunComponent>(gun), Is.False, "The harness bound it.");
            Assert.That(hands.TryDrop(mob, gun, checkActionBlocker: false), Is.True);
        });

        await server.WaitRunTicks(60);

        await server.WaitAssertion(() => Assert.That(hands.IsHolding(mob, gun), Is.False, "It came back to the hands."));

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A client predicting the harness on and off resets its prediction without changing the components it is
    /// walking. Doing so logs an error, which fails the test.
    /// </summary>
    [Test]
    public async Task PredictingClientPutsTheHarnessOnAndOff()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var hands = entMan.System<SharedHandsSystem>();
        var map = await pair.CreateTestMap();
        EntityUid mob = default, harness = default;

        await server.WaitAssertion(() =>
        {
            mob = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            harness = entMan.SpawnAttachedTo("WGClothingNeckMagneticHarness", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, mob);
            Assert.That(hands.TryPickupAnyHand(mob, harness), Is.True);
        });

        var clientHands = client.EntMan.System<SharedHandsSystem>();
        bool Ready() => client.AttachedEntity is { } body && body == pair.ToClientUid(mob)
            && clientHands.IsHolding(body, pair.ToClientUid(harness));
        for (var tick = 0; tick < 300 && !Ready(); tick++)
            await pair.RunTicksSync(1);
        Assert.That(Ready(), "The client never got its body with the harness in hand.");

        // On from the active hand, then off into it: the client predicts both and resets on the states in between.
        foreach (var worn in new[] { true, false })
        {
            await client.WaitPost(() => client.EntMan.RaisePredictiveEvent(new UseSlotNetworkMessage("neck")));

            bool OnServer() => entMan.HasComponent<ModMagneticHarnessComponent>(mob);
            bool OnClient() => client.EntMan.HasComponent<ModMagneticHarnessComponent>(pair.ToClientUid(mob));
            for (var tick = 0; tick < 300 && (OnServer() != worn || OnClient() != worn); tick++)
                await pair.RunTicksSync(1);

            // The client predicts at once, so it still has to take the server's states and reset on them.
            await pair.RunTicksSync(15);
            Assert.That(OnServer(), Is.EqualTo(worn), "server");
            Assert.That(OnClient(), Is.EqualTo(worn), "client");
        }

        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, null));
        await pair.CleanReturnAsync();
    }
}
