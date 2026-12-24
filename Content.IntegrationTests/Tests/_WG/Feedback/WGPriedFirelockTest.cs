using Content.Server.Atmos.Monitor.Systems;
using Content.Server.Power.Components;
using Content.Shared.Atmos.Monitor;
using Content.Shared.Doors.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Feedback;

/// <summary>An alarm raised while a pried firelock is held open waits, and closes it once that time is up.</summary>
[TestFixture]
public sealed class WGPriedFirelockTest
{
    [Test]
    public async Task AlarmClosesPriedFirelockLate()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid lockUid = default;

        await server.WaitPost(() =>
        {
            lockUid = entMan.SpawnAttachedTo("Firelock", map.GridCoords);
            entMan.GetComponent<ApcPowerReceiverComponent>(lockUid).NeedsPower = false;
        });
        await PoolManager.WaitUntil(server, () => entMan.GetComponent<ApcPowerReceiverComponent>(lockUid).Powered, maxTicks: 300);

        await server.WaitAssertion(() =>
        {
            // What prying it open leaves behind.
            var now = server.ResolveDependency<IGameTiming>().CurTime;
            entMan.GetComponent<FirelockComponent>(lockUid).EmergencyCloseCooldown = now + TimeSpan.FromSeconds(4);
            entMan.System<AtmosAlarmableSystem>().ForceAlert(lockUid, AtmosAlarmType.Danger);
            Assert.That(State(), Is.EqualTo(DoorState.Open), "The alarm closed a firelock that was just pried open.");
        });

        await pair.RunSeconds(2f);
        await server.WaitAssertion(() => Assert.That(State(), Is.EqualTo(DoorState.Open), "The firelock closed before its time was up."));

        await pair.RunSeconds(5f);
        await server.WaitAssertion(() => Assert.That(State(), Is.EqualTo(DoorState.Closed), "The alarm never closed the firelock."));

        await pair.CleanReturnAsync();

        DoorState State() => entMan.GetComponent<DoorComponent>(lockUid).State;
    }
}
