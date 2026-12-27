#nullable enable
using System.Collections.Generic;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.Caverns;
using Content.Server._CE.ZLevels.Core;
using Content.Shared._WG.LandingGuide;
using Content.Shared._WG.Planets;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
using static Content.IntegrationTests.Tests._WG.Planets.PlanetFixture;

namespace Content.IntegrationTests.Tests._WG.LandingGuide;

/// <summary>
/// #2020: a building's upper floor on an air layer between the hull and the ground reads as blocked in the landing
/// guide, and the server refuses to descend onto it; the ground under it alone read as clear.
/// </summary>
[TestFixture]
[TestOf(typeof(WGLandingSurveySystem))]
public sealed class LandingGuideUpperFloorTest
{
    private static readonly Vector2i Site = new(4000, 4000);

    [Test]
    public async Task AnUpperFloorUnderTheHullIsBlocked()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        await EnableFeature(pair);
        var layers = await BuildStandalone(pair);
        var ground = layers[0];
        var hull = await BuildHull(pair, await CavernFixture.MapIdOf(pair, layers[^1]));
        await MapInitHull(pair, hull);

        var survey = server.System<WGLandingSurveySystem>();
        var zLevels = server.System<CEZLevelsSystem>();

        await server.WaitAssertion(() =>
        {
            Assert.That(layers, Has.Count.GreaterThanOrEqualTo(5), "Precondition: the test planet has fewer than three air layers.");
            Assert.That(entMan.HasComponent<WGOrbitLayerComponent>(layers[3]), Is.False, "Precondition: the fourth layer is orbit.");

            Hover(pair, hull, layers[3], Site);
            Lay(pair, ground, Site + new Vector2i(-2, -2), Site + new Vector2i(17, 17));
            // A city level one layer under the hull, with a storey under one corner of it.
            var maps = server.System<SharedMapSystem>();
            var city = maps.CreateGridEntity(entMan.GetComponent<MapComponent>(layers[2]).MapId);
            city.Comp.CanSplit = false;
            // Tiles near the grid's own origin: thousands of metres out, its inertia rounds below zero.
            server.System<SharedTransformSystem>().SetLocalPosition(city.Owner, Site);
            var floor = new Tile(server.ResolveDependency<ITileDefinitionManager>()[FloorTile].TileId);
            for (var x = 2; x <= 4; x++)
            for (var y = 2; y <= 4; y++)
            {
                maps.SetTile(city.Owner, city.Comp, new Vector2i(x, y), floor);
            }

            var between = new List<EntityUid>();
            Assert.That(survey.TryGetLandingGround(hull, out var found, between), Is.True, "The guide is off on an air layer.");

            var groundGrid = entMan.GetComponent<MapGridComponent>(ground);
            var hullGrid = entMan.GetComponent<MapGridComponent>(hull);
            var set = new HashSet<EntityUid> { hull };

            Assert.Multiple(() =>
            {
                Assert.That(found, Is.EqualTo(ground), "The guide reads the wrong ground.");
                Assert.That(between, Does.Contain(layers[2]), "The layer with the storey is not listed between hull and ground.");
                Assert.That(between, Does.Not.Contain(layers[3]), "The hull's own layer is listed under it.");
                Assert.That(survey.FloorUnder((hull, hullGrid), layers[2]), Is.True, "The storey under the hull was missed.");
                Assert.That(survey.FloorUnder((hull, hullGrid), layers[1]), Is.False, "Empty air read as floor.");
                Assert.That(survey.Classify((ground, groundGrid), Site + new Vector2i(3, 3), between), Is.EqualTo(WGLandingTile.Blocked),
                    "Ground under the storey read as clear.");
                Assert.That(survey.Classify((ground, groundGrid), Site + new Vector2i(10, 10), between), Is.EqualTo(WGLandingTile.Clear),
                    "Ground with open air above it read as blocked.");
                Assert.That(zLevels.WgRefusesDescentOntoFloor(hull, set, layers[2]), Is.True, "Descending onto the storey was allowed.");
                Assert.That(zLevels.WgRefusesDescentOntoFloor(hull, set, layers[1]), Is.False, "Descending into open air was refused.");
                Assert.That(zLevels.WgRefusesDescentOntoFloor(hull, set, ground), Is.False, "Setting down on the ground was refused here.");
            });

            // A floor tile off the ground's tile grid: the guide reads it over a ground tile exactly when its obstacle box
            // reaches that whole tile, the overlap the server's FloorUnder takes against a hull tile (0.45 + 0.5).
            var tile = Site + new Vector2i(8, 8);
            foreach (var (shift, reaches) in new[] { (0f, true), (0.75f, true), (0.92f, true), (0.97f, false) })
            {
                var offset = maps.CreateGridEntity(entMan.GetComponent<MapComponent>(layers[2]).MapId);
                offset.Comp.CanSplit = false;
                server.System<SharedTransformSystem>().SetLocalPosition(offset.Owner, new System.Numerics.Vector2(tile.X + shift, tile.Y));
                maps.SetTile(offset.Owner, offset.Comp, Vector2i.Zero, floor);
                Assert.That(survey.FloorAbove((ground, groundGrid), tile, between), Is.EqualTo(reaches),
                    $"A floor {shift} of a tile off read {(reaches ? "clear" : "blocked")}.");
                entMan.DeleteEntity(offset.Owner);
            }
        });

        await Teardown(pair, layers);
        await pair.CleanReturnAsync();
    }

    private static void Hover(TestPair pair, EntityUid hull, EntityUid map, Vector2i at)
    {
        var transform = pair.Server.System<SharedTransformSystem>();
        pair.Server.System<SharedPhysicsSystem>().SetBodyType(hull, BodyType.Static);
        transform.SetCoordinates(hull, new EntityCoordinates(map, at));
        transform.SetWorldRotation(hull, Angle.Zero);
    }

    private static void Lay(TestPair pair, EntityUid layer, Vector2i from, Vector2i to)
    {
        var grid = pair.Server.EntMan.GetComponent<MapGridComponent>(layer);
        var floor = new Tile(pair.Server.ResolveDependency<ITileDefinitionManager>()[FloorTile].TileId);
        var tiles = new List<(Vector2i GridIndices, Tile Tile)>();
        for (var x = from.X; x <= to.X; x++)
        for (var y = from.Y; y <= to.Y; y++)
        {
            tiles.Add((new Vector2i(x, y), floor));
        }

        pair.Server.System<SharedMapSystem>().SetTiles(layer, grid, tiles);
    }
}
