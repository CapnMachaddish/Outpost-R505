using System.Collections.Generic;
using System.Numerics;
using Content.Server._WG.EntityCensus;
using Content.Server.Physics.Controllers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests._WG.EntityCensus;

/// <summary>Checks the physics census sorts awake bodies into moving, resting, off-grid and no-sleep buckets.</summary>
[TestFixture]
[TestOf(typeof(WGPhysicsCensusSystem))]
public sealed class PhysicsCensusTest
{
    private const string Prototype = "CrowbarRed";

    [Test]
    public async Task SortsAwakeBodies()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var physics = server.System<SharedPhysicsSystem>();
        var census = server.System<WGPhysicsCensusSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var before = census.TakeNow();

            // Off any grid, far from the test grid: one drifting, one held awake at rest.
            var drifting = entMan.SpawnEntity(Prototype, new MapCoordinates(500f, 500f, map.MapId));
            var drifter = entMan.GetComponent<PhysicsComponent>(drifting);
            physics.SetLinearVelocity(drifting, new Vector2(3f, 0f), body: drifter);

            var resting = entMan.SpawnEntity(Prototype, new MapCoordinates(520f, 500f, map.MapId));
            var rester = entMan.GetComponent<PhysicsComponent>(resting);
            physics.SetSleepingAllowed(resting, rester, false);
            physics.WakeBody(resting, body: rester);

            // 5 cm/s is inside the solver's sleep tolerance (a squared speed of 0.01), 20 cm/s is just over it.
            var creeping = entMan.SpawnEntity(Prototype, new MapCoordinates(540f, 500f, map.MapId));
            physics.SetLinearVelocity(creeping, new Vector2(0.05f, 0f));
            physics.WakeBody(creeping);
            entMan.EnsureComponent<PilotedShuttleComponent>(creeping).ActiveSources = 1;

            var jittering = entMan.SpawnEntity(Prototype, new MapCoordinates(560f, 500f, map.MapId));
            physics.SetLinearVelocity(jittering, new Vector2(0.2f, 0f));

            var after = census.TakeNow();
            int Added(WGAwakeBucket bucket) => after.Buckets[(int) bucket] - before.Buckets[(int) bucket];

            Assert.Multiple(() =>
            {
                Assert.That(after.Buckets[(int) WGAwakeBucket.Total], Is.EqualTo(physics.AwakeBodies.Count));
                Assert.That(Added(WGAwakeBucket.Total), Is.EqualTo(4));
                Assert.That(Added(WGAwakeBucket.Moving), Is.EqualTo(2));
                Assert.That(Added(WGAwakeBucket.Resting), Is.EqualTo(2));
                Assert.That(Added(WGAwakeBucket.Jitter), Is.EqualTo(1));
                Assert.That(Added(WGAwakeBucket.Fast), Is.EqualTo(0));
                Assert.That(Added(WGAwakeBucket.PilotedIdle), Is.EqualTo(1));
                Assert.That(Added(WGAwakeBucket.NoSleep), Is.EqualTo(1));
                Assert.That(Added(WGAwakeBucket.OffGrid), Is.EqualTo(4));
                Assert.That(after.Moving.GetValueOrDefault(Prototype) - before.Moving.GetValueOrDefault(Prototype),
                    Is.EqualTo(2));
                Assert.That(WGPhysicsCensusSystem.Describe(after), Does.Contain(Prototype));
            });

            entMan.DeleteEntity(drifting);
            entMan.DeleteEntity(resting);
            entMan.DeleteEntity(creeping);
            entMan.DeleteEntity(jittering);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Bodies with no player near their bounds count as far, and a piloted one far as piloted far.</summary>
    [Test]
    public async Task CountsBodiesFarFromPlayers()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var physics = server.System<SharedPhysicsSystem>();
        var census = server.System<WGPhysicsCensusSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var player = entMan.SpawnEntity("MobHuman", new MapCoordinates(0f, 0f, map.MapId));
            Assert.That(server.PlayerMan.SetAttachedEntity(pair.Player!, player), Is.True);
            var before = census.TakeNow();

            // Within the 96 m default of the player, then beyond it.
            var near = entMan.SpawnEntity(Prototype, new MapCoordinates(50f, 0f, map.MapId));
            physics.SetLinearVelocity(near, new Vector2(3f, 0f));

            var far = entMan.SpawnEntity(Prototype, new MapCoordinates(300f, 0f, map.MapId));
            physics.SetLinearVelocity(far, new Vector2(3f, 0f));

            var farResting = entMan.SpawnEntity(Prototype, new MapCoordinates(320f, 0f, map.MapId));
            var rester = entMan.GetComponent<PhysicsComponent>(farResting);
            physics.SetSleepingAllowed(farResting, rester, false);
            physics.WakeBody(farResting, body: rester);
            entMan.EnsureComponent<PilotedShuttleComponent>(farResting).ActiveSources = 1;

            var after = census.TakeNow();
            int Added(WGAwakeBucket bucket) => after.Buckets[(int) bucket] - before.Buckets[(int) bucket];

            Assert.Multiple(() =>
            {
                Assert.That(Added(WGAwakeBucket.Total), Is.EqualTo(3));
                Assert.That(Added(WGAwakeBucket.Far), Is.EqualTo(2));
                Assert.That(Added(WGAwakeBucket.MovingFar), Is.EqualTo(1));
                Assert.That(Added(WGAwakeBucket.PilotedFar), Is.EqualTo(1));
            });

            server.PlayerMan.SetAttachedEntity(pair.Player!, null);
            entMan.DeleteEntity(near);
            entMan.DeleteEntity(far);
            entMan.DeleteEntity(farResting);
            entMan.DeleteEntity(player);
        });

        await pair.CleanReturnAsync();
    }
}
