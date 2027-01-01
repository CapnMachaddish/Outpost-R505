#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.RoundPrebuild;
using Content.Server._WG.TradeGoods.Components;
using Content.Server.GameTicking;
using Content.Shared._WG.CCVar;
using Content.Shared.GameTicking;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.RoundPrebuild;

/// <summary>Stations built in the lobby are the ones the round starts with, set up and initialised like any other.</summary>
[TestFixture]
[TestOf(typeof(WGRoundPrebuildSystem))]
public sealed class RoundPrebuildTest
{
    private const string Preset = "WGRoundPrebuildTest";
    private const string Always = "WGRoundPrebuildTestAlways";
    private static readonly string[] Either = { "WGRoundPrebuildTestOne", "WGRoundPrebuildTestOther" };

    [TestPrototypes]
    private const string Prototypes = @"
- type: gamePreset
  id: WGRoundPrebuildTest
  name: sandbox-title
  description: sandbox-description
  showInVote: false
  rules:
  - NFAdventure

- type: pointOfInterest
  id: WGRoundPrebuildTestAlways
  name: Prebuilt Beacon
  spawnGamePreset: [ WGRoundPrebuildTest ]
  spawnGroup: Required
  gridPath: /Maps/_Mono/POI/beaconstation_a.yml

- type: pointOfInterest
  id: WGRoundPrebuildTestOne
  name: Prebuilt One
  spawnGamePreset: [ WGRoundPrebuildTest ]
  spawnGroup: WGRoundPrebuildTest
  gridPath: /Maps/_Mono/POI/beaconstation_wilds.yml

- type: pointOfInterest
  id: WGRoundPrebuildTestOther
  name: Prebuilt Other
  spawnGamePreset: [ WGRoundPrebuildTest ]
  spawnGroup: WGRoundPrebuildTest
  gridPath: /Maps/_Mono/POI/beaconstation_wilds.yml
";

    [Test]
    public async Task TheRoundStartsWithWhatTheLobbyBuilt()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { DummyTicker = false, InLobby = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var ticker = server.System<GameTicker>();
        var prebuild = server.System<WGRoundPrebuildSystem>();
        var old = ticker.Preset;

        try
        {
            await server.WaitPost(() =>
            {
                ticker.SetGamePreset(Preset);
                server.CfgMan.SetCVar(PerformanceCVars.RoundPrebuild, true);
            });

            // The files are parsed on the thread pool, in real time, so the ticks can't run ahead of it.
            for (var i = 0; i < 20000 && !prebuild.Settled; i++)
            {
                await Task.Delay(1);
                await pair.RunTicksSync(1);
            }

            // Long enough for a wait in the lobby to show in the timers aboard.
            await pair.RunTicksSync(pair.SecondsToTicks(3f));
            await server.WaitAssertion(() =>
            {
                Assert.That(prebuild.Settled, Is.True, "The lobby never finished building.");
                Assert.That(prebuild.Ready, Is.GreaterThanOrEqualTo(2));
                Assert.That(Placed(entMan), Is.Empty, "A station is there before the round.");

                ticker.StartRound(force: true);
                Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
                Assert.That(prebuild.Placed, Is.GreaterThanOrEqualTo(2), "The round start loaded its stations again.");
                Assert.That(prebuild.Ready, Is.Zero, "Grids the round didn't need were kept.");

                var placed = Placed(entMan);
                Assert.That(placed.Keys, Does.Contain(Always));
                Assert.That(placed.Keys.Count(id => Either.Contains(id)), Is.EqualTo(1), "A group has one of its stations in a round.");


                foreach (var (id, grid) in placed)
                {
                    var xform = entMan.GetComponent<TransformComponent>(grid);
                    Assert.That(xform.MapID, Is.EqualTo(ticker.DefaultMap), id);
                    Assert.That(entMan.GetComponent<MetaDataComponent>(grid).EntityName, Does.StartWith("Prebuilt"));
                    var children = xform.ChildEnumerator;
                    var aboard = 0;
                    while (children.MoveNext(out var child))
                    {
                        aboard++;
                        if (entMan.IsQueuedForDeletion(child))
                            continue;

                        var childMeta = entMan.GetComponent<MetaDataComponent>(child);
                        Assert.That(childMeta.EntityLifeStage, Is.EqualTo(EntityLifeStage.MapInitialized), entMan.ToPrettyString(child).ToString());
                        Assert.That(childMeta.EntityPaused, Is.False, entMan.ToPrettyString(child).ToString());
                    }

                    Assert.That(aboard, Is.GreaterThan(50), $"{id} is an empty hull.");
                }
            });
        }
        finally
        {
            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(PerformanceCVars.RoundPrebuild, false);
                ticker.SetGamePreset(old);
                ticker.RestartRound();
            });
            await pair.RunTicksSync(5);
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>The grids of this test's points of interest that are set up, by point of interest.</summary>
    private static Dictionary<string, EntityUid> Placed(IEntityManager entMan)
    {
        var placed = new Dictionary<string, EntityUid>();
        var query = entMan.AllEntityQueryEnumerator<WGTradeStationComponent>();
        while (query.MoveNext(out var uid, out var trade))
        {
            var id = trade.Id.ToString();
            if (id == Always || Either.Contains(id))
                placed[id] = uid;
        }

        return placed;
    }
}