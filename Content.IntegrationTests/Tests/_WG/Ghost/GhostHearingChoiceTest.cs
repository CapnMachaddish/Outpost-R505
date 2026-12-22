#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests._WG.Wolfmed;
using Content.Server._WG.Ghost;
using Content.Server.GameTicking;
using Content.Shared._WG.Ghost;
using Content.Shared.Ghost;
using Content.Shared.Mind;
using Content.Shared.Players;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Ghost;

/// <summary>A ghost's hearing toggle is saved for the player and applied to their next ghost.</summary>
[TestFixture]
[TestOf(typeof(WGGhostHearingSystem))]
public sealed class GhostHearingChoiceTest : GameTest
{
    [Test]
    public async Task ChoiceCarriesToTheNextGhost()
    {
        Assert.That(ServerSession, Is.Not.Null, "This test needs a connected pair.");
        var map = await WolfmedGameTest.CreateTestMap(Pair);
        var minds = SEntMan.System<SharedMindSystem>();
        var clientCfg = Client.ResolveDependency<IConfigurationManager>();

        async Task<EntityUid> NewGhost()
        {
            EntityUid ghost = default;
            await Server.WaitPost(() =>
            {
                minds.WipeMind(ServerSession!.ContentData()?.Mind);
                ghost = SEntMan.SpawnAttachedTo(GameTicker.ObserverPrototypeName, map.GridCoords);
                minds.TransferTo(minds.CreateMind(ServerSession!.UserId).Owner, ghost);
            });
            await RunTicksSync(15);
            return ghost;
        }

        try
        {
            var first = await NewGhost();
            Assert.That(SEntMan.HasComponent<GhostHearingComponent>(first), Is.True, "a ghost hears everyone by default.");

            await Server.WaitPost(() => SEntMan.EventBus.RaiseLocalEvent(first, new ToggleGhostHearingActionEvent()));
            await RunTicksSync(15);
            var saved = true;
            await Client.WaitPost(() => saved = clientCfg.GetCVar(WGGhostHearingCVars.HearAll));
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.HasComponent<GhostHearingComponent>(first), Is.False);
                Assert.That(saved, Is.False, "the client didn't save the choice.");
            });

            var second = await NewGhost();
            Assert.That(SEntMan.HasComponent<GhostHearingComponent>(second), Is.False, "the next ghost ignored the saved choice.");
        }
        finally
        {
            await Client.WaitPost(() => clientCfg.SetCVar(WGGhostHearingCVars.HearAll, true));
            await RunTicksSync(5);
        }
    }
}
