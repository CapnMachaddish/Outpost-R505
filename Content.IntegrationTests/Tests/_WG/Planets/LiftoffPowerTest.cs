#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._CE.ZLevels.Core;
using Content.Server._WG.Planets.Flight;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared._WG.Planets;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using static Content.IntegrationTests.Tests._WG.Planets.PlanetFixture;

namespace Content.IntegrationTests.Tests._WG.Planets;

/// <summary>The flight panel's power readout after engines are switched and moved (report #1843), and liftoff on lift alone.</summary>
[TestFixture]
[TestOf(typeof(ThrusterSystem))]
public sealed class LiftoffPowerTest
{
    // Aerumna's surface gravity.
    private const float AerumnaGravity = 3f;

    // APC output in engine loads: enough for both engines, short if either were counted twice.
    private const float SupplyInEngineLoads = 2.5f;

    private const float EngineForce = 50000f;

    // Deck-edge columns: the APC and its cable, the engine that stays, and the moved engine before and after.
    private const int CableX = 7;
    private const int StayX = 8;
    private const int MovedFromX = 6;
    private const int MovedToX = 5;

    // Past the APC cable's reach.
    private const int DeadX = 13;

    // The console readout is swept once a second.
    private const float Refresh = 1.5f;

    /// <summary>
    /// Toggling an engine off and on, then unanchoring it and anchoring it a tile over, leaves the lift, the power
    /// readout and the console reading the same as on an identical ship built with the engine already there.
    /// </summary>
    [Test]
    public async Task ToggledAndMovedEngineReadsLikeAFreshShip()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var zLevels = server.System<CEZLevelsSystem>();
        var index = server.System<WGThrusterIndexSystem>();
        var xforms = server.System<SharedTransformSystem>();

        await EnableFeature(pair);
        var layers = await BuildStandalone(pair);

        try
        {
            var ground = layers[0];
            await server.WaitPost(() => em.GetComponent<WGPlanetLayerComponent>(ground).Gravity = AerumnaGravity);
            await LayTiles(pair, ground, new Vector2i(-8, -8), new Vector2i(64, 24));
            var mapId = await MapIdOf(pair, ground);

            var handled = await BuildPoweredShip(pair, mapId, Vector2.Zero, MovedFromX);
            var fresh = await BuildPoweredShip(pair, mapId, new Vector2(40f, 0f), MovedToX);
            var all = handled.Engines.Concat(fresh.Engines).ToList();
            await WaitForSteadyPower(pair, all);

            var engine = handled.Engines[0];
            var load = 0f;

            await server.WaitAssertion(() =>
            {
                load = em.GetComponent<ThrusterComponent>(engine).OriginalLoad;
                Assert.That(load, Is.GreaterThan(0f), "A zero-load engine cannot test the power readout.");

                server.System<ThrusterSystem>().WgSetThrusterEnabled(engine, false);
                Assert.That(em.GetComponent<ThrusterComponent>(engine).Enabled, Is.False, "The engine did not toggle off.");
            });
            await RunWorldSeconds(pair, 1f);

            await server.WaitAssertion(() =>
            {
                server.System<ThrusterSystem>().WgSetThrusterEnabled(engine, true);
                Assert.That(em.GetComponent<ThrusterComponent>(engine).Enabled, Is.True, "The engine did not toggle back on.");
            });
            await RunWorldSeconds(pair, 1f);

            await server.WaitAssertion(() => Assert.That(xforms.Unanchor(engine), Is.False, "The engine is still anchored."));
            await RunWorldSeconds(pair, 1f);

            await server.WaitAssertion(() =>
            {
                zLevels.WgGetAtmospherePower(handled.Hull, out var demand, out _, out _);
                Assert.That(demand, Is.EqualTo(load).Within(1f), "An unanchored engine must leave the power readout.");

                xforms.SetLocalPosition(engine, EdgeTile(MovedToX));
                Assert.That(xforms.AnchorEntity(engine), Is.True, "The moved engine did not re-anchor.");
            });

            await WaitForSteadyPower(pair, all);
            await RunWorldSeconds(pair, Refresh);

            await server.WaitAssertion(() =>
            {
                zLevels.WgGetAtmospherePower(handled.Hull, out var demand, out var deficit, out var shortfall);
                zLevels.WgGetAtmospherePower(fresh.Hull, out var freshDemand, out var freshDeficit, out var freshShortfall);
                var lifts = zLevels.WgTryGetLiftRatio(handled.Hull, out var ratio);
                var freshLifts = zLevels.WgTryGetLiftRatio(fresh.Hull, out var freshRatio);
                var canLift = zLevels.WgCanLiftoff(handled.Hull, out var reason);
                var freshCanLift = zLevels.WgCanLiftoff(fresh.Hull, out var freshReason);
                var indexed = index.ThrustersOn(handled.Hull);
                var freshIndexed = index.ThrustersOn(fresh.Hull);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(freshDemand, Is.EqualTo(2f * load).Within(1f), "Precondition: the fresh ship counts each engine once.");
                    Assert.That(freshDeficit, Is.False, "Precondition: the fresh ship's APC covers both engines.");

                    Assert.That(demand, Is.EqualTo(freshDemand).Within(1f), "The handled ship's hover demand differs from a fresh ship's.");
                    Assert.That(deficit, Is.EqualTo(freshDeficit), "The handled ship's power verdict differs from a fresh ship's.");
                    Assert.That(shortfall, Is.EqualTo(freshShortfall).Within(1f), "The handled ship's shortfall differs from a fresh ship's.");

                    Assert.That(lifts, Is.EqualTo(freshLifts));
                    Assert.That(ratio, Is.EqualTo(freshRatio).Within(1e-4f), "The handled ship's lift ratio differs from a fresh ship's.");
                    Assert.That(canLift, Is.EqualTo(freshCanLift), "The liftoff gate disagrees between the two ships.");
                    Assert.That(reason, Is.EqualTo(freshReason));

                    Assert.That(indexed, Is.Not.Null);
                    Assert.That(indexed, Does.Contain(engine), "The moved engine left the thruster index.");
                    Assert.That(indexed?.Count, Is.EqualTo(freshIndexed?.Count), "The thruster index holds a different engine count.");

                    var receiver = em.GetComponent<ApcPowerReceiverComponent>(engine);
                    var freshReceiver = em.GetComponent<ApcPowerReceiverComponent>(fresh.Engines[0]);
                    Assert.That(receiver.Provider, Is.Not.Null, "The moved engine did not relink to the APC.");
                    Assert.That(receiver.Load, Is.EqualTo(freshReceiver.Load).Within(0.01f), "The moved engine draws a different load.");

                    Assert.That(em.TryGetComponent(FindShuttleConsole(em, handled.Hull), out WGConsoleOrbitTargetComponent? readout), Is.True,
                        "The handled ship's console has no flight readout.");
                    Assert.That(em.TryGetComponent(FindShuttleConsole(em, fresh.Hull), out WGConsoleOrbitTargetComponent? freshReadout), Is.True,
                        "The fresh ship's console has no flight readout.");

                    if (readout != null && freshReadout != null)
                    {
                        Assert.That(readout.AtmospherePowerDemand, Is.EqualTo(freshReadout.AtmospherePowerDemand).Within(1f));
                        Assert.That(readout.AtmospherePowerDeficit, Is.EqualTo(freshReadout.AtmospherePowerDeficit));
                        Assert.That(readout.AtmospherePowerShortfall, Is.EqualTo(freshReadout.AtmospherePowerShortfall).Within(1f),
                            "The console's \"short\" readout differs from a fresh ship's.");
                    }
                }
            });
        }
        finally
        {
            await Teardown(pair, layers);
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>An engine out of the APC's reach leaves the ship short of power, but not of lift: it takes off and enters the air.</summary>
    [TestCase(false)]
    [TestCase(true)]
    public async Task AnUnpoweredEngineStopsNeitherLiftoffNorEntry(bool fromOrbit)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var zLevels = server.System<CEZLevelsSystem>();

        await EnableFeature(pair);
        var layers = await BuildStandalone(pair);

        try
        {
            await LayTiles(pair, layers[0], new Vector2i(-8, -8), new Vector2i(32, 24));
            var ship = await BuildPoweredShip(pair, await MapIdOf(pair, fromOrbit ? layers[^1] : layers[0]), Vector2.Zero, MovedToX);
            await server.WaitPost(() => em.SpawnAttachedTo("Thruster", new EntityCoordinates(ship.Hull, EdgeTile(DeadX))));
            await WaitForSteadyPower(pair, ship.Engines);

            await server.WaitAssertion(() =>
            {
                zLevels.WgGetAtmospherePower(ship.Hull, out _, out var deficit);
                Assert.That(deficit, Is.True, "Precondition: the dead engine leaves the ship short of power.");
                Assert.That(zLevels.WgTryGetLiftRatio(ship.Hull, out var ratio) && ratio >= CEZLevelsSystem.WGFullLiftRatio, Is.True,
                    "Precondition: the running engines can lift the ship.");

                if (fromOrbit)
                    return;

                Assert.That(zLevels.WgCanLiftoff(ship.Hull, out var reason), Is.True, $"Liftoff was refused: {reason}");
                Assert.That(zLevels.WgHasSteadyLift(ship.Hull), Is.True);

                // In a burst an overloaded grid's engines give full lift, but they stop again before the hull is up.
                foreach (var engine in ship.Engines)
                {
                    em.EnsureComponent<WGAtmosphereThrusterComponent>(engine).PowerLimited = true;
                }

                Assert.That(zLevels.WgCanLiftoff(ship.Hull, out _), Is.False, "Liftoff counted engines that are about to rest.");
                Assert.That(zLevels.WgHasSteadyLift(ship.Hull), Is.False, "The console would show a liftoff that is refused as ready.");
            });

            if (fromOrbit)
            {
                Assert.That(await EnterAtmosphere(pair, ship.Hull, confirmed: false, settle: 0f), Is.Null,
                    "Orbit entry asked for a confirmation a ship with full lift doesn't need.");
            }
        }
        finally
        {
            await Teardown(pair, layers);
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>A test hull with its ordinary engines replaced by two paid engines on one APC at the deck edge.</summary>
    private static async Task<(EntityUid Hull, List<EntityUid> Engines)> BuildPoweredShip(TestPair pair, MapId map, Vector2 offset, int engineX)
    {
        var server = pair.Server;
        var em = server.EntMan;
        var hull = await BuildHull(pair, map, offset);
        await MapInitHull(pair, hull);
        await RemoveOrdinaryThrusters(pair, hull);

        var engines = new List<EntityUid>();

        await server.WaitPost(() =>
        {
            var cable = new EntityCoordinates(hull, EdgeTile(CableX));
            em.SpawnAttachedTo("CableApcExtension", cable);
            var apc = em.SpawnAttachedTo("APCBasic", cable);

            foreach (var x in new[] { engineX, StayX })
            {
                var uid = em.SpawnAttachedTo("Thruster", new EntityCoordinates(hull, EdgeTile(x)));
                server.System<ThrusterSystem>().WgSetRatedThrust(uid, EngineForce);
                engines.Add(uid);
            }

            var batteries = server.System<BatterySystem>();
            batteries.SetMaxCharge(apc, 1000000f);
            batteries.SetCharge(apc, 1000000f);

            var supply = em.GetComponent<PowerNetworkBatteryComponent>(apc);
            supply.MaxSupply = em.GetComponent<ThrusterComponent>(engines[0]).OriginalLoad * SupplyInEngineLoads;
            supply.SupplyRampTolerance = 100000f;
            supply.SupplyRampRate = 100000f;
        });

        return (hull, engines);
    }

    /// <summary>Centre of a tile in the deck-edge row an unrotated engine's nozzle faces out of.</summary>
    private static Vector2 EdgeTile(int x)
    {
        var nozzle = Angle.Zero.Opposite().ToWorldVec();
        Assert.That(MathF.Abs(nozzle.Y), Is.GreaterThan(0.5f), "An unrotated engine no longer exhausts along Y.");
        return new Vector2(x + 0.5f, nozzle.Y > 0f ? 14.5f : 0.5f);
    }

    /// <summary>Runs the world until every engine is linked, running and off the overload pulse.</summary>
    private static async Task WaitForSteadyPower(TestPair pair, List<EntityUid> engines)
    {
        var em = pair.Server.EntMan;
        var steady = false;

        for (var i = 0; i < 40 && !steady; i++)
        {
            await RunWorldSeconds(pair, 0.5f);
            await pair.Server.WaitPost(() => steady = engines.All(uid => Steady(em, uid)));
        }

        Assert.That(steady, Is.True, "The engines never settled linked, running and off the overload pulse.");
    }

    private static bool Steady(IEntityManager em, EntityUid uid)
    {
        return em.GetComponent<ThrusterComponent>(uid).IsOn
               && em.GetComponent<ApcPowerReceiverComponent>(uid).Provider != null
               && !(em.TryGetComponent(uid, out WGAtmosphereThrusterComponent? state) && state.PowerLimited);
    }

    private static async Task<MapId> MapIdOf(TestPair pair, EntityUid layer)
    {
        var mapId = MapId.Nullspace;
        await pair.Server.WaitPost(() => mapId = pair.Server.EntMan.GetComponent<MapComponent>(layer).MapId);
        return mapId;
    }
}
