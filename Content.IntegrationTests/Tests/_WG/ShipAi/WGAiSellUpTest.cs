#nullable enable
using System;
using System.Collections.Generic;
using Content.IntegrationTests.Tests._WG.Cyborgs;
using Content.Server._WG.ShipAi;
using Content.Server._WG.Shipyard;
using Content.Server.Ghost.Roles.Components;
using Content.Shared._CorvaxNext.Silicons.Borgs.Components;
using Content.Shared._WG.CCVar;
using Content.Shared._WG.Feedback;
using Content.Shared._WG.ShipAi;
using Content.Shared.Mind;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using ClientFeedback = Content.Client._WG.Feedback.FeedbackSystem;

namespace Content.IntegrationTests.Tests._WG.ShipAi;

/// <summary>What a sale leaves in the core of a ship that had an AI of its own.</summary>
[TestFixture]
[TestOf(typeof(WGAiSellUpSystem))]
public sealed class WGAiSellUpTest
{
    /// <summary>
    /// Whoever sells it, a ship whose own AI is gone gets back the brain its core is made with, so its next owner's core
    /// can be played. A shift-end sale has moved the AI off the ship by then, so its core is empty.
    /// </summary>
    [TestCase("PlayerStationAiVessel", true)]
    [TestCase("PlayerStationAiVessel", false)]
    [TestCase("WGShipAiCoreTSFMC", true)]
    public async Task SoldShipsCoreCanBePlayedAgain(string proto, bool seated)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var stock = WGAiTestHelpers.SpawnAi(entMan, map.GridCoords, proto);
            Assert.That(entMan.System<WGAiDeedSystem>().TryGetCore(stock, out var core), Is.True);
            entMan.DeleteEntity(stock);
            EntityUid? left = null;
            if (seated)
                Assert.That(entMan.TrySpawnInContainer("WGShipAiBrain", core, StationAiCoreComponent.Container, out left), Is.True);

            var sold = new ShipSoldEvent(map.Grid.Owner, core, map.Grid.Owner, 0);
            entMan.EventBus.RaiseEvent(EventSource.Local, ref sold);

            Assert.That(entMan.EntityExists(left), Is.False, "The brain nobody can play again is still in the core.");
            var seat = entMan.System<SharedContainerSystem>().GetContainer(core, StationAiCoreComponent.Container);
            Assert.That(seat.ContainedEntities.Count, Is.EqualTo(1));
            Assert.That(entMan.HasComponent<GhostRoleComponent>(seat.ContainedEntities[0]), Is.True, "The next owner's core can't be played.");
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A shift that ends with the sale of the core asks for the end of shift survey, as one that ends in a cryo pod does
    /// (report 3011).
    /// </summary>
    [Test]
    public async Task SoldAiIsAskedForTheSurvey()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var asked = new List<FeedbackSurveyTrigger>();
        var feedback = pair.Client.System<ClientFeedback>();
        Action<FeedbackSurveyPromptEvent> heard = ev => asked.Add(ev.Trigger);
        feedback.SurveyPrompt += heard;

        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(FeedbackCVars.Enabled, true);
            server.CfgMan.SetCVar(FeedbackCVars.Surveys, true);
            var ai = WGAiTestHelpers.SpawnAi(entMan, map.GridCoords);
            var minds = entMan.System<SharedMindSystem>();
            var mind = minds.CreateMind(pair.Player!.UserId, "Testing Designation");
            minds.TransferTo(mind, ai);
            Assert.That(pair.Player.AttachedEntity, Is.EqualTo(ai), "Precondition: the player is the AI.");
            Assert.That(entMan.System<WGAiDeedSystem>().TryGetCore(ai, out var core), Is.True);

            entMan.System<WGAiSellUpSystem>().GhostAi(ai, core, map.GridCoords);
            Assert.That(pair.Player.AttachedEntity, Is.Not.EqualTo(ai), "Precondition: the sale ended the AI's round.");
        });
        await pair.RunTicksSync(10);
        await pair.Client.WaitAssertion(() => Assert.That(asked, Is.EqualTo(new[] { FeedbackSurveyTrigger.Cryo }), "The survey wasn't offered."));

        feedback.SurveyPrompt -= heard;
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A ship AI that ghosts can take, unlike a player's own, keeps its brain in the sold core. It lets go of its cyborg at
    /// the sale all the same, so nobody goes back into a hull that is about to be deleted.
    /// </summary>
    [Test]
    public async Task SaleLetsGoOfAnyAisCyborg()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var ai = WGAiTestHelpers.SpawnAi(entMan, map.GridCoords);
            Assert.That(entMan.System<WGAiDeedSystem>().TryGetCore(ai, out var core), Is.True);
            var cyborg = entMan.SpawnAttachedTo("BorgChassisEngineer", map.GridCoords);
            var remote = entMan.EnsureComponent<AiRemoteControllerComponent>(cyborg);
            remote.AiHolder = ai;

            var sold = new ShipSoldEvent(map.Grid.Owner, core, map.Grid.Owner, 0);
            entMan.EventBus.RaiseEvent(EventSource.Local, ref sold);

            Assert.That(entMan.EntityExists(ai), Is.True);
            Assert.That(remote.AiHolder, Is.Null, "The AI could still go back into the sold ship's core.");
        });
        await pair.CleanReturnAsync();
    }
}
