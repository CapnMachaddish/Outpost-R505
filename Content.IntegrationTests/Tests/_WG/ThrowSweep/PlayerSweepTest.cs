#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._WG.ThrowSweep;
using Content.Server.Gateway.Components;
using Content.Server.Shuttles.Components;
using Content.Shared._WG.CCVar;
using Content.Shared.Teleportation.Components;
using Content.Shared.Teleportation.Systems;
using Robust.Shared;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests._WG.ThrowSweep;

/// <summary>Players stop at a hull they meet at speed, at the live physics rate of one step per tick.</summary>
[TestFixture]
[TestOf(typeof(WGThrowSweepSystem))]
public sealed class PlayerSweepTest
{
    private const int Players = 10;
    private const int Width = 34;
    private const int Depth = 8;

    /// <summary>A ship runs into players floating in space. Its hull is two walls thick, so a body that gets in stays in.</summary>
    [TestCase(true)]
    [TestCase(false)]
    public async Task ShipDoesNotSwallowFloatingPlayers(bool sweep)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var xforms = server.System<SharedTransformSystem>();
        var physics = server.System<SharedPhysicsSystem>();
        var ship = EntityUid.Invalid;
        var bodies = new List<EntityUid>();

        try
        {
            SetUp(pair, sweep ? ThrowSweepCVars.SweepSpeed.DefaultValue : 0f);
            await server.WaitPost(() => ship = BuildShip(pair, map.MapId, new Vector2(500f, 500f)));
            var sessions = await server.AddDummySessions(Players);
            await server.WaitPost(() =>
            {
                for (var i = 0; i < Players; i++)
                {
                    var uid = em.Spawn("MobHuman", new MapCoordinates(503f + i * 2.83f, 494f, map.MapId));
                    server.PlayerMan.SetAttachedEntity(sessions[i], uid);
                    bodies.Add(uid);
                }

                physics.SetLinearVelocity(ship, new Vector2(0f, -20f));
            });
            await pair.RunSeconds(2);

            await server.WaitAssertion(() =>
            {
                var inside = 0;
                foreach (var uid in bodies)
                {
                    var local = Vector2.Transform(xforms.GetWorldPosition(uid), xforms.GetInvWorldMatrix(ship));
                    if (local.Y > -0.1f)
                        inside++;
                }

                if (sweep)
                    Assert.That(inside, Is.Zero, "A ship passed over players and left them in its hull.");
                else
                    Assert.That(inside, Is.Positive, "Without the sweep players should end up in the hull; the test no longer reproduces it.");
            });

            await server.WaitPost(() =>
            {
                foreach (var uid in bodies)
                    em.DeleteEntity(uid);
            });
            await server.RemoveAllDummySessions();
        }
        finally
        {
            TearDown(pair);
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>A ship turning on the spot sweeps its end into floating players, and pushes them along instead.</summary>
    [TestCase(true)]
    [TestCase(false)]
    public async Task TurningShipDoesNotSwallowFloatingPlayers(bool sweep)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var xforms = server.System<SharedTransformSystem>();
        var physics = server.System<SharedPhysicsSystem>();
        var ship = EntityUid.Invalid;
        var bodies = new List<EntityUid>();

        try
        {
            SetUp(pair, sweep ? ThrowSweepCVars.SweepSpeed.DefaultValue : 0f);
            await server.WaitPost(() => ship = BuildShip(pair, map.MapId, new Vector2(500f, 500f)));
            var sessions = await server.AddDummySessions(Players);
            await server.WaitPost(() =>
            {
                // Along the first half of its south side, which comes down on them as it turns.
                for (var i = 0; i < Players; i++)
                {
                    var uid = em.Spawn("MobHuman", new MapCoordinates(501.2f + i * 0.71f, 497f, map.MapId));
                    server.PlayerMan.SetAttachedEntity(sessions[i], uid);
                    bodies.Add(uid);
                }

                var body = em.GetComponent<PhysicsComponent>(ship);
                physics.SetAngularDamping(ship, body, 0f);
                physics.SetAngularVelocity(ship, 2f, body: body);
            });

            // How many are ever inside: a ship can pass right over one.
            var inside = new HashSet<EntityUid>();
            for (var i = 0; i < 20; i++)
            {
                await server.WaitRunTicks(1);
                await server.WaitPost(() =>
                {
                    foreach (var uid in bodies)
                    {
                        var local = Vector2.Transform(xforms.GetWorldPosition(uid), xforms.GetInvWorldMatrix(ship));
                        if (local.X is > 0.1f and < Width - 0.1f && local.Y is > 0.1f and < Depth - 0.1f)
                            inside.Add(uid);
                    }
                });
            }

            if (sweep)
                Assert.That(inside, Is.Empty, "A turning ship passed over players.");
            else
                Assert.That(inside, Is.Not.Empty, "Without the sweep the ship should pass over players; the test no longer reproduces it.");

            await server.WaitPost(() =>
            {
                foreach (var uid in bodies)
                    em.DeleteEntity(uid);
            });
            await server.RemoveAllDummySessions();
        }
        finally
        {
            TearDown(pair);
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>A planet's surface has walls and no body of its own; a player flung at one stops, with no error logged.</summary>
    [Test]
    public async Task PlayerStopsAtAWallOnAPlanet()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var mob = EntityUid.Invalid;

        try
        {
            SetUp(pair, ThrowSweepCVars.SweepSpeed.DefaultValue);
            var session = (await server.AddDummySessions(1))[0];
            await server.WaitPost(() =>
            {
                var surface = em.EnsureComponent<MapGridComponent>(map.MapUid);
                for (var x = 100; x < 120; x++)
                    server.System<SharedMapSystem>().SetTile(map.MapUid, surface, new Vector2i(x, 100), map.Tile.Tile);

                em.SpawnAttachedTo("WallReinforced", new EntityCoordinates(map.MapUid, 110.5f, 100.5f));
                em.SpawnAttachedTo("WallReinforced", new EntityCoordinates(map.MapUid, 111.5f, 100.5f));
                mob = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(map.MapUid, 102.5f, 100.5f));
                server.PlayerMan.SetAttachedEntity(session, mob);
                Assert.That(em.HasComponent<PhysicsComponent>(map.MapUid), Is.False, "The surface has a body, so the test proves nothing.");
                server.System<SharedPhysicsSystem>().SetLinearVelocity(mob, new Vector2(60f, 0f));
            });
            await pair.RunSeconds(1);

            await server.WaitAssertion(() =>
                Assert.That(em.GetComponent<TransformComponent>(mob).LocalPosition.X, Is.InRange(105f, 110f), "The player didn't stop at the wall."));

            await server.WaitPost(() => em.DeleteEntity(mob));
            await server.RemoveAllDummySessions();
        }
        finally
        {
            TearDown(pair);
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>However many points two ships touch at, a crash throws nobody aboard faster than the cap.</summary>
    [Test]
    public async Task CrashThrowsCrewNoFasterThanTheCap()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var physics = server.System<SharedPhysicsSystem>();
        var crew = new List<EntityUid>();
        var ship = EntityUid.Invalid;
        var fastest = 0f;

        try
        {
            SetUp(pair, ThrowSweepCVars.SweepSpeed.DefaultValue);
            await server.WaitPost(() =>
            {
                ship = BuildShip(pair, map.MapId, new Vector2(500f, 500f));
                var other = BuildShip(pair, map.MapId, new Vector2(500f, 530f));
                server.System<SharedTransformSystem>().SetWorldRotation(other, Angle.FromDegrees(10));
                for (var i = 0; i < 6; i++)
                    crew.Add(em.SpawnAttachedTo("MobHuman", new EntityCoordinates(ship, 4.5f + i * 4f, 4.5f)));

                physics.SetLinearVelocity(ship, new Vector2(0f, 60f));
            });

            for (var i = 0; i < 60; i++)
            {
                await server.WaitRunTicks(1);
                await server.WaitPost(() =>
                {
                    // Off the ship, a body has the ship's own speed, and may come back aboard with it.
                    crew.RemoveAll(uid => em.GetComponent<TransformComponent>(uid).GridUid != ship);
                    foreach (var uid in crew)
                    {
                        fastest = MathF.Max(fastest, em.GetComponent<PhysicsComponent>(uid).LinearVelocity.Length());
                    }
                });
            }

            Assert.That(fastest, Is.GreaterThan(2f), "The crash threw nobody, so the test proves nothing.");
            // Left to add up, this crash's throws reach over twice the cap.
            Assert.That(fastest, Is.LessThan(ThrowSweepCVars.ImpactThrowMax.DefaultValue * 1.4f), "A crash threw its crew well past the cap.");
        }
        finally
        {
            TearDown(pair);
        }

        await pair.CleanReturnAsync();
    }

    /// <summary>A player stepping through a same-map gateway with a wall in the way arrives at the destination instead of being snapped back.</summary>
    [Test]
    public async Task SameMapGatewayTeleportIsNotSweptBack()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var xforms = server.System<SharedTransformSystem>();
        var physics = server.System<SharedPhysicsSystem>();
        var linked = server.System<LinkedEntitySystem>();
        var mob = EntityUid.Invalid;
        var originGrid = EntityUid.Invalid;
        var destGrid = EntityUid.Invalid;
        var originGate = EntityUid.Invalid;
        var destGate = EntityUid.Invalid;

        try
        {
            SetUp(pair, ThrowSweepCVars.SweepSpeed.DefaultValue);
            var session = (await server.AddDummySessions(1))[0];
            await server.WaitPost(() =>
            {
                originGrid = BuildShip(pair, map.MapId, new Vector2(100f, 100f));
                destGrid = BuildShip(pair, map.MapId, new Vector2(500f, 100f));

                originGate = em.SpawnAttachedTo("GatewayNode", new EntityCoordinates(originGrid, 5.5f, 4.5f));
                destGate = em.SpawnAttachedTo("GatewayCentral", new EntityCoordinates(destGrid, 5.5f, 4.5f));

                linked.OneWayLink(originGate, destGate);
                var originPortal = em.EnsureComponent<PortalComponent>(originGate);
                var destPortal = em.EnsureComponent<PortalComponent>(destGate);
                originPortal.CanTeleportToOtherMaps = true;
                destPortal.CanTeleportToOtherMaps = true;
                originPortal.RandomTeleport = false;
                destPortal.RandomTeleport = false;

                // Start just west of the origin gateway and walk into it; the east hull wall lies along the line to destGrid.
                mob = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(originGrid, 4.5f, 4.5f));
                server.PlayerMan.SetAttachedEntity(session, mob);
                physics.SetLinearVelocity(mob, new Vector2(4f, 0f));
            });

            await pair.RunSeconds(1);

            await server.WaitAssertion(() =>
            {
                var xform = em.GetComponent<TransformComponent>(mob);
                Assert.That(xform.GridUid, Is.EqualTo(destGrid), "Player was snapped back instead of arriving at the destination gateway.");
            });

            // Deleting a one-way destination cleanly unlinks the source gateway and clears any PortalTimeoutComponent pointing at it.
            await server.WaitPost(() =>
            {
                var timeout = em.EnsureComponent<PortalTimeoutComponent>(mob);
                timeout.EnteredPortal = destGate;
                em.DeleteEntity(destGate);
            });

            await server.WaitAssertion(() =>
            {
                Assert.That(linked.GetLink(originGate, out _), Is.False, "Source gateway kept a dangling link to the deleted destination.");
                Assert.That(em.GetComponent<PortalTimeoutComponent>(mob).EnteredPortal, Is.Null, "PortalTimeoutComponent kept a dangling EnteredPortal reference.");
            });

            await server.WaitPost(() => em.DeleteEntity(mob));
            await server.RemoveAllDummySessions();
        }
        finally
        {
            TearDown(pair);
        }

        await pair.CleanReturnAsync();
    }

    private static void SetUp(TestPair pair, float sweepSpeed)
    {
        pair.Server.CfgMan.SetCVar(CVars.TargetMinimumTickrate, 30);
        pair.Server.CfgMan.SetCVar(ThrowSweepCVars.SweepSpeed, sweepSpeed);
    }

    private static void TearDown(TestPair pair)
    {
        pair.Server.CfgMan.SetCVar(CVars.TargetMinimumTickrate, CVars.TargetMinimumTickrate.DefaultValue);
        pair.Server.CfgMan.SetCVar(ThrowSweepCVars.SweepSpeed, ThrowSweepCVars.SweepSpeed.DefaultValue);
    }

    /// <summary>A walled block of floor, free to move, with a hull two walls thick on its south side.</summary>
    private static EntityUid BuildShip(TestPair pair, MapId map, Vector2 position)
    {
        var server = pair.Server;
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var plating = server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId;
        var grid = maps.CreateGridEntity(map);
        server.System<SharedTransformSystem>().SetWorldPosition(grid, position);
        var tiles = new List<(Vector2i, Tile)>();
        for (var x = 0; x < Width; x++)
        {
            for (var y = 0; y < Depth; y++)
                tiles.Add((new Vector2i(x, y), new Tile(plating)));
        }

        maps.SetTiles(grid, grid.Comp, tiles);
        foreach (var (index, _) in tiles)
        {
            if (index.Y < 2 || index.Y == Depth - 1 || index.X is 0 or Width - 1)
                em.SpawnAttachedTo("WallReinforced", new EntityCoordinates(grid, index.X + 0.5f, index.Y + 0.5f));
        }

        em.EnsureComponent<ShuttleComponent>(grid);
        var physics = server.System<SharedPhysicsSystem>();
        var body = em.GetComponent<PhysicsComponent>(grid);
        physics.SetBodyType(grid, BodyType.Dynamic, body: body);
        physics.SetLinearDamping(grid, body, 0f);
        return grid;
    }
}
