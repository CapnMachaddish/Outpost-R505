using System.Linq;
using Content.Server._WG.RoundSetup;
using Content.Server.GameTicking;
using Content.Shared._WG.RoundSetup;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.RoundSetup;

public sealed partial class WGRoundSetupLobbyTest
{
    /// <summary>The ship a crew has picked is built while they wait, launches as any other, and goes when nobody wants it.</summary>
    [Test]
    public async Task PickedShipIsBuiltAhead()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var ships = server.System<WGShipScenarioSystem>();
        var ticker = server.System<GameTicker>();

        var state = await Request(pair, new(WGRoundSetupAction.Create) { Scenario = WGRoundScenario.Ship, Title = "Early Crew" });
        var id = OwnLobby(state).Id;
        await Request(pair, new(WGRoundSetupAction.SelectVessel) { LobbyId = id, Vessel = "Guppy" });
        await WaitForHulls(1);

        await server.WaitAssertion(() =>
        {
            ticker.StartRound(force: true);
            Assert.That(ships.HullsReady, Is.EqualTo(1), "The hull didn't outlast the round start.");
            var built = ships.ReadyHulls.Single();
            Assert.That(ships.TryPrepare(19400, "Guppy", out _, out var reason), Is.True, reason);
            Assert.That(ships.HullsReady, Is.Zero, "The launch loaded the hull again.");
            Assert.That(ships.TryGetSpawn(19400, out var spawn), Is.True);

            var hull = entMan.GetComponent<TransformComponent>(spawn.EntityId);
            Assert.That(hull.GridUid, Is.EqualTo(built), "The launch didn't use the hull built ahead.");
            Assert.That(hull.MapID, Is.EqualTo(ticker.DefaultMap));
            var children = hull.ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                if (entMan.IsQueuedForDeletion(child))
                    continue;

                var meta = entMan.GetComponent<MetaDataComponent>(child);
                Assert.That(meta.EntityLifeStage, Is.EqualTo(EntityLifeStage.MapInitialized), entMan.ToPrettyString(child).ToString());
                Assert.That(meta.EntityPaused, Is.False, entMan.ToPrettyString(child).ToString());
            }

            ships.RemoveScenario(19400);
        });

        // The crew still has it picked, so another is made ready, until they disband.
        await WaitForHulls(1);
        await Request(pair, new(WGRoundSetupAction.Leave) { LobbyId = id });
        await WaitForHulls(0);

        await server.WaitPost(() => ticker.RestartRound());
        await pair.RunTicksSync(5);
        await pair.CleanReturnAsync();

        async Task WaitForHulls(int count)
        {
            // The file is parsed on the thread pool, in real time, so the ticks can't run ahead of it.
            for (var i = 0; i < 6000 && ships.HullsReady != count; i++)
            {
                await Task.Delay(1);
                await pair.RunTicksSync(1);
            }

            Assert.That(ships.HullsReady, Is.EqualTo(count));
        }
    }
}