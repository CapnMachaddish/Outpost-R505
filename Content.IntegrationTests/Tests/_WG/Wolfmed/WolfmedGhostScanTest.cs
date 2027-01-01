#nullable enable
using System.Linq;
using Content.Client.HealthAnalyzer.UI;
using Content.Server.Medical;
using Content.Server.Medical.Components;
using Content.Shared.MedicalScanner;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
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
            var ui = SEntMan.System<UserInterfaceSystem>();
            Assert.That(ui.IsUiOpen(ghost, HealthAnalyzerUiKey.Key, ghost));

            ui.OpenUi(ghost, HealthAnalyzerUiKey.Key, patient);
            Assert.That(ui.IsUiOpen(ghost, HealthAnalyzerUiKey.Key, patient), Is.False, "someone else can use a ghost's scan.");
        });

        await RunSeconds(3);

        await Server.WaitAssertion(() => Assert.That(SEntMan.GetComponent<HealthAnalyzerComponent>(ghost).ScannedEntity,
            Is.EqualTo(patient), "the scan ended by itself."));
    }

    /// <summary>The report reaches the ghost's window, which stayed on "No patient data" (reports 2706 and 2748).</summary>
    [Test]
    public async Task GhostSeesTheReportTest()
    {
        var map = await CreateTestMap();
        EntityUid ghost = default, patient = default;

        await Server.WaitPost(() =>
        {
            patient = SEntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            ghost = SEntMan.SpawnAttachedTo("MobObserver", map.GridCoords);
            Server.PlayerMan.SetAttachedEntity(ServerSession!, ghost);
        });
        await RunSeconds(1);

        await Server.WaitPost(() => SEntMan.System<HealthAnalyzerSystem>().GhostScan(ghost, patient));
        await RunSeconds(3);

        await Client.WaitAssertion(() =>
        {
            var window = Client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Children
                .OfType<HealthAnalyzerWindow>()
                .SingleOrDefault();
            Assert.That(window, Is.Not.Null, "the scan opened no window.");
            Assert.That(window!.FindControl<Label>("NoPatientDataText").Visible, Is.False, "the ghost's window got no report.");
        });

        await Server.WaitPost(() => Server.PlayerMan.SetAttachedEntity(ServerSession!, null));
    }
}
