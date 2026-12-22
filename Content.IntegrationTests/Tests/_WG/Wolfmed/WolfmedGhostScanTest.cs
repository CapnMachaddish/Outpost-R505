#nullable enable
using Content.Server.Medical;
using Content.Server.Medical.Components;
using Content.Shared.MedicalScanner;
using Robust.Server.GameObjects;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Wolfmed;

/// <summary>A ghost's scan opens the analyzer on the ghost and keeps running from across the map.</summary>
[TestFixture]
[TestOf(typeof(HealthAnalyzerSystem))]
public sealed class WolfmedGhostScanTest : WolfmedGameTest
{
    [Test]
    public async Task GhostScansFromAfarTest()
    {
        var map = await CreateTestMap();
        EntityUid ghost = default, patient = default;

        await Server.WaitAssertion(() =>
        {
            patient = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            ghost = SEntMan.SpawnAttachedTo("MobObserver", map.GridCoords.Offset(new System.Numerics.Vector2(40f, 0f)));
            SEntMan.System<HealthAnalyzerSystem>().GhostScan(ghost, patient);
            Assert.That(SEntMan.System<UserInterfaceSystem>().IsUiOpen(ghost, HealthAnalyzerUiKey.Key, ghost));
        });

        await RunSeconds(3);

        await Server.WaitAssertion(() => Assert.That(SEntMan.GetComponent<HealthAnalyzerComponent>(ghost).ScannedEntity,
            Is.EqualTo(patient), "the scan ended by itself."));
    }
}
