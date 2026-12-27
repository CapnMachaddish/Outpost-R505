#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._WG.CodaSites;
using Content.Server.Shuttles.Components;
using Content.Server.Temperature.Components;
using Content.Shared._WG.CodaSites;
using Content.Shared.Mobs.Systems;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.CodaSites;

/// <summary>
/// The sites are fit to visit: the Lighthouse's docks face open space, nobody who keeps a round out there is killed by
/// the cold or the vacuum they keep it in, and the Hospice has no gang in it.
/// </summary>
[TestFixture]
[TestOf(typeof(WGCodaSiteSystem))]
public sealed class CodaSiteCareTest
{
    [Test]
    public async Task LighthouseDocksFaceOut()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var maps = server.System<SharedMapSystem>();
            Assert.That(server.System<MapLoaderSystem>().TryLoadGrid(map.MapId, new ResPath("/Maps/_WG/CodaSites/lighthouse.yml"),
                out var loaded, offset: new Vector2(200f, 0f)), Is.True);
            var grid = loaded!.Value.Owner;
            var gridComp = loaded.Value.Comp;
            server.System<WGCodaSiteSystem>().PrepareLighthouse(grid);

            var docks = 0;
            var query = entMan.EntityQueryEnumerator<DockingComponent, TransformComponent>();
            while (query.MoveNext(out _, out _, out var xform))
            {
                if (xform.GridUid != grid)
                    continue;

                docks++;
                var tile = maps.CoordinatesToTile(grid, gridComp, xform.Coordinates);
                // A dock faces the way its south side points.
                var faces = xform.LocalRotation.RotateVec(new Vector2(0f, -1f));
                var beyond = tile + new Vector2i((int) MathF.Round(faces.X), (int) MathF.Round(faces.Y));
                Assert.That(maps.GetTileRef(grid, gridComp, beyond).Tile.IsEmpty, Is.True,
                    $"the dock at {tile} faces into the Lighthouse, not out of it.");
            }

            Assert.That(docks, Is.GreaterThanOrEqualTo(2), "the Lighthouse has no docks.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ResidentsOutliveColdAndVacuum()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var players = server.ResolveDependency<Robust.Server.Player.IPlayerManager>();
        var residents = new List<EntityUid>();

        // The test grid has no air at all, and a player stands by so nobody is left dormant.
        await server.WaitAssertion(() =>
        {
            var watcher = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
            players.SetAttachedEntity(players.Sessions.Single(), watcher, force: true);
            foreach (var id in new[] { "WGLighthouseKeeper", "WGLastAnchorTender", "WGGravedigger", "WGOrchardGardener",
                         "WGWaitingClerk", "WGTowerOperator", "WGHospiceAttendantSister", "WGEchoFigureClerk" })
            {
                residents.Add(entMan.SpawnAttachedTo(id, map.GridCoords));
            }
        });

        await pair.RunSeconds(90f);
        await server.WaitAssertion(() =>
        {
            var mobState = server.System<MobStateSystem>();
            foreach (var uid in residents)
            {
                Assert.That(entMan.Deleted(uid), Is.False);
                Assert.That(mobState.IsAlive(uid), Is.True, $"{entMan.ToPrettyString(uid)} didn't outlive the vacuum.");
                Assert.That(entMan.HasComponent<TemperatureComponent>(uid), Is.False, $"{entMan.ToPrettyString(uid)} can still freeze.");
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HospiceHoldsNoGang()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid hospice = default;

        await server.WaitAssertion(() =>
        {
            entMan.System<Content.Server._WG.Lattice.WGLatticeSystem>().Setup(map.MapUid);
            var site = server.ResolveDependency<IPrototypeManager>().Index<WGCodaSitePrototype>("WGCodaSiteHospice");
            Assert.That(server.System<WGCodaSiteSystem>().TryPlace(map.MapUid, site, out hospice), Is.True, "the Hospice wasn't placed.");
        });

        await pair.RunSeconds(5f);
        await server.WaitAssertion(() =>
        {
            var gang = entMan.EntityQuery<MetaDataComponent, TransformComponent>()
                .Where(e => e.Item2.GridUid == hospice && e.Item1.EntityPrototype?.ID is { } id
                            && (id.StartsWith("MobPunk") || id.StartsWith("SpawnMobPunk")))
                .Select(e => e.Item1.EntityPrototype!.ID)
                .ToList();
            Assert.That(gang, Is.Empty, $"the Hospice has a gang in it: {string.Join(", ", gang.Distinct())}");
        });

        await pair.CleanReturnAsync();
    }
}
