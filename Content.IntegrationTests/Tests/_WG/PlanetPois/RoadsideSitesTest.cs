#nullable enable
using System.Linq;
using Content.Shared._WG.Traders;
using Content.Shared.Light.Components;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.PlanetPois;

/// <summary>
/// The mechanic's garage, the roadside inn and the gas station each load as one roofed grid with its trader, behind a
/// counter where they have one. Which worlds place them, and how often, is up to the tables.
/// </summary>
[TestFixture]
public sealed class RoadsideSitesTest
{
    private static readonly (string Path, string Trader, bool Counter)[] Sites =
    {
        ("/Maps/_WG/PlanetPois/mechanic_shop.yml", "WGPoiMechanic", true),
        ("/Maps/_WG/PlanetPois/roadside_inn.yml", "WGPoiInnkeeper", true),
        ("/Maps/_WG/PlanetPois/verda_gas_station.yml", "WGPoiFuelTrader", false),
    };

    [Test]
    public async Task SitesLoadWholeWithTheirTraders()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            foreach (var (path, trader, counter) in Sites)
            {
                var maps = server.System<SharedMapSystem>();
                maps.CreateMap(out var mapId);
                Assert.That(server.System<MapLoaderSystem>().TryLoadGrid(mapId, new ResPath(path), out var grid), Is.True, path);

                var grids = 0;
                var query = entMan.EntityQueryEnumerator<MapGridComponent, TransformComponent>();
                while (query.MoveNext(out _, out _, out var xform))
                {
                    if (xform.MapID == mapId)
                        grids++;
                }

                Assert.That(grids, Is.EqualTo(1), $"{path} loaded in pieces.");
                Assert.That(entMan.HasComponent<RoofComponent>(grid!.Value.Owner), Is.True, $"{path} has no roof.");

                var traders = entMan.EntityQuery<TraderComponent, MetaDataComponent>()
                    .Where(found => found.Item2.EntityPrototype?.ID == trader
                                    && entMan.GetComponent<TransformComponent>(found.Item2.Owner).GridUid == grid.Value.Owner)
                    .ToList();
                Assert.That(traders, Has.Count.EqualTo(1), $"{path} should hold one {trader}.");
                if (counter)
                    Assert.That(traders[0].Item1.Table, Is.Not.Null, $"The {trader} in {path} has no counter to trade over.");
                maps.DeleteMap(mapId);
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HospitalLoadsWhole()
    {
        const string path = "/Maps/_WG/PlanetPois/planetary_hospital.yml";

        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var maps = server.System<SharedMapSystem>();
            maps.CreateMap(out var mapId);
            Assert.That(server.System<MapLoaderSystem>().TryLoadGrid(mapId, new ResPath(path), out var grid), Is.True);

            var grids = 0;
            var query = entMan.EntityQueryEnumerator<MapGridComponent, TransformComponent>();
            while (query.MoveNext(out _, out _, out var xform))
            {
                if (xform.MapID == mapId)
                    grids++;
            }

            Assert.That(grids, Is.EqualTo(1), "The hospital loaded in pieces.");
            Assert.That(entMan.HasComponent<RoofComponent>(grid!.Value.Owner), Is.True, "The hospital has no roof.");
            maps.DeleteMap(mapId);
        });

        await pair.CleanReturnAsync();
    }
}
