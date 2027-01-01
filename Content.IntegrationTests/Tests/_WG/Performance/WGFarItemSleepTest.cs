#nullable enable
using System.Numerics;
using Content.Server._WG.Performance;
using Content.Shared.Throwing;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>Checks that wreckage drifting far from every player is stopped, and nothing else is.</summary>
[TestFixture]
[TestOf(typeof(WGFarItemSleepSystem))]
public sealed class WGFarItemSleepTest
{
    private const string Item = "SheetSteel1";

    [Test]
    public async Task OnlyFarDriftingItemsSleep()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var physics = server.System<SharedPhysicsSystem>();
        var system = server.System<WGFarItemSleepSystem>();
        var map = await pair.CreateTestMap();
        var range = server.CfgMan.GetCVar(WGFarItemSleepCVars.Range);
        EntityUid far = default;

        try
        {
            await server.WaitAssertion(() =>
            {
                server.PlayerMan.SetAttachedEntity(pair.Player!, em.SpawnAttachedTo("MobHuman", map.GridCoords));

                far = Drift(Item, range + 50f);
                var near = Drift(Item, range - 20f);
                var mouse = Drift("MobMouse", range + 60f);
                var thrown = Drift(Item, range + 70f);
                em.EnsureComponent<ThrownItemComponent>(thrown);
                var aboard = em.SpawnAttachedTo(Item, map.GridCoords);
                physics.SetLinearVelocity(aboard, new Vector2(3f, 0f));
                Assert.That(Awake(aboard), "The item aboard never moved, so the test proves nothing.");

                server.CfgMan.SetCVar(WGFarItemSleepCVars.Range, 0f);
                Assert.That(system.SleepFar(), Is.Zero, "The cvar at 0 should leave every item alone.");
                Assert.That(Awake(far));

                server.CfgMan.SetCVar(WGFarItemSleepCVars.Range, range);
                Assert.That(system.SleepFar(), Is.GreaterThan(0));
                Assert.Multiple(() =>
                {
                    Assert.That(Awake(far), Is.False, "The far item still drifts.");
                    Assert.That(Awake(near), "An item a player is near was stopped.");
                    Assert.That(Awake(mouse), "A mob was stopped.");
                    Assert.That(Awake(thrown), "An item still flying from a throw was stopped.");
                    Assert.That(Awake(aboard), "An item on a grid was stopped.");
                });
            });

            var position = Vector2.Zero;
            await server.WaitPost(() => position = server.System<SharedTransformSystem>().GetWorldPosition(far));
            await pair.RunTicksSync(30);

            await server.WaitAssertion(() =>
            {
                Assert.That(em.EntityExists(far), "The far item was deleted.");
                Assert.That(Awake(far), Is.False, "The far item woke again by itself.");
                Assert.That(server.System<SharedTransformSystem>().GetWorldPosition(far), Is.EqualTo(position), "The far item still moves.");
                Assert.That(physics.WakeBody(far), "Nothing can wake the far item.");
            });
        }
        finally
        {
            await server.WaitPost(() => server.CfgMan.SetCVar(WGFarItemSleepCVars.Range, range));
        }

        await pair.CleanReturnAsync();
        return;

        bool Awake(EntityUid uid) => em.GetComponent<PhysicsComponent>(uid).Awake;

        // Out along x from the player's grid, moving off it.
        EntityUid Drift(string prototype, float distance)
        {
            var uid = em.Spawn(prototype, new MapCoordinates(distance, 0f, map.MapId));
            physics.SetLinearVelocity(uid, new Vector2(3f, 0f));
            Assert.That(Awake(uid), $"{prototype} at {distance} m never moved, so the test proves nothing.");
            return uid;
        }
    }
}
