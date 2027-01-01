#nullable enable
using System.Numerics;
using Content.Server._Mono.GridClaimer;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.Piping.Components;
using Content.Server.Atmos.Piping.Trinary.Components;
using Content.Server.Worldgen;
using Content.Server.Worldgen.Components;
using Content.Server.Worldgen.Components.Debris;
using Content.Server.Worldgen.Systems;
using Content.Server.Worldgen.Systems.Debris;
using Content.Server.Worldgen.Systems.GC;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.AsteroidMining;

/// <summary>A rock claimed with a banner leaves its world chunk and holds air; once unclaimed it unloads with whichever chunk it is in (feedback 2189).</summary>
[TestFixture]
[TestOf(typeof(GridClaimerSystem))]
public sealed class ClaimedRockTest
{
    private const string Banner = "BannerNanotrasen";
    private static readonly Vector2 Home = new(200f, 0f);
    private static readonly Vector2 Away = new(2000f, 0f);

    [Test]
    public async Task ClaimedRockIsKeptAndHoldsAir()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var claims = server.System<GridClaimerSystem>();
        var debris = server.System<DebrisFeaturePlacerSystem>();
        var map = await pair.CreateTestMap();
        EntityUid rock = default, chunk = default, farChunk = default, filter = default, first = default, second = default;

        await server.WaitPost(() =>
        {
            em.EnsureComponent<WorldControllerComponent>(map.MapUid);
            chunk = ChunkAt(Home);
            farChunk = ChunkAt(Away);
            Assert.That(farChunk, Is.Not.EqualTo(chunk));

            var maps = server.System<SharedMapSystem>();
            var grid = maps.CreateGridEntity(map.MapId);
            rock = grid.Owner;
            server.System<SharedTransformSystem>().SetWorldPosition(rock, Home);
            em.EnsureComponent<ClaimableGridComponent>(rock);
            debris.AdoptDebris(chunk, rock);
            for (var x = 0; x < 5; x++)
            for (var y = 0; y < 5; y++)
            {
                maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), map.Tile.Tile);
            }

            filter = em.SpawnAttachedTo("GasFilterOn", new EntityCoordinates(rock, 1.5f, 1.5f));
            first = em.SpawnAttachedTo(Banner, new EntityCoordinates(rock, 2.5f, 2.5f));
            second = em.SpawnAttachedTo(Banner, new EntityCoordinates(rock, 3.5f, 2.5f));
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<GridAtmosphereComponent>(rock), Is.False, "An unclaimed rock was given an atmosphere.");
            Assert.That(em.GetComponent<AtmosDeviceComponent>(filter).JoinedGrid, Is.Null);

            claims.ClaimGrid(rock, (first, em.GetComponent<GridClaimerComponent>(first)));
            claims.ClaimGrid(rock, (second, em.GetComponent<GridClaimerComponent>(second)));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(em.HasComponent<OwnedDebrisComponent>(rock), Is.False, "The chunk still owns the claimed rock.");
                Assert.That(em.GetComponent<DebrisFeaturePlacerControllerComponent>(chunk).OwnedDebris, Is.Empty,
                    "The claimed rock left its slot behind, so its chunk would never lay out a field again.");
                Assert.That(em.HasComponent<GridAtmosphereComponent>(rock), "The claimed rock can't hold air.");
                Assert.That(em.GetComponent<AtmosDeviceComponent>(filter).JoinedGrid, Is.EqualTo(rock),
                    "A device built before the claim isn't running.");
                Assert.That(em.GetComponent<GasFilterComponent>(filter).Enabled, "Claiming the rock switched its filter off.");
            }

            // A rock queued when its chunk last unloaded is still in the queue when it is claimed.
            var collect = new TryCancelGC();
            em.EventBus.RaiseLocalEvent(rock, ref collect);
            Assert.That(collect.Cancelled, "The claimed rock would be collected from the queue.");

            Unload(chunk);
            claims.UnclaimGrid((first, em.GetComponent<GridClaimerComponent>(first)));
            Assert.That(em.HasComponent<OwnedDebrisComponent>(rock), Is.False, "One banner of two came down and the rock was let go.");
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.EntityExists(rock), "The claimed rock was deleted with its chunk.");

            // Flown off before it is let go: the chunk it is in now takes it, not the one it was claimed in.
            server.System<SharedTransformSystem>().SetWorldPosition(rock, Away);
            claims.UnclaimGrid((second, em.GetComponent<GridClaimerComponent>(second)));
            Assert.That(debris.GetDebrisOwner(rock), Is.EqualTo(farChunk), "The rock wasn't handed to the chunk it is in.");
            Unload(chunk);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.EntityExists(rock), "The rock was deleted with a chunk it had left.");
            Unload(farChunk);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
            Assert.That(em.EntityExists(rock), Is.False, "The rock nobody claims outlived its chunk."));

        await pair.CleanReturnAsync();
        return;

        EntityUid ChunkAt(Vector2 position)
        {
            var uid = debris.GetOrCreateChunk(WorldGen.WorldToChunkCoords(position).Floored(), map.MapUid)!.Value;
            em.EnsureComponent<DebrisFeaturePlacerControllerComponent>(uid);
            return uid;
        }

        void Unload(EntityUid uid)
        {
            var unload = new WorldChunkUnloadedEvent(uid, Vector2i.Zero);
            em.EventBus.RaiseLocalEvent(uid, ref unload);
        }
    }
}
