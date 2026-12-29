#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Shared._WG.Showers;
using Content.Shared.Doors.Components;
using Content.Shared.Fluids.Components;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Showers;

/// <summary>The medbay on Caelestinus Central has an open shower people can walk up to.</summary>
[TestFixture]
public sealed class MedbayShowerTest
{
    [Test]
    public async Task CaelestinusMedbayHasAnOpenShower()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        MapId mapId = default;
        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<MapLoaderSystem>().TryLoadMap(
                new ResPath("/Maps/_Mono/Outpost/caelestinus_central.yml"), out var loaded, out _), Is.True);
            mapId = loaded!.Value.Comp.MapId;
        });

        await server.WaitAssertion(() =>
        {
            var maps = server.System<SharedMapSystem>();
            var medbay = em.AllEntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            TransformComponent? beacon = null;
            while (medbay.MoveNext(out _, out var meta, out var xform))
            {
                if (xform.MapID == mapId && meta.EntityPrototype?.ID == "DefaultStationBeaconMedbay")
                    beacon = xform;
            }

            Assert.That(beacon, Is.Not.Null, "The medbay has no beacon to measure from.");

            var near = new List<Entity<TransformComponent>>();
            var showers = em.AllEntityQueryEnumerator<WGShowerComponent, TransformComponent>();
            while (showers.MoveNext(out var uid, out _, out var xform))
            {
                if (xform.GridUid == beacon!.GridUid && (xform.LocalPosition - beacon.LocalPosition).Length() < 8f)
                    near.Add((uid, xform));
            }

            Assert.That(near, Has.Count.EqualTo(1), "The medbay has no shower.");
            var shower = near[0].Comp;
            Assert.That(shower.Anchored, Is.True);

            var gridUid = shower.GridUid!.Value;
            var grid = em.GetComponent<MapGridComponent>(gridUid);
            var tile = maps.TileIndicesFor(gridUid, grid, shower.Coordinates);
            var here = maps.GetAnchoredEntities(gridUid, grid, tile).ToList();
            Assert.That(here.Any(e => em.HasComponent<DrainComponent>(e)), Is.True, "The shower has no drain under it.");
            Assert.That(here.Any(Blocks), Is.False, "Something stands where the shower sprays.");

            // It hangs on the wall behind it, and the floor in front is clear.
            Assert.That(maps.GetAnchoredEntities(gridUid, grid, tile + Vector2i.Up).Any(Blocks), Is.True, "The shower hangs on nothing.");
            Assert.That(maps.GetAnchoredEntities(gridUid, grid, tile + Vector2i.Down).Any(Blocks), Is.False, "The way to the shower is blocked.");

            maps.DeleteMap(mapId);
        });

        await pair.CleanReturnAsync();
        return;

        bool Blocks(EntityUid uid)
        {
            return em.TryGetComponent(uid, out PhysicsComponent? body) && body.CanCollide && body.Hard || em.HasComponent<DoorComponent>(uid);
        }
    }
}
