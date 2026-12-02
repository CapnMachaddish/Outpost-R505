using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._CE.ZLevels.Core;
using Content.Server._WG.Planets;
using Content.Server._WG.Planets.Bounds;
using Content.Shared._CE.ZLevels.Core.Components;
using Content.Shared._WG.Planets;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using static Content.IntegrationTests.Tests._WG.Planets.PlanetFixture;

namespace Content.IntegrationTests.Tests._WG.Planets;

/// <summary>A hull climbing into orbit under a grid parked there arrives beside it instead of exploding into it.</summary>
[TestFixture]
public sealed class OrbitClimbArrivalTest
{
    [Test]
    public async Task ClimbUnderAParkedGridArrivesClear()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        await EnableFeature(pair);
        var layers = await BuildStandalone(pair);
        var orbitMap = em.GetComponent<MapComponent>(layers[^1]).MapId;
        var hull = await BuildHull(pair, orbitMap);
        await MapInitHull(pair, hull);

        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<WGOrbitEntrySystem>().TryDropFromOrbit(hull, out var reason), Is.True, reason);
        });

        // Parked where the hull left, so a climb that keeps its x and y lands inside it.
        var parked = await BuildDebris(pair, orbitMap, size: 5, offset: new Vector2(5f, 5f));
        var maps = server.System<SharedMapSystem>();
        var hullTiles = 0;
        var parkedTiles = 0;

        await server.WaitAssertion(() =>
        {
            hullTiles = maps.GetAllTiles(hull, em.GetComponent<MapGridComponent>(hull)).Count();
            parkedTiles = maps.GetAllTiles(parked, em.GetComponent<MapGridComponent>(parked)).Count();

            var levels = server.System<CEZLevelsSystem>();
            levels.SetZPosition(hull, 0.9f);
            Assert.That(levels.TryExitTransit((hull, em.GetComponent<MapGridComponent>(hull))), Is.True,
                "The hull would not climb into orbit.");
        });

        await server.WaitRunTicks(30);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.EntityExists(hull) && em.EntityExists(parked), Is.True, "A grid was destroyed on arrival.");
            Assert.That(em.GetComponent<TransformComponent>(hull).MapUid, Is.EqualTo(layers[^1]), "The hull did not reach orbit.");

            var transform = server.System<SharedTransformSystem>();
            var hullBox = transform.GetWorldMatrix(hull).TransformBox(em.GetComponent<MapGridComponent>(hull).LocalAABB);
            var parkedBox = transform.GetWorldMatrix(parked).TransformBox(em.GetComponent<MapGridComponent>(parked).LocalAABB);
            Assert.That(hullBox.Intersects(parkedBox), Is.False, "The hull arrived overlapping the parked grid.");

            Assert.That(maps.GetAllTiles(hull, em.GetComponent<MapGridComponent>(hull)).Count(), Is.EqualTo(hullTiles),
                "The arriving hull lost tiles.");
            Assert.That(maps.GetAllTiles(parked, em.GetComponent<MapGridComponent>(parked)).Count(), Is.EqualTo(parkedTiles),
                "The parked grid lost tiles.");
        });

        await Teardown(pair, layers);
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A two-layer convoy climbing with orbit blocked moves by one offset that clears both layers, never one that clears
    /// orbit but drops the lower layer into a grid parked on the air layer.
    /// </summary>
    [Test]
    public async Task TwoLayerClimbTakesAnOffsetClearOnEveryLayer()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        await EnableFeature(pair);
        var layers = await BuildStandalone(pair);

        await server.WaitAssertion(() =>
        {
            Assert.That(layers, Has.Count.GreaterThanOrEqualTo(3), "Precondition: the stack needs an air layer under orbit.");

            var maps = server.System<SharedMapSystem>();
            var transform = server.System<SharedTransformSystem>();
            var levels = server.System<CEZLevelsSystem>();
            var tileDefs = server.ResolveDependency<ITileDefinitionManager>();
            var floor = new Tile(tileDefs[FloorTile].TileId);
            var air = layers[^2];
            var orbit = layers[^1];

            EntityUid Square(MapId map, Vector2 at)
            {
                var grid = maps.CreateGridEntity(map);
                transform.SetLocalPosition(grid.Owner, at);
                for (var x = 0; x < 5; x++)
                for (var y = 0; y < 5; y++)
                {
                    maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), floor);
                }

                return grid.Owner;
            }

            // Two stacked transit layers: the lower arrives on the air layer, the upper in orbit.
            var lowerTransit = maps.CreateMap(out var lowerTransitId);
            var upperTransit = maps.CreateMap(out var upperTransitId);
            var lowerComp = em.AddComponent<CEZTransitMapComponent>(lowerTransit);
            lowerComp.LowerMap = layers[^3];
            lowerComp.UpperMap = air;
            lowerComp.TransitAbove = upperTransit;
            var upperComp = em.AddComponent<CEZTransitMapComponent>(upperTransit);
            upperComp.LowerMap = air;
            upperComp.UpperMap = orbit;
            upperComp.TransitBelow = lowerTransit;

            var lowerHull = Square(lowerTransitId, Vector2.Zero);
            var upperHull = Square(upperTransitId, Vector2.Zero);
            upperComp.PrimaryGrid = upperHull;
            lowerComp.PrimaryGrid = lowerHull;

            // Orbit is blocked where the convoy is, and the air layer where the first candidate offset would put it: one
            // step from the convoy toward the planet's centre.
            var bounds = Box2.FromDimensions(Vector2.Zero, new Vector2(5f, 5f)).Enlarged(CEZLevelsSystem.WGOrbitArrivalMargin);
            var step = MathF.Max(bounds.Width, bounds.Height);
            var start = Angle.Zero;
            if (server.System<WGPlanetBoundsSystem>().TryGetBounds(orbit, out var centre, out _) && (centre - bounds.Center).LengthSquared() > 0.01f)
                start = (centre - bounds.Center).ToWorldAngle();
            var firstCandidate = start.ToWorldVec() * step;
            var orbitBlock = Square(em.GetComponent<MapComponent>(orbit).MapId, Vector2.Zero);
            var airBlock = Square(em.GetComponent<MapComponent>(air).MapId, firstCandidate);

            var lowerStart = transform.GetWorldPosition(lowerHull);
            var upperStart = transform.GetWorldPosition(upperHull);

            em.EnsureComponent<CEZPhysicsComponent>(upperHull).LocalPosition = 0.9f;
            Assert.That(levels.TryExitTransit((upperHull, em.GetComponent<MapGridComponent>(upperHull))), Is.True,
                "The convoy would not climb.");

            Assert.That(em.GetComponent<TransformComponent>(upperHull).MapUid, Is.EqualTo(orbit));
            Assert.That(em.GetComponent<TransformComponent>(lowerHull).MapUid, Is.EqualTo(air));

            var upperShift = transform.GetWorldPosition(upperHull) - upperStart;
            var lowerShift = transform.GetWorldPosition(lowerHull) - lowerStart;
            Assert.That(upperShift.Length(), Is.GreaterThan(0f), "The blocked climb was not moved.");
            Assert.That(Vector2.Distance(upperShift, lowerShift), Is.LessThan(0.01f), "The convoy's layers came apart.");

            Box2 World(EntityUid grid) => transform.GetWorldMatrix(grid).TransformBox(em.GetComponent<MapGridComponent>(grid).LocalAABB);
            Assert.That(World(upperHull).Intersects(World(orbitBlock)), Is.False, "The upper layer arrived in the parked orbit grid.");
            Assert.That(World(lowerHull).Intersects(World(airBlock)), Is.False, "The lower layer arrived in the parked air-layer grid.");
        });

        await Teardown(pair, layers);
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// When no offset clears every layer, the orbit-only fallback is refused where it would land the lower layer on a grid
    /// that staying put would have spared.
    /// </summary>
    [Test]
    public async Task FallbackNeverCrushesAGridStayingPutWouldSpare()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        await EnableFeature(pair);
        var layers = await BuildStandalone(pair);

        await server.WaitAssertion(() =>
        {
            Assert.That(layers, Has.Count.GreaterThanOrEqualTo(3), "Precondition: the stack needs an air layer under orbit.");

            var maps = server.System<SharedMapSystem>();
            var transform = server.System<SharedTransformSystem>();
            var levels = server.System<CEZLevelsSystem>();
            var tileDefs = server.ResolveDependency<ITileDefinitionManager>();
            var floor = new Tile(tileDefs[FloorTile].TileId);
            var air = layers[^2];
            var orbit = layers[^1];

            EntityUid Square(MapId map, Vector2 at, int size)
            {
                var grid = maps.CreateGridEntity(map);
                transform.SetLocalPosition(grid.Owner, at);
                var tiles = new List<(Vector2i, Tile)>(size * size);
                for (var x = 0; x < size; x++)
                for (var y = 0; y < size; y++)
                {
                    tiles.Add((new Vector2i(x, y), floor));
                }

                maps.SetTiles(grid.Owner, grid.Comp, tiles);
                return grid.Owner;
            }

            // Small circles, so only the first ring of candidates stays inside them.
            foreach (var layer in new[] { air, orbit })
            {
                var circle = em.EnsureComponent<WGPlanetBoundsComponent>(layer);
                circle.Centre = Vector2.Zero;
                circle.Radius = 40f;
            }

            var lowerTransit = maps.CreateMap(out var lowerTransitId);
            var upperTransit = maps.CreateMap(out var upperTransitId);
            var lowerComp = em.AddComponent<CEZTransitMapComponent>(lowerTransit);
            lowerComp.LowerMap = layers[^3];
            lowerComp.UpperMap = air;
            lowerComp.TransitAbove = upperTransit;
            var upperComp = em.AddComponent<CEZTransitMapComponent>(upperTransit);
            upperComp.LowerMap = air;
            upperComp.UpperMap = orbit;
            upperComp.TransitBelow = lowerTransit;

            var lowerHull = Square(lowerTransitId, Vector2.Zero, 5);
            var upperHull = Square(upperTransitId, Vector2.Zero, 5);
            upperComp.PrimaryGrid = upperHull;
            lowerComp.PrimaryGrid = lowerHull;

            // Orbit is blocked in place. The air layer is covered everywhere by one grid the lower layer already sits in, so
            // no offset clears every layer. A second grid sits at the first candidate, the fallback the guard must refuse.
            var bounds = Box2.FromDimensions(Vector2.Zero, new Vector2(5f, 5f)).Enlarged(CEZLevelsSystem.WGOrbitArrivalMargin);
            var step = MathF.Max(bounds.Width, bounds.Height);
            var start = (Vector2.Zero - bounds.Center).ToWorldAngle();
            var firstCandidate = start.ToWorldVec() * step;

            var orbitBlock = Square(em.GetComponent<MapComponent>(orbit).MapId, Vector2.Zero, 5);
            var airFloor = Square(em.GetComponent<MapComponent>(air).MapId, new Vector2(-40f, -40f), 80);
            // It reaches to within the 8-tile margin of the lower hull at rest without touching it, so a padded in-place
            // check would wrongly count it as already hit and let the fallback land on it.
            var spared = Square(em.GetComponent<MapComponent>(air).MapId, new Vector2(-20f, -20f), 14);
            Assert.That(Box2.FromDimensions(new Vector2(-20f, -20f), new Vector2(14f, 14f))
                .Intersects(Box2.FromDimensions(firstCandidate, new Vector2(5f, 5f))), "Precondition: the spared grid covers the first candidate.");

            var lowerStart = transform.GetWorldPosition(lowerHull);
            var upperStart = transform.GetWorldPosition(upperHull);

            em.EnsureComponent<CEZPhysicsComponent>(upperHull).LocalPosition = 0.9f;
            Assert.That(levels.TryExitTransit((upperHull, em.GetComponent<MapGridComponent>(upperHull))), Is.True,
                "The convoy would not climb.");

            var upperShift = transform.GetWorldPosition(upperHull) - upperStart;
            var lowerShift = transform.GetWorldPosition(lowerHull) - lowerStart;
            Assert.That(upperShift.Length(), Is.GreaterThan(0f), "The orbit-only fallback was not taken at all.");
            Assert.That(Vector2.Distance(upperShift, lowerShift), Is.LessThan(0.01f), "The convoy's layers came apart.");

            Box2 World(EntityUid grid) => transform.GetWorldMatrix(grid).TransformBox(em.GetComponent<MapGridComponent>(grid).LocalAABB);
            Assert.That(World(upperHull).Intersects(World(orbitBlock)), Is.False, "The upper layer arrived in the parked orbit grid.");
            Assert.That(em.EntityExists(spared), Is.True, "The fallback destroyed a grid that staying put would have spared.");
            Assert.That(World(lowerHull).Intersects(World(spared)), Is.False,
                "The fallback landed the lower layer on a grid that staying put would have spared.");
            Assert.That(em.EntityExists(airFloor), Is.True);
        });

        await Teardown(pair, layers);
        await pair.CleanReturnAsync();
    }
}
