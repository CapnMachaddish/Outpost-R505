#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using Content.Server._Mono.Cleanup;
using Content.Server.Shuttles.Systems;
using Content.Shared._Mono.CCVar;
using Content.Shared._WG.Cleanup;
using Content.Shared.Shuttles.Components;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.UnitTesting.Pool;
using Serilog.Events;

namespace Content.IntegrationTests.Tests._WG.Cleanup;

/// <summary>Cleanup's cvars do what they say, and values that make no sense keep things instead of deleting them.</summary>
[TestFixture]
public sealed class CleanupCVarTest
{
    private const string Junk = "Crowbar";
    private const float SweepDelay = 3f;

    /// <summary>Far from the test grid at the origin.</summary>
    private static readonly Vector2 Lonely = new(6000f, 6000f);

    [Test]
    public async Task ImpactSweepWaitsOutItsDelay()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var cfg = server.CfgMan;
        var map = await pair.CreateTestMap();
        var space = entMan.System<SpaceCleanupSystem>();
        var centre = new EntityCoordinates(map.MapUid, Lonely);
        EntityUid junk = default;

        await server.WaitPost(() =>
        {
            // no full pass may take the junk first
            cfg.SetCVar(WGCleanupCVars.SpaceInterval, 0f);
            junk = entMan.Spawn(Junk, new MapCoordinates(Lonely + new Vector2(2f, 0f), map.MapId));
        });
        // a young server's clock is still under the delay, which hid the sweep running at once
        await pair.RunSeconds(SweepDelay + 2f);

        await server.WaitAssertion(() =>
        {
            Assert.That(server.Timing.CurTime.TotalSeconds, Is.GreaterThan(SweepDelay));
            Assert.That(space.WGPassesOff, Is.True);
            Assert.That(space.WGShouldEntityCleanup(junk, 1f), Is.True, "Lonely junk should be sweepable, or this test shows nothing.");

            var before = space.WGPendingSweeps;
            foreach (var radius in new[] { 0f, -5f, float.NaN, float.PositiveInfinity })
            {
                space.QueueSweep(centre, TimeSpan.Zero, radius, 1f);
            }

            space.QueueSweep(centre, TimeSpan.Zero, 10f, -1f);
            space.QueueSweep(centre, TimeSpan.Zero, 10f, float.NaN);
            Assert.That(space.WGPendingSweeps, Is.EqualTo(before), "A sweep with no real radius or a negative aggression was queued.");

            space.QueueSweep(centre, TimeSpan.FromSeconds(SweepDelay), 10f, 1f);
            space.QueueSweep(new EntityCoordinates(map.MapUid, Lonely + new Vector2(1f, 1f)), TimeSpan.FromSeconds(SweepDelay), 10f, 1f);
            Assert.That(space.WGPendingSweeps, Is.EqualTo(before + 1), "A second sweep of the same spot was queued.");
        });

        await pair.RunTicksSync(10);
        await server.WaitAssertion(() =>
            Assert.That(entMan.EntityExists(junk), Is.True, "The sweep ran before its delay was up."));

        await pair.RunSeconds(SweepDelay + 1f);
        await server.WaitAssertion(() =>
            Assert.That(entMan.EntityExists(junk), Is.False, "The sweep never ran."));

        await server.WaitAssertion(() =>
        {
            var before = space.WGPendingSweeps;
            space.QueueSweep(centre, TimeSpan.FromSeconds(SweepDelay), 10f, 1f);
            space.QueueSweep(centre, TimeSpan.Zero, 10f, 1f);
            Assert.That(space.WGPendingSweeps, Is.EqualTo(before + 2), "A sweep due sooner was dropped for one due later.");
        });
        await pair.RunSeconds(SweepDelay + 1f);

        await server.WaitPost(() => cfg.SetCVar(WGCleanupCVars.SpaceInterval, WGCleanupCVars.SpaceInterval.DefaultValue));
        await pair.CleanReturnAsync();
    }

    /// <summary>Space junk is logged as one count, not a line each, unless wg.cleanup.space_log asks for the lines.</summary>
    [TestCase(false)]
    [TestCase(true)]
    public async Task SpaceJunkIsLoggedAsACount(bool each)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var cfg = server.CfgMan;
        var map = await pair.CreateTestMap();
        var log = new CleanupLines();
        var junk = new List<EntityUid>();
        var root = server.ResolveDependency<ILogManager>().RootSawmill;

        await server.WaitPost(() =>
        {
            root.AddHandler(log);
            // no full pass may take the junk first
            cfg.SetCVar(WGCleanupCVars.SpaceInterval, 0f);
            cfg.SetCVar(WGCleanupCVars.SpaceLog, each);
            for (var i = 0; i < 3; i++)
            {
                junk.Add(entMan.Spawn(Junk, new MapCoordinates(Lonely + new Vector2(i, 0f), map.MapId)));
            }
        });
        await pair.RunTicksSync(5);
        await server.WaitPost(() => entMan.System<SpaceCleanupSystem>()
            .QueueSweep(new EntityCoordinates(map.MapUid, Lonely), TimeSpan.Zero, 10f, 1f));
        await pair.RunTicksSync(3);

        // the count is written between passes, so not while they are off
        await server.WaitPost(() => cfg.SetCVar(WGCleanupCVars.SpaceInterval, WGCleanupCVars.SpaceInterval.DefaultValue));
        await pair.RunTicksSync(3);

        await server.WaitPost(() =>
        {
            root.RemoveHandler(log);
            cfg.SetCVar(WGCleanupCVars.SpaceLog, WGCleanupCVars.SpaceLog.DefaultValue);
        });

        Assert.That(junk.TrueForAll(uid => !entMan.EntityExists(uid)), "The sweep left the junk.");
        Assert.That(log.Entities, Is.EqualTo(each ? junk.Count : 0), "Lines written for single entities.");
        Assert.That(log.Counts, Is.Not.Empty, "The count was never written.");
        await pair.CleanReturnAsync();
    }

    /// <summary>Counts space cleanup's log lines.</summary>
    private sealed class CleanupLines : ILogHandler
    {
        public readonly List<string> Counts = new();
        public int Entities;

        public void Log(string sawmillName, LogEvent message)
        {
            if (sawmillName != "system.space_cleanup")
                return;

            var line = message.RenderMessage();
            if (line.StartsWith("Cleanup deleting entity"))
                Entities++;
            else if (line.StartsWith("Deleted "))
                Counts.Add(line);
        }
    }

    /// <summary>The sweep after a ramming is where the ramming was, not wherever the ship is by then.</summary>
    [Test]
    public async Task ImpactSweepStaysWhereTheRammingWas()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var cfg = server.CfgMan;
        var map = await pair.CreateTestMap();
        var flown = new Vector2(0f, 500f);
        EntityUid debris = default;
        EntityUid bystander = default;

        await server.WaitPost(() =>
        {
            cfg.SetCVar(WGCleanupCVars.SpaceInterval, 0f);
            debris = entMan.Spawn(Junk, new MapCoordinates(Lonely + new Vector2(2f, 0f), map.MapId));
            bystander = entMan.Spawn(Junk, new MapCoordinates(Lonely + flown + new Vector2(2f, 0f), map.MapId));

            var xforms = entMan.System<SharedTransformSystem>();
            var hull = CreateHull(entMan, map);
            var offset = new Vector2(200f, 0f);
            xforms.SetWorldPosition(hull, Lonely + offset);
            entMan.System<SpaceCleanupSystem>().QueueSweep(new EntityCoordinates(hull, -offset), TimeSpan.FromSeconds(1), 10f, 1f);
            xforms.SetWorldPosition(hull, Lonely + offset + flown);
        });
        await pair.RunSeconds(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.EntityExists(debris), Is.False, "The debris of the ramming was left.");
            Assert.That(entMan.EntityExists(bystander), Is.True, "The sweep followed the ship.");
            cfg.SetCVar(WGCleanupCVars.SpaceInterval, WGCleanupCVars.SpaceInterval.DefaultValue);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GridTimerCountsThePassInterval()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var cfg = server.CfgMan;
        var map = await pair.CreateTestMap();
        var cleanup = entMan.System<GridCleanupSystem>();

        await server.WaitPost(() =>
        {
            cfg.SetCVar(WGCleanupCVars.GridInterval, 60f);
            cleanup.WGRestartPass();
        });
        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            var hull = CreateHull(entMan, map);
            Assert.That(cleanup.WGShouldEntityCleanup(hull), Is.False);
            Assert.That(entMan.GetComponent<GridCleanupGridComponent>(hull).CleanupAccumulator, Is.EqualTo(TimeSpan.FromSeconds(60)),
                "A check should count for one pass interval.");

            // changed mid-pass: the pass in progress still stands for the interval it started with
            cfg.SetCVar(WGCleanupCVars.GridInterval, 900f);
            Assert.That(cleanup.WGShouldEntityCleanup(hull), Is.False);
            Assert.That(entMan.GetComponent<GridCleanupGridComponent>(hull).CleanupAccumulator, Is.EqualTo(TimeSpan.FromSeconds(120)));
            entMan.DeleteEntity(hull);

            foreach (var off in new[] { 0f, -30f, float.NaN })
            {
                cfg.SetCVar(WGCleanupCVars.GridInterval, off);
                Assert.That(cleanup.WGPassesOff, Is.True, $"An interval of {off} should turn passes off.");
            }

            cfg.SetCVar(WGCleanupCVars.GridInterval, 0.001f);
            Assert.That(cleanup.WGPassesOff, Is.False);

            // debug mode starts passes more often and counts each as a whole interval
            cfg.SetCVar(WGCleanupCVars.GridInterval, 60f);
            cfg.SetCVar(MonoCVars.CleanupDebug, true);
            cleanup.WGRestartPass();
        });
        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            var hull = CreateHull(entMan, map);
            Assert.That(cleanup.WGShouldEntityCleanup(hull), Is.False);
            Assert.That(entMan.GetComponent<GridCleanupGridComponent>(hull).CleanupAccumulator, Is.EqualTo(TimeSpan.FromSeconds(60)));
            entMan.DeleteEntity(hull);

            cfg.SetCVar(MonoCVars.CleanupDebug, MonoCVars.CleanupDebug.DefaultValue);
            cfg.SetCVar(WGCleanupCVars.GridInterval, WGCleanupCVars.GridInterval.DefaultValue);
            cleanup.WGRestartPass();
        });
        await pair.RunTicksSync(3);

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task BadGridCVarsKeepTheGrid()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var cfg = server.CfgMan;
        var map = await pair.CreateTestMap();
        var cleanup = entMan.System<GridCleanupSystem>();

        await server.WaitAssertion(() =>
        {
            var wreck = CreateHull(entMan, map);
            Assert.That(GetsCleaned(cleanup, wreck), Is.True, "A bare hull should go, or this test shows nothing.");
            entMan.DeleteEntity(wreck);

            var hull = CreateHull(entMan, map);
            cfg.SetCVar(MonoCVars.GridCleanupMaxValue, float.NaN);
            Assert.That(GetsCleaned(cleanup, hull), Is.False, "A max value that isn't a number let cleanup ignore price.");
            cfg.SetCVar(MonoCVars.GridCleanupMaxValue, MonoCVars.GridCleanupMaxValue.DefaultValue);

            Assert.DoesNotThrow(() => cfg.SetCVar(MonoCVars.GridCleanupDuration, float.NaN));
            Assert.That(GetsCleaned(cleanup, hull), Is.False, "A duration that isn't a number should never end.");
            // Huge steps on a tiny scale, against a wait that never ends.
            cfg.SetCVar(MonoCVars.GridCleanupAggressiveTiles, int.MaxValue);
            for (var i = 0; i < 50; i++)
            {
                Assert.That(cleanup.WGShouldEntityCleanup(hull), Is.False, "A wait that never ends ended.");
            }

            cfg.SetCVar(MonoCVars.GridCleanupAggressiveTiles, MonoCVars.GridCleanupAggressiveTiles.DefaultValue);

            Assert.DoesNotThrow(() => cfg.SetCVar(MonoCVars.GridCleanupDuration, float.MaxValue));
            Assert.That(GetsCleaned(cleanup, hull), Is.False);
            cfg.SetCVar(MonoCVars.GridCleanupDuration, MonoCVars.GridCleanupDuration.DefaultValue);

            foreach (var tiles in new[] { -10, 0 })
            {
                cfg.SetCVar(MonoCVars.GridCleanupAggressiveTiles, tiles);
                Assert.DoesNotThrow(() => cleanup.WGShouldEntityCleanup(hull), $"Aggressive tiles of {tiles} threw.");
            }

            cfg.SetCVar(MonoCVars.GridCleanupAggressiveTiles, -10);
            entMan.GetComponent<GridCleanupGridComponent>(hull).CleanupAccumulator = TimeSpan.Zero;
            Assert.That(GetsCleaned(cleanup, hull), Is.False, "A negative tile count should keep the grid.");
            cfg.SetCVar(MonoCVars.GridCleanupAggressiveTiles, MonoCVars.GridCleanupAggressiveTiles.DefaultValue);

            entMan.DeleteEntity(hull);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NegativeSpaceRadiiKeepTheEntity()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var cfg = server.CfgMan;
        var map = await pair.CreateTestMap();
        var space = entMan.System<SpaceCleanupSystem>();
        EntityUid junk = default;

        await server.WaitPost(() =>
        {
            cfg.SetCVar(WGCleanupCVars.SpaceInterval, 0f);
            junk = entMan.Spawn(Junk, new MapCoordinates(Lonely, map.MapId));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(space.WGShouldEntityCleanup(junk, 1f), Is.True, "Lonely junk should go, or this test shows nothing.");
            Assert.That(space.WGShouldEntityCleanup(junk, -1f), Is.False, "A negative aggression cleaned up.");

            cfg.SetCVar(MonoCVars.SpaceCleanupDistance, -1f);
            Assert.That(space.WGShouldEntityCleanup(junk, 1f), Is.False, "A negative player distance cleaned up.");
            cfg.SetCVar(MonoCVars.SpaceCleanupDistance, MonoCVars.SpaceCleanupDistance.DefaultValue);

            cfg.SetCVar(MonoCVars.CleanupMaxGridDistance, -1f);
            Assert.That(space.WGShouldEntityCleanup(junk, 1f), Is.False, "A negative grid distance cleaned up.");
            cfg.SetCVar(MonoCVars.CleanupMaxGridDistance, MonoCVars.CleanupMaxGridDistance.DefaultValue);

            Assert.That(space.WGShouldEntityCleanup(junk, 1f), Is.True);
            entMan.DeleteEntity(junk);
            cfg.SetCVar(WGCleanupCVars.SpaceInterval, WGCleanupCVars.SpaceInterval.DefaultValue);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A worthless, unpowered hull with its IFF label hidden, big enough for the full wait and distance.</summary>
    private static EntityUid CreateHull(IEntityManager entMan, TestMapData map)
    {
        var maps = entMan.System<SharedMapSystem>();
        var grid = maps.CreateGridEntity(map.MapId);
        for (var x = 0; x < 4; x++)
        {
            for (var y = 0; y < 4; y++)
            {
                maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), map.Tile.Tile);
            }
        }

        entMan.EnsureComponent<IFFComponent>(grid.Owner);
        entMan.System<ShuttleSystem>().AddIFFFlag(grid.Owner, IFFFlags.HideLabel);
        return grid.Owner;
    }

    /// <summary>Whether cleanup takes the grid within twelve checks, more than the default wait needs.</summary>
    private static bool GetsCleaned(GridCleanupSystem cleanup, EntityUid grid)
    {
        for (var i = 0; i < 12; i++)
        {
            if (cleanup.WGShouldEntityCleanup(grid))
                return true;
        }

        return false;
    }
}
