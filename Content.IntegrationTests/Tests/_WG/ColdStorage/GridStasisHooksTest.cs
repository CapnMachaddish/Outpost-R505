#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._Mono.NPC.HTN;
using Content.Server._WG.ColdStorage;
using Content.Server._WG.Dormancy;
using Content.Server._WG.EntityCensus;
using Content.Server._WG.NpcCrew;
using Content.Server._WG.Tether;
using Content.Server._WG.TradeGoods.Components;
using Content.Server.Ghost.Roles.Components;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.Explosion;
using Content.Shared._WG.Lattice;
using Content.Shared.CCVar;
using Content.Shared.Power.Components;
using Content.Shared.Shuttles.Components;
using Content.Shared.Timing;
using Robust.Server.Physics;
using Robust.Shared;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.ColdStorage;

/// <summary>What stasis never pauses, what wakes a grid in stasis or drops its record, and the census that counts it.</summary>
[TestFixture]
[TestOf(typeof(WGGridStasisSystem))]
public sealed class GridStasisHooksTest
{
    private const int Size = 5;

    /// <summary>A hull with an item and a goat on it.</summary>
    private sealed record Wreck(EntityUid Grid, EntityUid Item, EntityUid Goat);

    /// <summary>Spawn points, docks, curtains, cryo pods, a ghost role and a deed holder inside a paused container stay awake on a grid in stasis.</summary>
    [Test]
    public async Task ExemptClassesStayAwakeOnAGridInStasis()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var stasis = server.System<WGGridStasisSystem>();
        var map = await pair.CreateTestMap();
        Wreck wreck = default!;
        EntityUid spawn = default, dock = default, pod = default, unit = default, card = default, role = default, curtain = default;

        await Enable(pair);
        await server.WaitPost(() =>
        {
            wreck = BuildWreck(pair, map.MapId, new Vector2(0f, 1000f));
            spawn = entMan.SpawnAttachedTo("SpawnPointLatejoin", new EntityCoordinates(wreck.Grid, new Vector2(1.5f, 3.5f)));
            dock = entMan.SpawnAttachedTo("AirlockShuttle", new EntityCoordinates(wreck.Grid, new Vector2(0.5f, 0.5f)));
            entMan.System<SharedTransformSystem>().Unanchor(dock);
            pod = entMan.SpawnAttachedTo("CryoPod", new EntityCoordinates(wreck.Grid, new Vector2(3.5f, 3.5f)));
            unit = entMan.SpawnAttachedTo("CryogenicSleepUnit", new EntityCoordinates(wreck.Grid, new Vector2(1.5f, 1.5f)));

            role = entMan.SpawnAttachedTo("MobMouse", new EntityCoordinates(wreck.Grid, new Vector2(3.5f, 1.5f)));
            entMan.EnsureComponent<GhostRoleComponent>(role);
            curtain = entMan.SpawnAttachedTo("HospitalCurtains", new EntityCoordinates(wreck.Grid, new Vector2(4.5f, 4.5f)));

            card = entMan.SpawnAttachedTo("PassengerIDCard", new EntityCoordinates(wreck.Grid, new Vector2(2.5f, 2.5f)));
            entMan.AddComponent<ShuttleDeedComponent>(card);
            var containers = entMan.System<SharedContainerSystem>();
            containers.Insert(card, containers.EnsureContainer<Container>(wreck.Item, "wg_test"));
        });

        try
        {
            await Look(pair);
            await server.WaitAssertion(() =>
            {
                Assert.That(stasis.IsInStasis(wreck.Grid), Is.True, "Precondition: the wreck sleeps.");
                Assert.Multiple(() =>
                {
                    Assert.That(Paused(entMan, wreck.Item), Is.True, "The container holding the deed was not paused.");
                    Assert.That(Paused(entMan, card), Is.False, "A deed holder was paused with its container.");
                    Assert.That(Paused(entMan, spawn), Is.False, "A spawn point was paused.");
                    Assert.That(Paused(entMan, dock), Is.False, "A dock was paused.");
                    Assert.That(Paused(entMan, curtain), Is.False, "A door that isn't airtight was paused.");
                    Assert.That(Paused(entMan, pod), Is.False, "A cryo pod was paused.");
                    Assert.That(Paused(entMan, unit), Is.False, "A cryo sleep unit was paused.");
                    Assert.That(Paused(entMan, role), Is.False, "A ghost role was paused, which takes it off the list.");
                    Assert.That(Paused(entMan, wreck.Goat), Is.True, "An ordinary mob stayed awake.");
                });
            });

            // The sweep leaves them be as well.
            await server.WaitRunTicks(pair.SecondsToTicks(1.5f));
            await server.WaitAssertion(() =>
            {
                Assert.That(Paused(entMan, spawn) || Paused(entMan, dock) || Paused(entMan, curtain) || Paused(entMan, pod) || Paused(entMan, card), Is.False,
                    "A sweep paused something exempt.");
            });
        }
        finally
        {
            await server.WaitPost(() => server.CfgMan.SetCVar(WGStasisCVars.Enabled, false));
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>A grid that changes map in stasis keeps no record of what it paused and nothing stays paused.</summary>
    [Test]
    public async Task AGridThatChangesMapInStasisLeavesNothingPaused()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var stasis = server.System<WGGridStasisSystem>();
        var maps = server.System<SharedMapSystem>();
        var map = await pair.CreateTestMap();
        Wreck wreck = default!;
        EntityUid otherMap = default;

        await Enable(pair);
        await server.WaitPost(() =>
        {
            wreck = BuildWreck(pair, map.MapId, new Vector2(0f, 1000f));
            otherMap = maps.CreateMap(out _);
        });

        try
        {
            await Look(pair);
            await server.WaitAssertion(() =>
            {
                Assert.That(stasis.IsInStasis(wreck.Grid), Is.True, "Precondition: the wreck sleeps.");
                Assert.That(stasis.Grids[wreck.Grid].Paused, Is.Not.Empty, "Precondition: it paused something.");
            });

            await server.WaitPost(() =>
                entMan.System<SharedTransformSystem>().SetCoordinates(wreck.Grid, new EntityCoordinates(otherMap, new Vector2(0f, 1000f))));
            await server.WaitPost(stasis.EvaluateNow);
            await server.WaitRunTicks(1);

            await server.WaitAssertion(() =>
            {
                var rec = stasis.Grids[wreck.Grid];
                Assert.Multiple(() =>
                {
                    Assert.That(rec.State, Is.EqualTo(WGGridStasisState.Awake), "The record outlived the map change.");
                    Assert.That(rec.Paused, Is.Empty, "The record kept a list of paused entities.");
                    Assert.That(Paused(entMan, wreck.Item) || Paused(entMan, wreck.Goat), Is.False, "Something stayed paused on the new map.");
                });
            });
        }
        finally
        {
            await server.WaitPost(() => server.CfgMan.SetCVar(WGStasisCVars.Enabled, false));
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>Pausing and unpausing the map wakes what sleeps on it, so its grids count as awake again too.</summary>
    [Test]
    public async Task AMapPausedAndResumedLeavesNoGridAsleep()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var stasis = server.System<WGGridStasisSystem>();
        var maps = server.System<SharedMapSystem>();
        var map = await pair.CreateTestMap();
        Wreck wreck = default!;

        await Enable(pair);
        await server.WaitPost(() => wreck = BuildWreck(pair, map.MapId, new Vector2(0f, 1000f)));

        try
        {
            await Look(pair);
            Assert.That(stasis.IsInStasis(wreck.Grid), Is.True, "Precondition: the wreck sleeps.");

            // Once with a look at the grids while the map is paused, and once too quick for one.
            foreach (var looked in new[] { true, false })
            {
                if (looked)
                {
                    await server.WaitPost(() => maps.SetPaused(map.MapId, true));
                    await Look(pair, 1);
                    Assert.That(Paused(entMan, wreck.Item), Is.True, "Precondition: the map is paused.");
                    await server.WaitPost(() => maps.SetPaused(map.MapId, false));
                }
                else
                {
                    // In one call, so no look can come between.
                    await server.WaitPost(() =>
                    {
                        maps.SetPaused(map.MapId, true);
                        maps.SetPaused(map.MapId, false);
                    });
                }

                await Look(pair, 1);
                Assert.That(stasis.IsAsleep(wreck.Grid), Is.False, $"The record outlived the map's pause (looked: {looked}).");
                Assert.That(Paused(entMan, wreck.Item) || Paused(entMan, wreck.Goat), Is.False, "Something stayed paused.");

                await Look(pair);
                Assert.That(stasis.IsInStasis(wreck.Grid), Is.True, "The wreck never slept again.");
                Assert.That(Paused(entMan, wreck.Item), Is.True, "It slept in name only.");
            }
        }
        finally
        {
            await server.WaitPost(() => server.CfgMan.SetCVar(WGStasisCVars.Enabled, false));
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>A battery is charged for the time it was paused, not for what it has run since its map was resumed.</summary>
    [Test]
    public async Task TimeAwayEndsWhenTheMapResumes()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var stasis = server.System<WGGridStasisSystem>();
        var timing = server.ResolveDependency<IGameTiming>();
        var map = await pair.CreateTestMap();
        Wreck wreck = default!;

        await Enable(pair);
        await server.WaitPost(() =>
        {
            wreck = BuildWreck(pair, map.MapId, new Vector2(0f, 1000f));
            var battery = entMan.EnsureComponent<BatteryComponent>(wreck.Item);
            var batteries = entMan.System<BatterySystem>();
            batteries.SetMaxCharge(wreck.Item, 1000f, battery);
            batteries.SetCharge(wreck.Item, 0f, battery);
        });

        try
        {
            await Look(pair);
            await server.WaitAssertion(() =>
            {
                Assert.That(Paused(entMan, wreck.Item), Is.True, "Precondition: the battery is paused.");
                var recharger = entMan.EnsureComponent<BatterySelfRechargerComponent>(wreck.Item);
                recharger.AutoRecharge = true;
                recharger.AutoRechargeRate = 1f;

                // Paused 150 s ago, and its map resumed 50 s ago.
                var rec = stasis.Grids[wreck.Grid];
                rec.PausedAt[rec.Paused.IndexOf(wreck.Item)] = timing.CurTime - TimeSpan.FromSeconds(150);
                rec.ResumedAt = timing.CurTime - TimeSpan.FromSeconds(50);
                stasis.Wake(wreck.Grid);
                Assert.That(entMan.GetComponent<BatteryComponent>(wreck.Item).CurrentCharge, Is.EqualTo(100f).Within(0.5f));
            });
        }
        finally
        {
            await server.WaitPost(() => server.CfgMan.SetCVar(WGStasisCVars.Enabled, false));
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>An item moved from a grid in stasis to a paused map stays paused when the grid wakes, until the map resumes.</summary>
    [Test]
    public async Task WakingAGridLeavesWhatIsOnAPausedMap()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var stasis = server.System<WGGridStasisSystem>();
        var maps = server.System<SharedMapSystem>();
        var map = await pair.CreateTestMap();
        Wreck wreck = default!;

        await Enable(pair);
        await server.WaitPost(() => wreck = BuildWreck(pair, map.MapId, new Vector2(0f, 1000f)));

        try
        {
            await Look(pair);
            await server.WaitAssertion(() =>
            {
                Assert.That(Paused(entMan, wreck.Item), Is.True, "Precondition: the wreck sleeps.");
                var other = maps.CreateMap(out var otherId);
                maps.SetPaused(otherId, true);
                entMan.System<SharedTransformSystem>().SetCoordinates(wreck.Item, new EntityCoordinates(other, Vector2.Zero));
                Assert.That(Paused(entMan, wreck.Item), Is.True, "Precondition: the other map keeps it paused.");

                stasis.Wake(wreck.Grid);
                Assert.That(Paused(entMan, wreck.Goat), Is.False, "The grid didn't wake.");
                Assert.That(Paused(entMan, wreck.Item), Is.True, "An item was unpaused on a paused map.");

                maps.SetPaused(otherId, false);
                Assert.That(Paused(entMan, wreck.Item), Is.False, "The item stayed paused once its map resumed.");
                maps.DeleteMap(otherId);
            });
        }
        finally
        {
            await server.WaitPost(() => server.CfgMan.SetCVar(WGStasisCVars.Enabled, false));
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>Sweep intervals no clock can hold don't stop a grid from sleeping.</summary>
    [Test]
    public async Task AnOddSweepIntervalIsPutRight()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var stasis = server.System<WGGridStasisSystem>();
        var map = await pair.CreateTestMap();
        Wreck wreck = default!;

        await Enable(pair);
        await server.WaitPost(() => wreck = BuildWreck(pair, map.MapId, new Vector2(0f, 1000f)));

        try
        {
            foreach (var sweep in new[] { 1e20f, float.PositiveInfinity, float.NaN, -5f })
            {
                await server.WaitPost(() =>
                {
                    server.CfgMan.SetCVar(WGStasisCVars.Sweep, sweep);
                    stasis.Wake(wreck.Grid, TimeSpan.Zero);
                });
                await Look(pair, 4);
                Assert.That(Paused(entMan, wreck.Item), Is.True, $"The wreck didn't sleep with a sweep of {sweep}.");
                Assert.That(stasis.Grids[wreck.Grid].State, Is.EqualTo(WGGridStasisState.Paused), $"It never finished with a sweep of {sweep}.");
            }
        }
        finally
        {
            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(WGStasisCVars.Sweep, WGStasisCVars.Sweep.DefaultValue);
                server.CfgMan.SetCVar(WGStasisCVars.Enabled, false);
            });
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>The exit of a jump is watched until the ship has landed, through the arrival phase too.</summary>
    [Test]
    public async Task AJumpIsExpectedUntilItLands()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var stasis = server.System<WGGridStasisSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var arrival = server.CfgMan.GetCVar(CCVars.FTLArrivalTime);
            server.CfgMan.SetCVar(CCVars.FTLArrivalTime, 450f);
            var ftl = entMan.AddComponent<FTLComponent>(map.Grid.Owner);
            ftl.StateTime = StartEndTime.FromCurTime(server.ResolveDependency<IGameTiming>(), 550f);
            Assert.That(stasis.NoticeOf(map.Grid.Owner), Is.GreaterThan(TimeSpan.FromSeconds(1000)));

            // A trip no longer than its arrival phase is over before it begins, and the arrival is still to come.
            ftl.StateTime = StartEndTime.FromCurTime(server.ResolveDependency<IGameTiming>(), 0f);
            Assert.That(stasis.NoticeOf(map.Grid.Owner), Is.GreaterThan(TimeSpan.FromSeconds(450)));

            entMan.RemoveComponent<FTLComponent>(map.Grid.Owner);
            server.CfgMan.SetCVar(CCVars.FTLArrivalTime, arrival);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A body that was awake when it was paused is awake after, whoever puts paused bodies to sleep.</summary>
    [Test]
    public async Task AnAwakeBodyIsAwakeAfterAPause([Values] bool engineSleeps)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var stash = server.System<WGSiteStashSystem>();
        var physics = server.System<SharedPhysicsSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var was = server.CfgMan.GetCVar(CVars.PhysicsSleepPausedBodies);
            server.CfgMan.SetCVar(CVars.PhysicsSleepPausedBodies, engineSleeps);
            var item = entMan.SpawnAttachedTo("SheetSteel1", map.GridCoords);
            var body = entMan.GetComponent<PhysicsComponent>(item);
            physics.SetAwake((item, body), true);
            Assert.That(body.Awake, Is.True, "Precondition: the item is awake.");

            Assert.That(stash.PauseEntity(item), Is.True);
            Assert.That(body.Awake, Is.False, "A paused body stayed in the solver.");
            stash.WakeEntity(item);
            Assert.That(body.Awake, Is.True, "The body was left asleep.");

            entMan.DeleteEntity(item);
            server.CfgMan.SetCVar(CVars.PhysicsSleepPausedBodies, was);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A split and a blast beside a grid in stasis wake it, and a blast keeps it awake for a while.</summary>
    [Test]
    public async Task ASplitOrABlastWakesAGridInStasis()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var stasis = server.System<WGGridStasisSystem>();
        var maps = server.System<SharedMapSystem>();
        var map = await pair.CreateTestMap();
        var origin = new Vector2(0f, 1000f);
        Wreck wreck = default!;

        await Enable(pair);
        await server.WaitPost(() => wreck = BuildWreck(pair, map.MapId, origin));

        try
        {
            await Look(pair);
            Assert.That(stasis.IsInStasis(wreck.Grid), Is.True, "Precondition: the wreck sleeps.");

            await server.WaitAssertion(() =>
            {
                var hull = maps.CreateGridEntity(map.MapId);
                EntityUid piece = hull.Owner;
                var xforms = entMan.System<SharedTransformSystem>();
                xforms.SetLocalPosition(piece, origin + new Vector2(20f, 0f));
                maps.SetTile(piece, hull.Comp, Vector2i.Zero, map.Tile.Tile);
                xforms.SetCoordinates(wreck.Item, new EntityCoordinates(piece, new Vector2(0.5f, 0.5f)));
                Assert.That(entMan.GetComponent<TransformComponent>(wreck.Item).GridUid, Is.EqualTo(piece), "Precondition: the item went with the piece.");
                Assert.That(Paused(entMan, wreck.Item), Is.True, "Precondition: the item is still paused.");

                var split = new GridSplitEvent(new[] { piece }, wreck.Grid);
                entMan.EventBus.RaiseLocalEvent(wreck.Grid, ref split, true);

                Assert.That(stasis.IsInStasis(wreck.Grid), Is.False, "A split left the grid in stasis.");
                Assert.That(Paused(entMan, wreck.Item) || Paused(entMan, wreck.Goat), Is.False, "A split left things paused.");
            });

            // The split holds the first wreck awake, so the blast gets one of its own.
            origin += new Vector2(400f, 0f);
            await server.WaitPost(() => wreck = BuildWreck(pair, map.MapId, origin));
            await Look(pair);
            Assert.That(stasis.IsInStasis(wreck.Grid), Is.True, "Precondition: the second wreck sleeps.");

            await server.WaitAssertion(() =>
            {
                var blast = new ExplosionShockwaveEvent(new MapCoordinates(origin + new Vector2(2.5f, 2.5f), map.MapId), 3, null);
                entMan.EventBus.RaiseEvent(EventSource.Local, ref blast);

                Assert.That(stasis.IsInStasis(wreck.Grid), Is.False, "A blast left the grid in stasis.");
            });

            await Look(pair);
            Assert.That(Paused(entMan, wreck.Item) || Paused(entMan, wreck.Goat), Is.False, "A blast left things paused.");
            Assert.That(stasis.IsInStasis(wreck.Grid), Is.False, "The grid slept inside the hold a blast gives it.");
        }
        finally
        {
            await server.WaitPost(() => server.CfgMan.SetCVar(WGStasisCVars.Enabled, false));
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>A Lattice anchor, a ship being flown and one just hit stay awake with nobody near; a point of interest sleeps only with the stations.</summary>
    [Test]
    public async Task WhatTheSectorNeedsOrFightsStaysAwake()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var stasis = server.System<WGGridStasisSystem>();
        var map = await pair.CreateTestMap();
        Wreck anchor = default!, flown = default!, hit = default!, poi = default!, idle = default!;

        await Enable(pair);
        await server.WaitPost(() =>
        {
            anchor = BuildWreck(pair, map.MapId, new Vector2(0f, 1000f));
            entMan.EnsureComponent<WGLatticeAnchorComponent>(anchor.Item);
            flown = BuildWreck(pair, map.MapId, new Vector2(400f, 1000f));
            entMan.EnsureComponent<ShipTargetingComponent>(flown.Goat);
            hit = BuildWreck(pair, map.MapId, new Vector2(800f, 1000f));
            poi = BuildWreck(pair, map.MapId, new Vector2(1200f, 1000f));
            entMan.EnsureComponent<WGTradeStationComponent>(poi.Grid);
            idle = BuildWreck(pair, map.MapId, new Vector2(1600f, 1000f));

            // Hit while it is still awake.
            var ev = new WGCrewHullHitEvent(hit.Grid, flown.Grid);
            entMan.EventBus.RaiseLocalEvent(hit.Grid, ref ev, true);
        });

        try
        {
            await Look(pair, 4);
            await server.WaitAssertion(() =>
            {
                Assert.Multiple(() =>
                {
                    Assert.That(stasis.IsInStasis(idle.Grid), Is.True, "Precondition: an ordinary wreck sleeps.");
                    Assert.That(stasis.IsInStasis(anchor.Grid), Is.False, "A grid holding up the Lattice went to sleep.");
                    Assert.That(stasis.IsInStasis(flown.Grid), Is.False, "A ship firing its guns went to sleep.");
                    Assert.That(stasis.IsInStasis(hit.Grid), Is.False, "A hull went to sleep just after it was hit.");
                    Assert.That(stasis.IsInStasis(poi.Grid), Is.False, "A point of interest slept with stations left out.");
                });

                // The fight is over.
                entMan.RemoveComponent<ShipTargetingComponent>(flown.Goat);
                server.CfgMan.SetCVar(WGStasisCVars.Stations, true);
            });

            await Look(pair, 4);
            await server.WaitAssertion(() =>
            {
                Assert.That(stasis.IsInStasis(flown.Grid), Is.True, "A ship nobody flies any more stayed awake.");
                Assert.That(stasis.IsInStasis(poi.Grid), Is.True, "A point of interest stayed awake with stations let in.");
                Assert.That(stasis.IsInStasis(anchor.Grid), Is.False, "Letting stations in put the Lattice to sleep.");
            });
        }
        finally
        {
            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(WGStasisCVars.Stations, false);
                server.CfgMan.SetCVar(WGStasisCVars.Enabled, false);
            });
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>A rope tied between two grids in stasis wakes and pins both; breaking it lets them sleep again.</summary>
    [Test]
    public async Task ARopePinsBothGridsUntilItBreaks()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var stasis = server.System<WGGridStasisSystem>();
        var ropes = server.System<RopeSystem>();
        var map = await pair.CreateTestMap();
        Wreck a = default!, b = default!;

        await Enable(pair);
        await server.WaitPost(() =>
        {
            a = BuildWreck(pair, map.MapId, new Vector2(0f, 1000f));
            b = BuildWreck(pair, map.MapId, new Vector2(Size + 3f, 1000f));
        });

        try
        {
            await Look(pair);
            Assert.That(stasis.IsInStasis(a.Grid) && stasis.IsInStasis(b.Grid), Is.True, "Precondition: both sleep.");

            EntityUid? rope = null;
            await server.WaitAssertion(() =>
            {
                var pointA = entMan.SpawnAttachedTo("WGRopeAttachPointDebug", new EntityCoordinates(a.Grid, new Vector2(4.5f, 2.5f)));
                var pointB = entMan.SpawnAttachedTo("WGRopeAttachPointDebug", new EntityCoordinates(b.Grid, new Vector2(0.5f, 2.5f)));
                Assert.That(ropes.TryCreateRope(pointA, pointB, "WGRopeDebug", 10f, out rope), Is.True);
                Assert.That(stasis.IsInStasis(a.Grid) || stasis.IsInStasis(b.Grid), Is.False, "Tying a rope left a grid in stasis.");
                Assert.That(stasis.IsPinned(a.Grid) && stasis.IsPinned(b.Grid), Is.True, "A rope pinned no grid.");
            });

            await Look(pair);
            Assert.That(stasis.IsInStasis(a.Grid) || stasis.IsInStasis(b.Grid), Is.False, "A grid with a rope on it slept.");

            await server.WaitPost(() => ropes.BreakRope(rope!.Value));
            await server.WaitAssertion(() =>
                Assert.That(stasis.IsPinned(a.Grid) || stasis.IsPinned(b.Grid), Is.False, "A broken rope left a pin behind."));

            await Look(pair);
            Assert.That(stasis.IsInStasis(a.Grid) && stasis.IsInStasis(b.Grid), Is.True, "The grids stayed awake after the rope broke.");
        }
        finally
        {
            await server.WaitPost(() => server.CfgMan.SetCVar(WGStasisCVars.Enabled, false));
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>The census counts grids in stasis and the entities on them, and none with stasis off.</summary>
    [Test]
    public async Task TheCensusCountsGridsInStasis()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var stasis = server.System<WGGridStasisSystem>();
        var census = server.System<WGEntityCensusSystem>();
        var map = await pair.CreateTestMap();
        Wreck wreck = default!;

        await Enable(pair);
        EntityUid bare = default;
        await server.WaitPost(() =>
        {
            wreck = BuildWreck(pair, map.MapId, new Vector2(0f, 1000f));
            var hull = server.System<SharedMapSystem>().CreateGridEntity(map.MapId);
            server.System<SharedTransformSystem>().SetLocalPosition(hull.Owner, new Vector2(400f, 1000f));
            server.System<SharedMapSystem>().SetTile(hull.Owner, hull.Comp, Vector2i.Zero, map.Tile.Tile);
            bare = hull.Owner;
        });

        try
        {
            await Look(pair);
            Assert.That(stasis.IsInStasis(wreck.Grid) && stasis.IsInStasis(bare), Is.True, "Precondition: the wreck and the bare hull sleep.");

            WGCensus asleep = default!;
            await server.WaitPost(() => asleep = census.TakeNow());
            Assert.Multiple(() =>
            {
                Assert.That(asleep.StasisGrids, Is.EqualTo(stasis.Grids.Keys.Count(stasis.IsInStasis)), "The census missed a grid in stasis, such as one with nothing on it.");
                Assert.That(asleep.StasisEntities, Is.GreaterThanOrEqualTo(2), "The census didn't count what sits on it.");
            });

            await server.WaitPost(() => server.CfgMan.SetCVar(WGStasisCVars.Enabled, false));
            WGCensus awake = default!;
            await server.WaitPost(() => awake = census.TakeNow());
            Assert.Multiple(() =>
            {
                Assert.That(awake.StasisGrids, Is.EqualTo(0), "The census counted a grid with stasis off.");
                Assert.That(awake.StasisEntities, Is.EqualTo(0), "The census counted entities with stasis off.");
            });
        }
        finally
        {
            await server.WaitPost(() => server.CfgMan.SetCVar(WGStasisCVars.Enabled, false));
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>Turns stasis on with no idle wait, no budget limit and a one-second sweep; NPCs stay put.</summary>
    private static async Task Enable(TestPair pair)
    {
        await pair.Server.WaitPost(() =>
        {
            var cfg = pair.Server.CfgMan;
            cfg.SetCVar(CCVars.NPCEnabled, false);
            cfg.SetCVar(WGStasisCVars.Idle, 0f);
            cfg.SetCVar(WGStasisCVars.Budget, 1000f);
            cfg.SetCVar(WGStasisCVars.Sweep, 1f);
            cfg.SetCVar(WGStasisCVars.Enabled, true);
        });
    }

    /// <summary>Has the system look at every grid a few times, a tick apart: enough to notice, idle and pause.</summary>
    private static async Task Look(TestPair pair, int times = 3)
    {
        var stasis = pair.Server.System<WGGridStasisSystem>();
        for (var i = 0; i < times; i++)
        {
            await pair.Server.WaitPost(stasis.EvaluateNow);
            await pair.Server.WaitRunTicks(1);
        }
    }

    /// <summary>A square hull with a loose item and a goat on it; call on the server thread.</summary>
    private static Wreck BuildWreck(TestPair pair, MapId mapId, Vector2 position)
    {
        var entMan = pair.Server.EntMan;
        var maps = pair.Server.System<SharedMapSystem>();
        var grid = maps.CreateGridEntity(mapId);
        pair.Server.System<SharedTransformSystem>().SetLocalPosition(grid.Owner, position);
        var tiles = new List<(Vector2i, Tile)>();
        for (var x = 0; x < Size; x++)
        for (var y = 0; y < Size; y++)
            tiles.Add((new Vector2i(x, y), pair.TestMap!.Tile.Tile));

        maps.SetTiles(grid.Owner, grid.Comp, tiles);
        var item = entMan.SpawnAttachedTo("SheetSteel1", new EntityCoordinates(grid.Owner, new Vector2(2.5f, 2.5f)));
        var goat = entMan.SpawnAttachedTo("MobGoat", new EntityCoordinates(grid.Owner, new Vector2(3.5f, 2.5f)));
        return new Wreck(grid.Owner, item, goat);
    }

    private static bool Paused(IEntityManager entMan, EntityUid uid)
    {
        return entMan.GetComponent<MetaDataComponent>(uid).EntityPaused;
    }
}
