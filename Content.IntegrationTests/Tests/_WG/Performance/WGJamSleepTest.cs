using System.Numerics;
using Content.Server._WG.Performance;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>Checks an item jammed inside walls, which the solver never lets sleep, is put to sleep and kept.</summary>
[TestFixture]
[TestOf(typeof(WGJamSleepSystem))]
public sealed class WGJamSleepTest
{
    private const string Item = "SheetSteel1";

    [Test]
    public async Task JammedItemSleepsAndMovingOneDoesNot()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var physics = server.System<SharedPhysicsSystem>();
        var jam = server.System<WGJamSleepSystem>();
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        var seconds = server.CfgMan.GetCVar(WGJamSleepCVars.Seconds);
        var range = server.CfgMan.GetCVar(WGFarItemSleepCVars.Range);
        EntityUid jammed = default;
        EntityUid drifting = default;

        try
        {
            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(WGJamSleepCVars.Seconds, 0f);
                // No player is near the drifting item, which would stop it by itself.
                server.CfgMan.SetCVar(WGFarItemSleepCVars.Range, 0f);
                var maps = server.System<SharedMapSystem>();
                for (var x = 0; x < 5; x++)
                for (var y = 0; y < 5; y++)
                {
                    maps.SetTile(grid, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);
                    em.SpawnAttachedTo("WallSolid", new EntityCoordinates(grid, x + 0.5f, y + 0.5f));
                }

                jammed = em.SpawnAttachedTo(Item, new EntityCoordinates(grid, 2.6f, 2.7f));
                physics.WakeBody(jammed);
                drifting = em.Spawn(Item, new MapCoordinates(500f, 500f, map.MapId));
                physics.SetLinearDamping(drifting, em.GetComponent<PhysicsComponent>(drifting), 0f);
                physics.SetLinearVelocity(drifting, new Vector2(3f, 0f));
            });
            await pair.RunSeconds(4);

            await server.WaitAssertion(() =>
            {
                var body = em.GetComponent<PhysicsComponent>(jammed);
                Assert.That(body.Awake, "The solver let the jammed item sleep, so the test proves nothing.");
                Assert.That(body.LinearVelocity.Length(), Is.LessThan(0.1f), "The jammed item isn't at rest.");
                Assert.That(jam.SleepJammed(), Is.Zero, "The cvar at 0 should leave every body alone.");

                server.CfgMan.SetCVar(WGJamSleepCVars.Seconds, 2f);
                Assert.That(jam.SleepJammed(), Is.GreaterThan(0));
                Assert.That(body.Awake, Is.False, "The jammed item is still awake.");
                Assert.That(em.GetComponent<PhysicsComponent>(drifting).Awake, "A moving item was put to sleep.");
                server.CfgMan.SetCVar(WGJamSleepCVars.Seconds, 0f);
            });
            await pair.RunSeconds(3);

            await server.WaitAssertion(() =>
            {
                Assert.That(em.EntityExists(jammed), "The jammed item was deleted.");
                var body = em.GetComponent<PhysicsComponent>(jammed);
                Assert.That(body.Awake, Is.False, "The jammed item woke again by itself.");
                Assert.That(physics.WakeBody(jammed), "Nothing can wake the jammed item.");
                Assert.That(body.Awake);
            });
        }
        finally
        {
            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(WGJamSleepCVars.Seconds, seconds);
                server.CfgMan.SetCVar(WGFarItemSleepCVars.Range, range);
            });
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>An item pinched in a wall that keeps jittering on the spot, so is never at rest, sleeps too (feedback 2140).</summary>
    [Test]
    public async Task JitteringItemSleeps()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var physics = server.System<SharedPhysicsSystem>();
        var jam = server.System<WGJamSleepSystem>();
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        EntityUid item = default;

        await server.WaitPost(() =>
        {
            var maps = server.System<SharedMapSystem>();
            for (var x = 0; x < 5; x++)
            for (var y = 0; y < 5; y++)
            {
                maps.SetTile(grid, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);
                em.SpawnAttachedTo("WallSolid", new EntityCoordinates(grid, x + 0.5f, y + 0.5f));
            }

            item = em.SpawnAttachedTo(Item, new EntityCoordinates(grid, 2.6f, 2.7f));
        });

        // Shoved back and forth every tick, past the 10 seconds it must jitter for and the 5 between checks.
        var ticks = pair.SecondsToTicks(16);
        for (var i = 0; i < ticks; i++)
        {
            var shove = new Vector2(i % 2 == 0 ? 0.3f : -0.3f, 0f);
            await server.WaitPost(() =>
            {
                physics.WakeBody(item);
                physics.SetLinearVelocity(item, shove);
            });
            await pair.RunTicksSync(1);
        }

        await server.WaitAssertion(() =>
        {
            physics.WakeBody(item);
            physics.SetLinearVelocity(item, new Vector2(0.3f, 0f));
            var body = em.GetComponent<PhysicsComponent>(item);
            Assert.That(body.SleepTime, Is.LessThan(1f), "The item came to rest, so the test proves nothing.");
            Assert.That(jam.SleepJammed(), Is.GreaterThan(0));
            Assert.That(body.Awake, Is.False, "The jittering item is still awake.");
        });

        await pair.CleanReturnAsync();
    }
}
