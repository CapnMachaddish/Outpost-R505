#nullable enable
using Content.Server.Anomaly;
using Content.Server.Power.Components;
using Content.Shared.Interaction;
using Content.Shared.Research.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Dormancy;

/// <summary>An anomaly put to sleep with its site makes no research points until it wakes.</summary>
[TestFixture]
[TestOf(typeof(AnomalySystem))]
public sealed class AnomalyVesselPauseTest
{
    private const string Vessel = "MachineAnomalyVessel";
    private const string Anomaly = "AnomalyPyroclastic";
    private const string Scanner = "AnomalyScanner";
    private const string Human = "MobHuman";

    [Test]
    public async Task PausedAnomalyMakesNoPoints()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        var server = pair.Server;
        var entMan = server.EntMan;
        var meta = server.System<MetaDataSystem>();
        var map = await pair.CreateTestMap();

        EntityUid vessel = default;
        EntityUid anomaly = default;
        await server.WaitPost(() =>
        {
            vessel = entMan.SpawnAttachedTo(Vessel, map.GridCoords);
            entMan.GetComponent<ApcPowerReceiverComponent>(vessel).NeedsPower = false;
            anomaly = entMan.SpawnAttachedTo(Anomaly, map.GridCoords);
            var scanner = entMan.SpawnAttachedTo(Scanner, map.GridCoords);
            var user = entMan.SpawnAttachedTo(Human, map.GridCoords);
            server.System<AnomalySystem>().UpdateScannerWithNewAnomaly(scanner, anomaly);
            entMan.EventBus.RaiseLocalEvent(vessel, new InteractUsingEvent(user, scanner, vessel, map.GridCoords));
        });

        // Power is only worked out every so often.
        await pair.RunSeconds(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(Points(), Is.GreaterThan(0), "A vessel with an awake anomaly should make points.");
            meta.SetEntityPaused(anomaly, true);
            Assert.That(Points(), Is.Zero, "A sleeping anomaly should make no points.");
            meta.SetEntityPaused(anomaly, false);
            Assert.That(Points(), Is.GreaterThan(0), "The vessel should pick up again when its anomaly wakes.");
        });

        await pair.CleanReturnAsync();
        return;

        int Points()
        {
            var ev = new ResearchServerGetPointsPerSecondEvent(EntityUid.Invalid, 0);
            entMan.EventBus.RaiseLocalEvent(vessel, ref ev);
            return ev.Points;
        }
    }
}
