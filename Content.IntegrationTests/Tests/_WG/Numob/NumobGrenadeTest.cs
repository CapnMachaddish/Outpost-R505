using System.Collections.Generic;
using System.Numerics;
using Content.Server._WG.Numob;
using Content.Shared.Explosion.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Numob;

/// <summary>
/// A numob mob outside any family's grenade rules throws at the hostile it lost round a corner, from the spot it last
/// saw it, never with a friend in the blast, and lets go of the armed grenade when its task ends.
/// </summary>
[TestFixture]
[TestOf(typeof(MobGrenadeSystem))]
public sealed class NumobGrenadeTest
{
    // An NF mercenary: its Humanoid trait uses items, and its kit has pockets.
    private const string Mob = "MobMercenarySoldierPistol";

    private static readonly MobGrenadeRules Rules = new(4.5f, 9f, 8f, 3f, 2f, 10f, 1.5f);

    [Test]
    public async Task MobThrowsAtTheHostileItLostTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        var entMan = server.EntMan;
        var timing = server.ResolveDependency<IGameTiming>();
        var grid = map.Grid.Owner;
        EntityUid hostile = default, careful = default, thrower = default;

        await server.WaitPost(() =>
        {
            var inventory = entMan.System<InventorySystem>();
            var tiles = new List<(Vector2i, Tile)>();
            for (var x = 0; x < 14; x++)
            {
                for (var y = 0; y < 11; y++)
                {
                    tiles.Add((new Vector2i(x, y), map.Tile.Tile));
                }
            }

            entMan.System<SharedMapSystem>().SetTiles(map.Grid, map.Grid.Comp, tiles);

            // A wall between the thrower's corner and the hostile, open at its left end.
            for (var x = 5; x < 13; x++)
            {
                entMan.SpawnAttachedTo("WallSolid", new EntityCoordinates(grid, new Vector2(x + 0.5f, 4.5f)));
            }

            hostile = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, new Vector2(8.5f, 6.5f)));

            EntityUid Thrower()
            {
                var at = new EntityCoordinates(grid, new Vector2(1.5f, 1.5f));
                var mob = entMan.SpawnAttachedTo(Mob, at);
                entMan.AddComponent<NumobComponent>(mob);
                inventory.TryUnequip(mob, "pocket2", silent: true, force: true);
                inventory.TryEquip(mob, entMan.SpawnAttachedTo("ExGrenade", at), "pocket2", silent: true, force: true);
                return mob;
            }

            careful = Thrower();
            thrower = Thrower();
        });

        // Its body grows its hands a tick after it spawns, and it must have lost sight of the hostile after the
        // round began.
        await server.WaitRunTicks(2);
        while (timing.CurTime < TimeSpan.FromSeconds(6))
        {
            await server.WaitRunTicks(30);
        }

        await server.WaitAssertion(() =>
        {
            var grenades = entMan.System<MobGrenadeSystem>();
            var inventory = entMan.System<InventorySystem>();
            var hands = entMan.System<SharedHandsSystem>();
            var xform = entMan.System<SharedTransformSystem>();
            var lastSeen = xform.GetMapCoordinates(hostile);

            // It lost sight of the hostile five seconds ago, and senses nothing new during the test.
            void LostSight(EntityUid mob)
            {
                Assert.That(entMan.GetComponent<NumobComponent>(mob).Live, "the mercenary did not run numob");
                Assert.That(entMan.HasComponent<MobItemUseComponent>(mob), "the mercenary uses no items");
                Assert.That(inventory.TryGetSlotEntity(mob, "pocket2", out _), "the grenade is not in its pocket");
                var senses = entMan.GetComponent<MobSensesComponent>(mob);
                senses.Hostile = hostile;
                senses.HostileVisible = false;
                senses.LastSeen = timing.CurTime - TimeSpan.FromSeconds(5);
                senses.LastSeenPosition = entMan.System<NumobSystem>().Anchor(lastSeen);
                senses.NextSense = timing.CurTime + TimeSpan.FromHours(1);
            }

            // A friend beside the hostile is in the blast of every spot that reaches it.
            var friend = entMan.SpawnAttachedTo(Mob, new EntityCoordinates(grid, new Vector2(6.5f, 6.5f)));
            LostSight(careful);
            Assert.That(grenades.TryPlan(careful, Rules, out _, out _, out _), Is.False, "it threw with a friend in the blast");
            entMan.DeleteEntity(friend);
            entMan.DeleteEntity(careful);

            // The other thrower, since one that found nowhere waits before it looks again.
            LostSight(thrower);
            Assert.That(grenades.TryPlan(thrower, Rules, out var grenade, out var target, out var at), Is.True,
                "it found nowhere to throw round the corner");
            Assert.That(target.Uid, Is.EqualTo(hostile));
            Assert.That(target.Position, Is.EqualTo(lastSeen), "it did not aim where it last saw the hostile");
            var landing = xform.ToMapCoordinates(at).Position;
            Assert.That(Vector2.Distance(landing, lastSeen.Position), Is.LessThanOrEqualTo(Rules.LandNear));
            Assert.That(Vector2.Distance(landing, xform.GetWorldPosition(thrower)), Is.GreaterThan(Rules.BlastRadius),
                "it threw into its own blast");

            Assert.That(grenades.Ready(thrower, grenade, target.Uid, at, Rules, target.Position), Is.True);
            Assert.That(hands.IsHolding(thrower, grenade, out _), "the grenade is not in its hand");
            Assert.That(entMan.HasComponent<ActiveTimerTriggerComponent>(grenade), "the grenade is not armed");
            Assert.That(grenades.BlastHeld(hostile), "the hunt is not held off the blast");
            Assert.That(entMan.System<MobSensesSystem>().UnsafePursuit(thrower, hostile),
                "A non-crew mob should also hold outside a pending blast.");

            grenades.Release(thrower);
            Assert.That(entMan.HasComponent<MobArmedGrenadeComponent>(thrower), Is.False);
            Assert.That(hands.IsHolding(thrower, grenade, out _), Is.False, "it kept the armed grenade");
            entMan.DeleteEntity(grenade);
        });

        await pair.CleanReturnAsync();
    }
}
