#nullable enable
using System.Collections.Generic;
using Content.Server.Disposal.Tube;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.LiveFixes;

/// <summary>Halcyon's mail looped for good: a spare straight pipe lay over the tube that lets parcels out of the ring.</summary>
[TestFixture]
public sealed class WGHalcyonDisposalsTest
{
    /// <summary>A parcel takes whichever of two tubes on a tile it finds first, so no two may face the same way.</summary>
    [TestCase("/Maps/_Mono/POI/tsfmchalcyon.yml")]
    [TestCase("/Maps/_Mono/POI/tsfmchalcyon_hw.yml")]
    public async Task NoTwoTubesOnATileFaceTheSameWay(string path)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var maps = entMan.System<SharedMapSystem>();

        await server.WaitAssertion(() =>
        {
            maps.CreateMap(out var mapId, runMapInit: false);
            Assert.That(entMan.System<MapLoaderSystem>().TryLoadGrid(mapId, new ResPath(path), out var loaded), Is.True);
            var grid = loaded!.Value;

            var faces = new HashSet<(Vector2i Tile, Direction Way)>();
            var stacked = new List<string>();
            var tubes = entMan.AllEntityQueryEnumerator<DisposalTubeComponent, TransformComponent>();
            while (tubes.MoveNext(out var uid, out _, out var xform))
            {
                if (xform.GridUid != grid.Owner || !xform.Anchored)
                    continue;

                var tile = maps.CoordinatesToTile(grid.Owner, grid.Comp, xform.Coordinates);
                var ev = new GetDisposalsConnectableDirectionsEvent();
                entMan.EventBus.RaiseLocalEvent(uid, ref ev);
                foreach (var way in ev.Connectable)
                {
                    if (!faces.Add((tile, way)))
                        stacked.Add($"{entMan.ToPrettyString(uid)} at {tile} facing {way}");
                }
            }

            Assert.That(faces, Is.Not.Empty, "No disposal tubes were found.");
            Assert.That(stacked, Is.Empty);
            maps.DeleteMap(mapId);
        });

        await pair.CleanReturnAsync();
    }
}
