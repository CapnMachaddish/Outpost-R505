#nullable enable
using Content.IntegrationTests.Pair;
using Content.Server._NF.StationEvents.Components;
using Content.Server._NF.StationEvents.Events;
using Content.Server._WG.Performance;
using Content.Server.GameTicking;
using Content.Shared.Shuttles.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>A bluespace event brings its grids in one step a tick, and none reaches the sector before it is complete.</summary>
[TestFixture]
[TestOf(typeof(BluespaceErrorRule))]
public sealed class WGBluespaceGridSpreadTest
{
    private const string Rule = "BluespaceSalvage";
    private const int Grids = 3;
    private const int MaxTicks = 3000;

    [Test]
    public async Task GridsArriveOneAtATime()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { DummyTicker = false, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var ticker = entMan.System<GameTicker>();
        EntityUid rule = default;
        EntityUid? holding = null;
        var placed = 0;
        var loadedAlone = 0;
        var done = false;

        await server.WaitPost(() => Assert.That(ticker.StartGameRule(Rule, out rule)));

        for (var tick = 0; tick < MaxTicks && !done; tick++)
        {
            await Step(pair);
            await server.WaitAssertion(() =>
            {
                // The rule waits 10 to 20 seconds before it starts.
                if (!ticker.IsGameRuleActive(rule))
                    return;

                var grids = entMan.GetComponent<BluespaceErrorRuleComponent>(rule).GridsUid;
                Assert.That(grids.Count, Is.InRange(placed, placed + 1), "More than one grid came in on one tick.");
                placed = grids.Count;

                if (!entMan.TryGetComponent(rule, out WGBluespaceGridLoadComponent? load))
                {
                    done = true;
                    return;
                }

                holding = load.Map ?? holding;
                if (load.Loaded is not { } hull)
                    return;

                loadedAlone++;
                Assert.That(entMan.GetComponent<TransformComponent>(hull).MapUid, Is.EqualTo(load.Map),
                    "A hull was in the sector before it was set up.");
                Assert.That(grids, Has.No.Member(hull));
            });
        }

        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(done, "The event never finished bringing its grids in.");
            Assert.That(loadedAlone, Is.EqualTo(Grids), "A grid loaded and moved on the same tick.");
            Assert.That(holding, Is.Not.Null);
            Assert.That(entMan.Deleted(holding!.Value), "The map the grids loaded on was left behind.");

            var grids = entMan.GetComponent<BluespaceErrorRuleComponent>(rule).GridsUid;
            Assert.That(grids, Has.Count.EqualTo(Grids));
            foreach (var grid in grids)
            {
                Assert.That(entMan.GetComponent<TransformComponent>(grid).MapID, Is.EqualTo(ticker.DefaultMap));
                Assert.That(entMan.HasComponent<IFFComponent>(grid), "A grid is missing the group's components.");
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>An event that ends while a hull waits to move takes the hull and its map with it.</summary>
    [Test]
    public async Task EndingEarlyLeavesNothing()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { DummyTicker = false, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var ticker = entMan.System<GameTicker>();
        EntityUid rule = default;
        EntityUid? hull = null;
        EntityUid? holding = null;

        await server.WaitPost(() => Assert.That(ticker.StartGameRule(Rule, out rule)));

        for (var tick = 0; tick < MaxTicks && hull == null; tick++)
        {
            await Step(pair);
            await server.WaitPost(() =>
            {
                if (!entMan.TryGetComponent(rule, out WGBluespaceGridLoadComponent? load) || load.Loaded == null)
                    return;

                hull = load.Loaded;
                holding = load.Map;
                ticker.EndGameRule(rule);
            });
        }

        Assert.That(hull, Is.Not.Null, "No hull ever loaded.");
        await pair.RunTicksSync(10);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(hull!.Value), "The hull outlived its event.");
            Assert.That(entMan.Deleted(holding!.Value), "The hull's map outlived its event.");
            Assert.That(entMan.HasComponent<WGBluespaceGridLoadComponent>(rule), Is.False, "The event is still loading grids.");
        });

        await pair.CleanReturnAsync();
    }

    // The files are parsed on the thread pool, in real time, so the ticks can't run ahead of it.
    private static async Task Step(TestPair pair)
    {
        await Task.Delay(1);
        await pair.RunTicksSync(1);
    }
}
