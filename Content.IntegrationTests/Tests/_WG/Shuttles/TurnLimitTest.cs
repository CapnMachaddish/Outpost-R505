#nullable enable
using Content.Server._WG.Shuttles.Systems;
using Content.Server.Physics.Controllers;
using Content.Server.Shuttles.Components;
using Content.Shared._WG.Shuttles;
using Content.Shared.Movement.Systems;
using Content.Shared.Shuttles.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Shuttles;

/// <summary>A ship with a turn rate limit never turns itself faster, and slows to it when it already is.</summary>
[TestFixture]
public sealed class TurnLimitTest
{
    [Test]
    public async Task TheHelmHoldsTheTurnToItsLimit()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var limits = server.System<WGTurnLimitSystem>();
        var physics = server.System<SharedPhysicsSystem>();
        var ticks = (int) server.ResolveDependency<IGameTiming>().TickRate;
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;

        float Spin() => MathF.Abs(MathHelper.RadiansToDegrees(em.GetComponent<PhysicsComponent>(grid).AngularVelocity));

        await server.WaitPost(() =>
        {
            // About 2 rad/s² of turn, as if from gyroscopes.
            var body = em.GetComponent<PhysicsComponent>(grid);
            em.EnsureComponent<ShuttleComponent>(grid).AngularThrust = 2f / body.InvI;
            limits.SetLimit(grid, 20f);

            // The pilot is only an input source here, as the autopilot is.
            var pilot = em.SpawnAttachedTo(null, map.GridCoords);
            em.AddComponent<PilotComponent>(pilot).HeldButtons = ShuttleButtons.RotateLeft;
            server.System<MoverController>().AddPilot(grid, pilot);
        });

        await pair.RunTicksSync(ticks * 2);
        await server.WaitAssertion(() =>
        {
            Assert.That(Spin(), Is.EqualTo(20f).Within(1f), "Holding the turn key reaches the limit and stays there.");

            var body = em.GetComponent<PhysicsComponent>(grid);
            physics.SetAngularVelocity(grid, body.AngularVelocity * 5f, body: body);
        });

        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
            Assert.That(Spin(), Is.GreaterThan(50f), "A ship knocked past the limit slows with its own thrust, not at once."));

        await pair.RunTicksSync(ticks * 2);
        await server.WaitAssertion(() =>
        {
            Assert.That(Spin(), Is.EqualTo(20f).Within(1f));

            limits.SetLimit(grid, null);
            Assert.That(em.HasComponent<WGTurnLimitComponent>(grid), Is.False);
        });

        await pair.RunTicksSync(ticks * 2);
        await server.WaitAssertion(() => Assert.That(Spin(), Is.GreaterThan(60f), "Without a limit the ship turns as fast as it can."));

        await pair.CleanReturnAsync();
    }
}
