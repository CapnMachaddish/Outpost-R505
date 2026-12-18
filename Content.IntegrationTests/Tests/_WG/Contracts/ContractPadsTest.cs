#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._WG.Contracts;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Contracts;

/// <summary>Stations with faction boards have two pads on clear floor, one far enough from each board for an errand. Central is a whole map, not a grid.</summary>
[TestFixture]
[TestOf(typeof(WGContractSystem))]
public sealed class ContractPadsTest
{
    private static readonly string[] Stations =
    {
        "/Maps/_Mono/POI/hokkaido.yml",
        "/Maps/_Mono/POI/tsfmc_industry.yml",
        "/Maps/_WG/Asf/lantern.yml",
        "/Maps/_Mono/POI/tsfmchalcyon.yml",
        "/Maps/_Mono/POI/pdvhelios.yml",
        "/Maps/_Mono/POI/camelot.yml",
    };

    /// <summary>An errand's pad must be at least this far from the board it is taken at, as the errands themselves set.</summary>
    private const float ErrandDistance = 20f;

    [Test]
    public async Task SecondPadsStandOnClearFloor()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entities = server.EntMan;
        var loader = entities.System<MapLoaderSystem>();
        var maps = entities.System<SharedMapSystem>();
        var turfs = entities.System<TurfSystem>();

        await server.WaitAssertion(() =>
        {
            foreach (var path in Stations)
            {
                maps.CreateMap(out var mapId);
                Assert.That(loader.TryLoadGrid(mapId, new ResPath(path), out var grid), Is.True, $"{path} did not load.");
                var gridUid = grid!.Value.Owner;
                var gridComp = entities.GetComponent<MapGridComponent>(gridUid);

                var pads = new List<System.Numerics.Vector2>();
                var boards = new List<System.Numerics.Vector2>();
                var query = entities.AllEntityQueryEnumerator<TransformComponent>();
                while (query.MoveNext(out var uid, out var xform))
                {
                    if (xform.GridUid != gridUid)
                        continue;

                    var id = entities.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID;
                    if (id == "WGContractCargoPad")
                    {
                        pads.Add(xform.LocalPosition);
                        var tile = maps.TileIndicesFor(gridUid, gridComp, xform.Coordinates);
                        Assert.That(maps.TryGetTileRef(gridUid, gridComp, tile, out var tileRef) && !turfs.IsSpace(tileRef), Is.True,
                            $"A pad on {path} at {tile} is not on floor.");
                        Assert.That(turfs.IsTileBlocked(gridUid, tile, CollisionGroup.Impassable, gridComp), Is.False,
                            $"A pad on {path} at {tile} is blocked.");
                    }
                    else if (id != null && id.StartsWith("WGContractBoard"))
                        boards.Add(xform.LocalPosition);
                }

                Assert.That(pads, Has.Count.GreaterThanOrEqualTo(2), $"{path} has fewer than two pickup pads.");
                Assert.That(boards, Is.Not.Empty, $"{path} has no contract board.");
                foreach (var board in boards)
                {
                    Assert.That(pads.Any(pad => (pad - board).Length() >= ErrandDistance), Is.True,
                        $"No pad on {path} is far enough from its board at {board} for an errand.");
                }

                // The pair goes back to the pool: the station is not left loaded for the next test.
                maps.DeleteMap(mapId);
            }
        });

        await pair.CleanReturnAsync();
    }
}
