#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.PlanetCities;
using Content.Server._WG.PlanetCities.Plots;
using Content.Shared._WG.MappingTools;
using Robust.Shared.ContentPack;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.PlanetCities;

/// <summary>The buildings a city is made of, and where they are put.</summary>
[TestFixture]
public sealed class CityPlotTest
{
    private const int Half = 104;

    /// <summary>A plot is read by hand, so it has to be what the map loader makes of the same file.</summary>
    [Test]
    public async Task PlotsAreReadAsTheLoaderDoes()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var plots = await server.System<WGCityPlotSystem>().Ground();
        var paths = WGCityPlotSystem.Roots.SelectMany(root => server.ResolveDependency<IResourceManager>().ContentFindFiles(root)).ToDictionary(path => path.FilenameWithoutExtension);
        Assert.That(plots, Has.Count.GreaterThanOrEqualTo(28));
        await server.WaitAssertion(() =>
        {
            var maps = server.System<SharedMapSystem>();
            var tileDefs = server.ResolveDependency<ITileDefinitionManager>();
            Assert.Multiple(() =>
            {
                foreach (var plot in plots)
                {
                    var map = maps.CreateMap(out var mapId, runMapInit: false);
                    Assert.That(server.System<MapLoaderSystem>().TryLoadGrid(mapId, paths[plot.Name], out var grid), Is.True);
                    var tiles = maps.GetAllTiles(grid!.Value, grid.Value.Comp).ToDictionary(tile => tile.GridIndices, tile => tile.Tile);
                    Assert.That(tiles, Has.Count.EqualTo(plot.Size.X * plot.Size.Y), plot.Name);
                    Assert.That(plot.Floor.ToDictionary(tile => tile.At, tile => new Tile(tileDefs[tile.Id].TileId, tile.Flags, tile.Variant, tile.RotationMirroring)),
                        Is.EquivalentTo(tiles), plot.Name);

                    var there = new List<(string?, Vector2i, int)>();
                    var children = entMan.GetComponent<TransformComponent>(grid.Value).ChildEnumerator;
                    while (children.MoveNext(out var child))
                    {
                        var xform = entMan.GetComponent<TransformComponent>(child);
                        var id = entMan.GetComponent<MetaDataComponent>(child).EntityPrototype?.ID;
                        if (id?.StartsWith("WGCity") != true)
                            there.Add((id, xform.LocalPosition.Floored(), Degrees(xform.LocalRotation)));
                    }

                    Assert.That(plot.Things.Select(thing => ((string?) thing.Id, thing.At.Floored(), Degrees(thing.Turn))), Is.EquivalentTo(there), plot.Name);
                    entMan.DeleteEntity(map);
                }
            });
        });
        await pair.CleanReturnAsync();
    }

    private static int Degrees(Angle angle) => (int) Math.Round(angle.Reduced().Degrees + 360) % 360;

    [Test]
    public async Task ATurnedPlotIsTheSameBuilding()
    {
        await using var pair = await PoolManager.GetServerClient();
        var plots = await pair.Server.System<WGCityPlotSystem>().Ground();
        Assert.That(plots.Any(plot => plot.Floor.Any(tile => tile.Turns)), Is.True, "some paving has a direction");
        Assert.Multiple(() =>
        {
            foreach (var plot in plots)
            {
                for (var quarters = 1; quarters < 4; quarters++)
                {
                    var turned = plot.Turned(quarters);
                    bool Inside(Vector2i tile) => tile.X >= 0 && tile.Y >= 0 && tile.X < turned.Size.X && tile.Y < turned.Size.Y;
                    Assert.That(turned.Floor.Select(tile => tile.At).Distinct().Count(), Is.EqualTo(plot.Floor.Count), plot.Name);
                    Assert.That(turned.Floor, Has.All.Matches<WGCityPlotTile>(tile => Inside(tile.At)), plot.Name);
                    Assert.That(turned.Roofed, Has.Count.EqualTo(plot.Roofed.Count), plot.Name);

                    // The door stays on the edge, and the next step is off the plot.
                    Assert.That(turned.FrontDoors, Is.Not.Empty.And.All.Matches<Vector2i>(door => Inside(door) && !Inside(door + turned.Front)), plot.Name);
                }

                // A tile whose picture has a direction looks the other way after half a turn, and others stay as they are.
                foreach (var (tile, other) in plot.Floor.Zip(plot.Turned(2).Floor))
                {
                    Assert.That(other.RotationMirroring, Is.EqualTo(tile.Turns ? MappingToolsMath.RotateTileState(tile.RotationMirroring, 2) : tile.RotationMirroring), plot.Name);
                    Assert.That(other.RotationMirroring != tile.RotationMirroring, Is.EqualTo(tile.Turns), plot.Name);
                }

                var back = plot.Turned(1).Turned(3);
                Assert.That(back.Floor, Is.EquivalentTo(plot.Floor), plot.Name);
                Assert.That(back.Things.Select(thing => (thing.Id, thing.At.Floored())), Is.EquivalentTo(plot.Things.Select(thing => (thing.Id, thing.At.Floored()))), plot.Name);
            }
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>For many numbers: most lots have a building, it stays on its lot, and one can walk up to its door.</summary>
    [Test]
    public async Task EveryBuildingCanBeEntered([Values("WGHubDenseCity", "WGHubEmptyCity")] string id)
    {
        await using var pair = await PoolManager.GetServerClient();
        var form = pair.Server.ProtoMan.Index<WGHubFormPrototype>(id);
        var plots = await pair.Server.System<WGCityPlotSystem>().Ground();
        Assert.Multiple(() =>
        {
            for (var seed = 1; seed <= 40; seed++)
            {
                var plan = WGHubPlanner.Plan(WGHubPlanner.PlanCentre(seed % 7, Half), form, WGHubFolk.Residents, seed);
                var buildings = WGHubBuilder.Build(plan, plots, seed);
                var lamps = WGHubBuilder.Lamps(plan, buildings, 14);
                var wanted = plan.Lots.Count(lot => WGHubBuilder.HasBuilding(lot.Use));
                Assert.That(buildings, Has.Count.GreaterThanOrEqualTo(wanted * 0.8f), $"number {seed}: {buildings.Count} of {wanted} lots are built on");
                Assert.That(buildings.Select(one => one.Plot.Name).Distinct().Count(), Is.GreaterThanOrEqualTo(12), $"number {seed}");

                var walk = WGHubPlanner.Walk(plan);
                walk.ExceptWith(lamps);
                foreach (var one in buildings)
                {
                    Assert.That(plan.Lots, Has.Some.Matches<WGHubLot>(lot => lot.Use == one.Use && lot.Area.Union(one.Area).Equals(lot.Area)), $"number {seed}: {one.Plot.Name} stands over the edge of its lot");
                    Assert.That(one.Plot.FrontDoors, Has.Some.Matches<Vector2i>(door => walk.Contains(one.Origin + door + one.Plot.Front)), $"number {seed}: no way to the door of {one.Plot.Name}");
                }

                Assert.That(lamps, Has.Count.GreaterThan(20), $"number {seed}");
                var paths = WGHubBuilder.Paths(plan, buildings);
                Assert.That(paths, Is.Not.Empty, $"number {seed}");
                Assert.That(paths.Any(path => buildings.Exists(one => one.Area.Contains(path) && one.Plot.Floor.Exists(tile => one.Origin + tile.At == path))), Is.False, $"number {seed}: a path runs through a building");
                Assert.That(paths.Any(path => plan[path.X, path.Y] == WGHubTile.Street), Is.False, $"number {seed}: a path runs on along the street");
                Assert.That(lamps, Has.All.Matches<Vector2i>(lamp => plan[lamp.X, lamp.Y] == WGHubTile.Street));
            }
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TheSameNumberGivesTheSameBuildings()
    {
        await using var pair = await PoolManager.GetServerClient();
        var form = pair.Server.ProtoMan.Index<WGHubFormPrototype>("WGHubDenseCity");
        var plots = await pair.Server.System<WGCityPlotSystem>().Ground();
        var made = Enumerable.Range(0, 2).Select(_ => WGHubBuilder.Build(WGHubPlanner.Plan(WGHubPlanner.PlanCentre(3, Half), form, WGHubFolk.Few, 99), plots, 99)
            .Select(one => (one.Plot.Name, one.Plot.Turns, one.Origin)).ToList()).ToList();
        Assert.That(made[0], Is.EqualTo(made[1]).And.Not.Empty);
        await pair.CleanReturnAsync();
    }
}
