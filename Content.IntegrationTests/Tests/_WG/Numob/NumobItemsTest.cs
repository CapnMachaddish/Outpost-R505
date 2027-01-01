using System.Linq;
using Content.Server._WG.Numob;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Whitelist;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Numob;

/// <summary>
/// A kit mob reloads only from its own or loose ammo, a pump gun full of spent shells is racked clear before loading,
/// and a hypo of poison isn't taken for medicine.
/// </summary>
[TestFixture]
[TestOf(typeof(MobInventorySystem))]
public sealed class NumobItemsTest
{
    // An NF mercenary, whose kit is a pistol with magazines.
    private const string Mob = "MobMercenarySoldierPistol";

    [Test]
    public async Task LoadSkipsAmmoSomeoneHoldsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var mob = await SpawnArmed(pair, map.GridCoords);

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var inventory = entMan.System<MobInventorySystem>();
            var hands = entMan.System<SharedHandsSystem>();
            Assert.That(inventory.TryGetHeldGun(mob, out var gun), "the mercenary holds no kit gun");

            var player = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            var magazine = entMan.SpawnAttachedTo("Magazine45_ACPPistolFMJ", map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(player, magazine), "the player could not hold the magazine");

            var comp = entMan.GetComponent<MobInventoryComponent>(mob);
            Assert.Multiple(() =>
            {
                Assert.That(entMan.System<MobItemUseSystem>().IsFree(mob, magazine), Is.False,
                    "a magazine in a player's hand counts as free");
                Assert.That(inventory.Load((mob, comp), gun, magazine), Is.False, "the mob loaded the player's magazine");
                Assert.That(hands.IsHolding(player, magazine), "the magazine left the player's hand");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PumpGunSpentShellsAreClearedTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var mob = await SpawnArmed(pair, map.GridCoords);

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var inventory = entMan.System<MobInventorySystem>();
            var hands = entMan.System<SharedHandsSystem>();
            var interaction = entMan.System<SharedInteractionSystem>();

            // A Kammerer (autoCycle false) fired dry: its tube holds only spent shells.
            var gun = entMan.SpawnAttachedTo("WeaponShotgunKammerer", map.GridCoords);
            var ballistic = entMan.GetComponent<BallisticAmmoProviderComponent>(gun);
            entMan.System<SharedGunSystem>().SetBallisticUnspawned((gun, ballistic), 0);
            for (var i = 0; i < ballistic.Capacity; i++)
            {
                var shell = entMan.SpawnAttachedTo(ballistic.Proto!, map.GridCoords);
                entMan.GetComponent<CartridgeAmmoComponent>(shell).Spent = true;
                interaction.InteractUsing(mob, shell, gun, map.GridCoords, false, false);
            }

            foreach (var held in hands.EnumerateHeld(mob).ToArray())
            {
                hands.TryDrop(mob, held, checkActionBlocker: false);
            }

            Assert.That(hands.TryPickupAnyHand(mob, gun), "the mob could not hold the shotgun");
            Assert.That(inventory.IsFull(gun), "a tube of spent shells has room, which the gun refuses");

            inventory.ClearSpent(mob, gun);
            Assert.That(inventory.IsFull(gun), Is.False, "spent shells were left in the tube");

            var round = entMan.SpawnAttachedTo(ballistic.Proto!, map.GridCoords);
            var comp = entMan.GetComponent<MobInventoryComponent>(mob);
            Assert.That(inventory.Load((mob, comp), gun, round), "a fresh shell did not go in");
            Assert.That(inventory.GetAmmo(gun), Is.EqualTo(1));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PoisonHypoIsNotMedicineTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var mob = await SpawnArmed(pair, map.GridCoords);

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var items = entMan.System<MobItemUseSystem>();
            var use = entMan.GetComponent<MobItemUseComponent>(mob);
            var whitelist = new EntityWhitelist { Components = new[] { "Hypospray" } };

            var hypo = Hypo(entMan, map.GridCoords, "Toxin");
            Assert.That(items.TryFindItem((mob, use), whitelist, true, out _, false), Is.False,
                "a hypo of toxin was taken for medicine");

            entMan.DeleteEntity(hypo);
            Hypo(entMan, map.GridCoords, "Bicaridine");
            Assert.That(items.TryFindItem((mob, use), whitelist, true, out _, false), Is.True,
                "a hypo of bicaridine was passed over");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A converted mercenary, given a tick for its kit.</summary>
    private static async Task<EntityUid> SpawnArmed(Pair.TestPair pair, Robust.Shared.Map.EntityCoordinates coordinates)
    {
        EntityUid mob = default;
        await pair.Server.WaitPost(() =>
        {
            mob = pair.Server.EntMan.SpawnAttachedTo(Mob, coordinates);
            pair.Server.EntMan.AddComponent<NumobComponent>(mob);
        });

        await pair.Server.WaitRunTicks(2);
        return mob;
    }

    private static EntityUid Hypo(IEntityManager entMan, Robust.Shared.Map.EntityCoordinates coordinates, string reagent)
    {
        var hypo = entMan.SpawnAttachedTo("Hypospray", coordinates);
        var solutions = entMan.System<SharedSolutionContainerSystem>();
        Assert.That(solutions.TryGetSolution(hypo, "hypospray", out var solution, out _));
        Assert.That(solutions.TryAddReagent(solution!.Value, reagent, 10));
        return hypo;
    }
}
