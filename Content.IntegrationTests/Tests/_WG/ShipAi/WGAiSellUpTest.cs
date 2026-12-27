#nullable enable
using Content.IntegrationTests.Tests._WG.Cyborgs;
using Content.Server._WG.ShipAi;
using Content.Server._WG.Shipyard;
using Content.Server.Ghost.Roles.Components;
using Content.Shared._CorvaxNext.Silicons.Borgs.Components;
using Content.Shared._WG.ShipAi;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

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
