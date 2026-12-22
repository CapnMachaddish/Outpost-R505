#nullable enable
using Content.Server._WG.Shuttles.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Shuttles.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Shuttles;

/// <summary>Held movement and helm keys are let go when the player behind them is gone or their client goes silent.</summary>
[TestFixture]
[TestOf(typeof(WGHeldInputReleaseSystem))]
public sealed class WGHeldInputReleaseTest
{
    [Test]
    public async Task LostPlayerLetsGoOfHeldKeys([Values] bool silent)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        PilotComponent pilot = default!;
        InputMoverComponent mover = default!;

        await server.WaitPost(() =>
        {
            var body = server.EntMan.SpawnAttachedTo(null, map.GridCoords);
            pilot = server.EntMan.EnsureComponent<PilotComponent>(body);
            mover = server.EntMan.EnsureComponent<InputMoverComponent>(body);
            server.PlayerMan.SetAttachedEntity(pair.Player!, body);
            pilot.HeldButtons = ShuttleButtons.StrafeUp;
            mover.HeldMoveButtons = MoveButtons.Up | MoveButtons.Walk;
        });

        var limit = server.ResolveDependency<IGameTiming>().TickRate * WGHeldInputReleaseSystem.SilentSeconds;
        await pair.RunTicksSync(limit + 10);
        await server.WaitAssertion(() =>
        {
            Assert.That(pilot.HeldButtons, Is.EqualTo(ShuttleButtons.StrafeUp), "A client that is still there keeps its keys.");
            Assert.That(mover.HeldMoveButtons, Is.EqualTo(MoveButtons.Up | MoveButtons.Walk));
        });

        // The client stops ticking, so it acknowledges nothing.
        if (silent)
            await server.WaitRunTicks(limit + 10);
        else
            await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, null));

        await server.WaitAssertion(() =>
        {
            Assert.That(pilot.HeldButtons, Is.EqualTo(ShuttleButtons.None));
            Assert.That(mover.HeldMoveButtons & MoveButtons.AnyDirection, Is.EqualTo(MoveButtons.None));
        });

        await pair.CleanReturnAsync();
    }
}