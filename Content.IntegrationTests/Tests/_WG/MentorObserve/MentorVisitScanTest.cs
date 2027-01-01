#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Content.Client._WG.MentorHelp;
using Content.Client.HealthAnalyzer.UI;
using Content.Client.Popups;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.CombatConsole;
using Content.IntegrationTests.Tests._WG.MentorHelp;
using Content.Server._WG.MentorHelp;
using Content.Server._WG.MentorObserve;
using Content.Server._WG.Mentors;
using Content.Server.Administration.Managers;
using Content.Server.Medical;
using Content.Server.Medical.Components;
using Content.Shared._WG.MentorObserve;
using Content.Shared._WG.Mentors;
using Content.Shared.MedicalScanner;
using Content.Shared.Mind;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Server.GameObjects;
using Robust.Server.Player;
using Robust.UnitTesting;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._WG.MentorObserve;

/// <summary>
/// A visiting mentor's medical scan (suggestion 2795): trainees and mentors, watching or as a critter, on spoiler-safe
/// questions too; for them alone, only during the visit, and the asker is told.
/// </summary>
[TestFixture]
[TestOf(typeof(WGMentorVisitSystem))]
public sealed class MentorVisitScanTest
{
    [TestCase(MentorTier.Trainee, "MobObserver", MentorVisitKind.Watch, false)]
    [TestCase(MentorTier.Trainee, "MobObserver", MentorVisitKind.Watch, true)]
    [TestCase(MentorTier.Mentor, "MobHuman", MentorVisitKind.Watch, false)]
    [TestCase(MentorTier.Mentor, "MobHuman", MentorVisitKind.Critter, false)]
    [TestCase(MentorTier.Mentor, "MobObserver", MentorVisitKind.Critter, true)]
    public async Task VisitingMentorScansTheAsker(MentorTier tier, string body, MentorVisitKind kind, bool secret)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var visits = server.System<WGMentorVisitSystem>();
        var analyzer = server.System<HealthAnalyzerSystem>();
        var ui = server.System<UserInterfaceSystem>();
        var (mentor, _, asker, askerBody, ticket) = await MentorObserveTest.Setup(pair, tier, body, secret);

        EntityUid vessel = default;
        await server.WaitAssertion(() =>
        {
            Assert.That(visits.Scan(mentor), Is.False, "A mentor scanned without visiting.");
            StartVisit(visits, mentor, asker, ticket, kind);
            vessel = mentor.AttachedEntity!.Value;

            Assert.That(visits.Scan(mentor), "The visiting mentor can't scan.");
            Assert.That(analyzer.IsGhostScanning(vessel, askerBody), "No scan of the asker is open.");

            ui.OpenUi(vessel, HealthAnalyzerUiKey.Key, askerBody);
            Assert.That(ui.IsUiOpen(vessel, HealthAnalyzerUiKey.Key, askerBody), Is.False, "Someone else opened the mentor's scan.");
        });

        await pair.RunSeconds(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(analyzer.IsGhostScanning(vessel, askerBody), "The scan ended by itself.");
            visits.Return(mentor);
            Assert.That(visits.Scan(mentor), Is.False, "The scan outlived the visit.");
        });
        await Until(pair, pair.Server, () => !analyzer.IsGhostScanning(vessel, askerBody),
            "The scan stayed open after the visit.");

        await Finish(pair, asker);
    }

    /// <summary>The button is in the window only during a visit, and opens the analyzer with a report.</summary>
    [Test]
    public async Task ButtonOpensTheAnalyzer()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var visits = server.System<WGMentorVisitSystem>();
        var help = server.System<WGMentorHelpSystem>();
        var mentors = server.System<WGMentorSystem>();
        var loc = client.ResolveDependency<ILocalizationManager>();
        var ui = client.ResolveDependency<IUserInterfaceManager>();
        var map = await MentorObserveTest.BreathableMap(pair);
        var (asker, _) = await MentorObserveTest.Embodied(pair, "asker", map);
        var me = await EmbodyClient(pair, map, "MobObserver");

        await MentorHelpTicketTest.Run(pair, async () =>
        {
            await mentors.GrantAsync(me.UserId, MentorTier.Trainee, null, MentorRows.SourceStaff);
            return true;
        });
        await MentorHelpTicketTest.WaitFor(pair, () => mentors.IsOnDuty(me.UserId), "I never went on duty.");

        var ticket = 0;
        await server.WaitAssertion(() =>
        {
            Assert.That(help.Open(asker, "Why am I hurt?", null, false), Is.EqualTo(MentorHelpOpenResult.Opened),
                "The asker's question should open a ticket.");
            ticket = help.GetOpenTicket(asker.UserId)!.Id;
            Assert.That(help.Claim(me, ticket), "I should be able to claim the ticket.");
        });
        await pair.RunUntilSynced();

        // Opens the window if it has to; the question can be selected once the queue lists it.
        await Until(pair, client, () =>
        {
            ui.GetUIController<MentorHelpUIController>().OpenTicket(ticket);
            return ui.WindowRoot.Children.OfType<MentorHelpWindow>().Any(w => w.ShowsTicket(ticket));
        }, "The window never showed the question.");
        await client.WaitAssertion(() => Assert.That(ScanButton(ui, loc), Is.Null, "The scan is offered without a visit."));

        await server.WaitAssertion(() => StartVisit(visits, me, asker, ticket, MentorVisitKind.Watch));
        await Until(pair, client, () => ScanButton(ui, loc) != null, "No scan button during the visit.");
        await client.WaitAssertion(() =>
        {
            var button = ScanButton(ui, loc);
            Assert.That(button, Is.Not.Null, "No scan button during the visit.");
            Assert.That(button!.Disabled, Is.False, "The scan button should be enabled during the visit.");
            WGButtonTestInput.Click(button);
        });
        await Until(pair, client, () => ui.WindowRoot.Children.OfType<HealthAnalyzerWindow>()
            .Any(w => !w.FindControl<Label>("NoPatientDataText").Visible), "The button opened no analyzer with a report.");

        await client.WaitAssertion(() =>
        {
            var window = ui.WindowRoot.Children.OfType<HealthAnalyzerWindow>().SingleOrDefault();
            Assert.That(window, Is.Not.Null, "The button opened no analyzer.");
            Assert.That(window!.FindControl<Label>("NoPatientDataText").Visible, Is.False, "The analyzer got no report.");
        });

        await server.WaitPost(() => visits.Return(me));
        await Until(pair, client, () => !ui.WindowRoot.Children.OfType<HealthAnalyzerWindow>().Any()
            && ScanButton(ui, loc) == null, "The analyzer or the scan button stayed after the visit.");
        await client.WaitAssertion(() =>
        {
            Assert.That(ScanButton(ui, loc), Is.Null, "The scan is offered after the visit.");
            Assert.That(ui.WindowRoot.Children.OfType<HealthAnalyzerWindow>(), Is.Empty, "The analyzer stayed open after the visit.");
        });

        await Finish(pair, asker);
    }

    /// <summary>The asker gets a popup when the scan opens, and not again while it is open.</summary>
    [Test]
    public async Task AskerIsTold()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var visits = server.System<WGMentorVisitSystem>();
        var help = server.System<WGMentorHelpSystem>();
        var text = client.ResolveDependency<ILocalizationManager>().GetString("wg-mentor-visit-scanned");
        var (mentor, _, other, _, _) = await MentorObserveTest.Setup(pair, MentorTier.Mentor);
        var map = await MentorObserveTest.BreathableMap(pair);
        var me = await EmbodyClient(pair, map, "MobHuman");

        await server.WaitAssertion(() =>
        {
            Assert.That(help.Open(me, "What is wrong with me?", null, false), Is.EqualTo(MentorHelpOpenResult.Opened),
                "The question should open a ticket.");
            var ticket = help.GetOpenTicket(me.UserId)!.Id;
            Assert.That(help.Claim(mentor, ticket), "The mentor should be able to claim the ticket.");
            StartVisit(visits, mentor, me, ticket, MentorVisitKind.Watch);
            Assert.That(visits.Scan(mentor), "The first press should scan.");
            Assert.That(visits.Scan(mentor), "A second press should keep the scan open.");
        });
        await Until(pair, client, () => client.System<PopupSystem>().WorldLabels.Any(l => l.Text.StartsWith(text)),
            "The asker wasn't told of the scan.");
        await client.WaitAssertion(() =>
        {
            var told = client.System<PopupSystem>().WorldLabels.Where(l => l.Text.StartsWith(text)).ToList();
            Assert.That(told, Has.Count.EqualTo(1), "The asker wasn't told of the scan.");
            Assert.That(told[0].Text, Is.EqualTo(text), "A second press while it was open told them again.");
        });

        await server.WaitPost(() => help.End(me));
        await Finish(pair, other);
    }

    /// <summary>Runs the pair until the condition holds on one side of it.</summary>
    private static async Task Until(TestPair pair, RobustIntegrationTest.IntegrationInstance side, Func<bool> done, string message)
    {
        var met = false;
        for (var tick = 0; tick < 600 && !met; tick++)
        {
            await pair.RunTicksSync(1);
            await side.WaitPost(() => met = done());
        }

        Assert.That(met, message);
    }

    /// <summary>A scan that stopped because its patient was deleted still has its window closed with the visit.</summary>
    [Test]
    public async Task ScanOfADeletedPatientCloses()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var analyzer = server.System<HealthAnalyzerSystem>();
        var ui = server.System<UserInterfaceSystem>();
        var map = await pair.CreateTestMap();
        EntityUid ghost = default;
        EntityUid patient = default;
        await server.WaitAssertion(() =>
        {
            ghost = server.EntMan.SpawnAttachedTo("MobObserver", map.GridCoords);
            patient = server.EntMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            analyzer.GhostScan(ghost, patient);
            Assert.That(ui.IsUiOpen(ghost, HealthAnalyzerUiKey.Key, ghost), "The scan opened no window.");
            server.EntMan.DeleteEntity(patient);
        });
        await Until(pair, server, () => !analyzer.IsGhostScanning(ghost, patient)
            && server.EntMan.GetComponent<HealthAnalyzerComponent>(ghost).ScannedEntity == null,
            "The analyzer kept the deleted patient.");
        await server.WaitAssertion(() =>
        {
            analyzer.EndGhostScan(ghost, patient);
            Assert.That(ui.IsUiOpen(ghost, HealthAnalyzerUiKey.Key, ghost), Is.False, "The empty window stayed open.");
        });

        await pair.CleanReturnAsync();
    }

    private static void StartVisit(WGMentorVisitSystem visits, ICommonSession mentor, ICommonSession asker, int ticket, MentorVisitKind kind)
    {
        var request = new WGMentorVisitRequestEvent
        {
            TicketId = ticket,
            Kind = kind,
            Critter = kind == MentorVisitKind.Critter ? "WGMentorCritterMouse" : null,
        };
        Assert.That(visits.RequestVisit(mentor, request), Is.Null, $"The {kind} visit request was refused.");
        visits.AnswerVisit(asker, ticket, true);
        Assert.That(visits.VisitOf(mentor.UserId)?.Kind, Is.EqualTo(kind), $"The {kind} visit didn't start.");
    }

    /// <summary>Puts the test client, as a plain player, in a new body.</summary>
    private static async Task<ICommonSession> EmbodyClient(TestPair pair, MapId map, string prototype)
    {
        var server = pair.Server;
        var me = server.ResolveDependency<IPlayerManager>().Sessions.Single(s => s.UserId == pair.Client.User);
        await server.WaitPost(() =>
        {
            server.ResolveDependency<IAdminManager>().DeAdmin(me);
            var minds = server.System<SharedMindSystem>();
            var body = server.EntMan.Spawn(prototype, new MapCoordinates(0, 0, map));
            var mind = minds.CreateMind(me.UserId, "me");
            minds.TransferTo(mind.Owner, body, mind: mind.Comp);
        });
        await pair.RunTicksSync(10);
        return me;
    }

    private static Button? ScanButton(IUserInterfaceManager ui, ILocalizationManager loc)
    {
        var text = loc.GetString("wg-mentor-visit-scan");
        return Buttons(ui.WindowRoot).FirstOrDefault(b => b.VisibleInTree && b.Text == text);
    }

    private static IEnumerable<Button> Buttons(Control root)
    {
        return root.Children.SelectMany(c => c is Button button ? new[] { button } : Buttons(c));
    }

    private static async Task Finish(TestPair pair, ICommonSession asker)
    {
        await pair.Server.WaitPost(() => pair.Server.System<WGMentorHelpSystem>().End(asker));
        await MentorHelpTicketTest.RestoreLoginLocal(pair);
        await pair.CleanReturnAsync();
    }
}
