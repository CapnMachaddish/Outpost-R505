using System.IO;
using System.Linq;
using Content.Server._WG.Performance;
using Robust.Shared.ContentPack;
using Robust.Shared.EntitySerialization;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Performance;

/// <summary>Checks a grid parsed off the main thread loads the same as one loaded straight from its file.</summary>
[TestFixture]
[TestOf(typeof(WGGridFileReader))]
public sealed class WGGridFileReaderTest
{
    private static readonly ResPath Hull = new("/SharedMaps/_WG/Shipyard/Shuttles/Mieyo/dredger.yml");

    [Test]
    public async Task ParsedLoadMatchesTryLoadGrid()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var loader = server.System<MapLoaderSystem>();
        var resources = server.ResolveDependency<IResourceManager>();
        var direct = await pair.CreateTestMap();
        var parsed = await pair.CreateTestMap();

        var data = await WGGridFileReader.ReadAsync(resources, Hull);
        Assert.That(data, Is.Not.Null, "The hull file should read as one document.");

        await server.WaitAssertion(() =>
        {
            Assert.That(loader.TryLoadGrid(direct.MapId, Hull, out var straight), Is.True);
            Assert.That(WGGridFileReader.TryLoad(loader, data!, Hull, parsed.MapId, out var fromData), Is.True);

            Assert.That(Count(fromData!.Value.Owner), Is.EqualTo(Count(straight!.Value.Owner)),
                "Both loads should put the same number of entities on the hull.");
            Assert.That(entMan.GetComponent<MapGridComponent>(fromData.Value.Owner).LocalAABB,
                Is.EqualTo(entMan.GetComponent<MapGridComponent>(straight.Value.Owner).LocalAABB));

            entMan.DeleteEntity(straight.Value.Owner);
            entMan.DeleteEntity(fromData.Value.Owner);
        });

        await pair.CleanReturnAsync();

        int Count(EntityUid grid)
        {
            var count = 0;
            var children = entMan.GetComponent<TransformComponent>(grid).ChildEnumerator;
            while (children.MoveNext(out _))
            {
                count++;
            }

            return count;
        }
    }

    /// <summary>The file of a whole map can be read as that of the one grid on it. A map with more on it is refused.</summary>
    [Test]
    public async Task AWholeMapReadsAsItsGrid()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var loader = server.System<MapLoaderSystem>();
        var maps = server.System<SharedMapSystem>();
        var resources = server.ResolveDependency<IResourceManager>();
        var one = new ResPath("/wg_whole_map_one_grid.yml");
        var two = new ResPath("/wg_whole_map_two_grids.yml");
        var target = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var map = maps.CreateMap(out var mapId, runMapInit: false);
            Grid(mapId);
            Assert.That(loader.TrySaveMap(mapId, one), Is.True);
            Grid(mapId);
            Assert.That(loader.TrySaveMap(mapId, two), Is.True);
            entMan.DeleteEntity(map);
        });

        var data = await WGGridFileReader.ReadAsync(resources, one, takeGrid: true);
        await server.WaitAssertion(() =>
        {
            Assert.That(WGGridFileReader.TryLoad(loader, data!, one, target.MapId, out var grid), Is.True, "It doesn't load as a grid.");
            var xform = entMan.GetComponent<TransformComponent>(grid!.Value.Owner);
            Assert.That(xform.MapUid, Is.EqualTo(target.MapUid));
            Assert.That(xform.ChildCount, Is.EqualTo(1), "What stood on the grid isn't on it.");
        });

        Assert.ThrowsAsync<InvalidDataException>(() => WGGridFileReader.ReadAsync(resources, two, takeGrid: true));
        await pair.CleanReturnAsync();
        return;

        void Grid(MapId map)
        {
            var grid = maps.CreateGridEntity(map);
            maps.SetTile(grid, Vector2i.Zero, new Tile(1));
            entMan.SpawnAttachedTo("WallSolid", maps.GridTileToLocal(grid, grid, Vector2i.Zero));
        }
    }

    [Test]
    public async Task MissingFileReadsAsNull()
    {
        await using var pair = await PoolManager.GetServerClient();
        var resources = pair.Server.ResolveDependency<IResourceManager>();

        Assert.That(await WGGridFileReader.ReadAsync(resources, new ResPath("/SharedMaps/_WG/none.yml")), Is.Null);

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A map file comes apart into its map and its one grid, each loading by itself; one with anything else on the map
    /// doesn't come apart.
    /// </summary>
    [Test]
    public async Task MapComesApartIntoMapAndGrid()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var loader = server.System<MapLoaderSystem>();
        var resources = server.ResolveDependency<IResourceManager>();
        var path = new ResPath("/wg_split_map.yml");
        var littered = new ResPath("/wg_split_map_littered.yml");
        var aboard = 0;

        await server.WaitAssertion(() =>
        {
            var map = maps.CreateMap(out var id, runMapInit: false);
            entMan.System<MetaDataSystem>().SetEntityName(map, "Split sector");
            Assert.That(loader.TryLoadGrid(id, Hull, out var grid, offset: new System.Numerics.Vector2(30f, 20f)), Is.True);
            aboard = entMan.GetComponent<TransformComponent>(grid!.Value.Owner).ChildCount;
            Assert.That(loader.TrySaveMap(id, path), Is.True);
            entMan.Spawn("Crowbar", new Robust.Shared.Map.MapCoordinates(500f, 500f, id));
            Assert.That(loader.TrySaveMap(id, littered), Is.True);
            entMan.DeleteEntity(map);
        });

        Assert.That(await WGGridFileReader.ReadMapAsync(resources, littered), Is.Null, "What lay on the map would be lost.");
        var files = await WGGridFileReader.ReadMapAsync(resources, path);
        Assert.That(files, Is.Not.Null, "A map with one grid didn't come apart.");

        await server.WaitAssertion(() =>
        {
            // Not initialised, as the grid counted above wasn't: spawners would add to it.
            var target = maps.CreateMap(out var targetId, runMapInit: false);
            var options = new MapLoadOptions { ExpectedCategory = FileCategory.Map };
            Assert.That(loader.TryLoadGeneric(files!.Value.Map, "map", out var sector, options), Is.True);
            Assert.That(sector!.Maps, Has.Count.EqualTo(1));
            Assert.That(sector.Grids, Is.Empty);
            var map = sector.Maps.Single().Owner;
            Assert.That(entMan.GetComponent<MetaDataComponent>(map).EntityName, Is.EqualTo("Split sector"));

            Assert.That(WGGridFileReader.TryLoad(loader, files.Value.Grid, path, targetId, out var grid), Is.True);
            var xform = entMan.GetComponent<TransformComponent>(grid!.Value.Owner);
            Assert.That(xform.ChildCount, Is.EqualTo(aboard));

            entMan.DeleteEntity(map);
            entMan.DeleteEntity(target);
        });

        await pair.CleanReturnAsync();
    }
}
