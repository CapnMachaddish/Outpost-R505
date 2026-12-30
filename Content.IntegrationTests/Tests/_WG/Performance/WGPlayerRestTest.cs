#nullable enable
using System.Numerics;
using Content.Server.Physics.Controllers;
using Content.Shared.Movement.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>A player asleep on a grid is left out of the mover walk until input, a push, a camera turn or a relay needs it.</summary>
[TestFixture]
[TestOf(typeof(MoverController))]
public sealed class WGPlayerRestTest
{
    [Test]
    public async Task RestEndsWhenThereIsSomethingToDo()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var mover = entMan.System<MoverController>();
        var physics = entMan.System<SharedPhysicsSystem>();
        var transform = entMan.System<SharedTransformSystem>();
        var map = await pair.CreateTestMap();
        var session = pair.Player!;
        var start = map.GridCoords.Offset(new Vector2(0.5f, 0.5f));

        EntityUid mob = default;
        await server.WaitPost(() =>
        {
            mob = entMan.SpawnAttachedTo("MobHuman", start);
            server.PlayerMan.SetAttachedEntity(session, mob);
        });
        await pair.RunTicksSync(60);

        // Laid back at the start and put to sleep.
        void Rest()
        {
            var body = entMan.GetComponent<PhysicsComponent>(mob);
            transform.SetCoordinates(mob, start);
            physics.SetLinearVelocity(mob, Vector2.Zero, body: body);
            physics.SetAngularVelocity(mob, 0f, body: body);
            physics.SetAwake((mob, body), false);
        }

        bool Resting() => mover.WGTryRest((mob, entMan.GetComponent<InputMoverComponent>(mob)));

        try
        {
            await server.WaitAssertion(() =>
            {
                Rest();
                Assert.That(Resting(), Is.True, "A player asleep on a grid with no input isn't at rest.");

                // A held direction moves it on the next step.
                mover.SetVelocityDirection((mob, entMan.GetComponent<InputMoverComponent>(mob)), Direction.North, 0, true);
                Assert.That(Resting(), Is.False, "A held direction left the player at rest.");
            });
            await server.WaitRunTicks(2);
            await server.WaitAssertion(() =>
            {
                Assert.That(entMan.GetComponent<PhysicsComponent>(mob).LinearVelocity.Length(), Is.GreaterThan(0f), "Input didn't move the player.");
                mover.SetVelocityDirection((mob, entMan.GetComponent<InputMoverComponent>(mob)), Direction.North, 0, false);
                transform.SetCoordinates(mob, start);
            });
            await server.WaitRunTicks(2);

            await server.WaitAssertion(() =>
            {
                Rest();
                Assert.That(Resting(), Is.True);
                physics.ApplyLinearImpulse(mob, new Vector2(10f, 0f), body: entMan.GetComponent<PhysicsComponent>(mob));
                Assert.That(Resting(), Is.False, "A push left the player at rest.");

                // Someone driving another mob passes their camera on to it.
                Rest();
                var other = entMan.SpawnAttachedTo("MobHuman", start);
                mover.SetRelay(mob, other);
                Assert.That(Resting(), Is.False, "A player relaying its movement was left at rest.");
                entMan.DeleteEntity(other);
                entMan.RemoveComponent<RelayInputMoverComponent>(mob);

                Rest();
                Assert.That(Resting(), Is.True);
                entMan.GetComponent<InputMoverComponent>(mob).TargetRelativeRotation = Angle.FromDegrees(90);
                Assert.That(Resting(), Is.False, "A turning camera left the player at rest.");
            });

            await server.WaitRunTicks(120);
            await server.WaitAssertion(() =>
            {
                var input = entMan.GetComponent<InputMoverComponent>(mob);
                Assert.That(input.RelativeRotation.EqualsApprox(input.TargetRelativeRotation, 0.001), Is.True, "A resting player's camera never finished turning.");
            });
        }
        finally
        {
            await server.WaitPost(() =>
            {
                server.PlayerMan.SetAttachedEntity(session, null);
                entMan.DeleteEntity(mob);
            });
        }

        await pair.CleanReturnAsync();
    }
}
