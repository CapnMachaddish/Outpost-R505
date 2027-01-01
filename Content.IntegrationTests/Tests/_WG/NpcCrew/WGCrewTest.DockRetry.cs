#nullable enable
using System.Numerics;
using Content.Server._WG.NpcCrew.Components;
using Content.Server._WG.NpcCrew.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.NpcCrew;

public sealed partial class WGCrewTest
{
    /// <summary>
    /// A pilot who failed at a port plans for the target's other one, and comes back to it once both have failed
    /// (reports 2343, 2398 and 2413).
    /// </summary>
    [Test]
    public async Task DockPlanPassesOverFailedPorts()
    {
        var pilotSystem = Server.System<WGPilotDutySystem>();
        var (deck, target, _, _) = await CreateDockingPair(gravity: false);
        await Server.WaitPost(() =>
        {
            var second = SEntMan.SpawnAtPosition(TestDock, new EntityCoordinates(target, new Vector2(5.5f, 6.5f)));
            Server.System<SharedTransformSystem>().SetLocalRotation(second, Angle.FromDegrees(180));
        });
        await RunTicks(5);

        await Server.WaitAssertion(() =>
        {
            var duty = new WGPilotDutyComponent();
            Assert.That(pilotSystem.TryPlanFreshDock(duty, deck, target, out var first), "Two free ports should give a plan.");

            duty.FailedDocks.Add(first.TargetDock);
            Assert.That(pilotSystem.TryPlanFreshDock(duty, deck, target, out var next), "The other port is still free.");
            Assert.That(next.TargetDock, Is.Not.EqualTo(first.TargetDock), "The port that just failed was picked again.");

            duty.FailedDocks.Add(next.TargetDock);
            Assert.That(pilotSystem.TryPlanFreshDock(duty, deck, target, out var last), "With every port failed, any of them is tried again.");
            Assert.That(last.TargetDock, Is.EqualTo(first.TargetDock), "The nearest port comes first again.");
            Assert.That(duty.FailedDocks, Is.Empty, "The failures are forgotten once they cover every port.");
        });
    }
}
