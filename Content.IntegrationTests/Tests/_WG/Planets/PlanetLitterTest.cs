#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Caverns;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Planets;
using Content.Server._WG.Planets.Atmosphere;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Fluids.EntitySystems;
using Content.Shared._WG.CCVar;
using Content.Shared.Chemistry.Components;
using Content.Shared.Maps;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Robust.Server.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Timing;
using static Content.IntegrationTests.Tests._WG.Planets.PlanetFixture;

namespace Content.IntegrationTests.Tests._WG.Planets;

/// <summary>What wild animals and spills leave behind on a planet goes once nobody has been near, and nothing else does.</summary>
[TestFixture]
public sealed class PlanetLitterTest
{
    /// <summary>
    /// A wild animal's corpse goes after its time; one somebody dragged or put something on, one beside a built floor and
    /// one a sleeping player's body is near stay.
    /// </summary>
    [Test]
    public async Task OnlyUntouchedWildCorpsesGo()
    {
        await using var pair = await PoolManager.GetServerClient();
        await EnableFeature(pair);
        var layers = await BuildStandalone(pair);
        var server = pair.Server;
        var em = server.EntMan;
        var ground = layers[0];
        var ecology = server.System<WGPlanetFaunaSystem>();
        var maps = server.System<SharedMapSystem>();
        var minds = server.System<SharedMindSystem>();
        var nobody = new List<EntityCoordinates>();

        // Three herds, each too far from the next to be within reach of what is near it.
        const int open = 0, camp = 400, company = 800;
        EntityUid wild = default, pulled = default, laden = default, housed = default, attended = default;
        EntityUid sleeper = default, mind = default;
        var floor = Vector2i.Zero;

        await server.WaitAssertion(() =>
        {
            var grid = em.GetComponent<MapGridComponent>(ground);
            var herds = new[] { open, camp, company };
            var tile = BareGround(pair, ground);
            foreach (var herd in herds)
            {
                for (var x = herd; x <= herd + 48; x += 8)
                {
                    maps.SetTile(ground, grid, new Vector2i(x, 0), tile);
                    em.SpawnAttachedTo("WGFaunaAsclepiu", new EntityCoordinates(ground, new Vector2(x, 0)));
                }
            }

            var viewers = herds.Select(herd => new EntityCoordinates(ground, new Vector2(herd + 20, 40))).ToArray();
            for (var i = 0; i < 10; i++)
                ecology.RefreshPopulation(viewers);

            var loose = Animals(open);
            Assert.That(loose, Has.Count.GreaterThanOrEqualTo(3), "Precondition: too few animals came.");
            (wild, pulled, laden) = (loose[0], loose[1], loose[2]);
            Assert.That(Animals(camp), Is.Not.Empty, "Precondition: no animal came to the camp.");
            housed = Animals(camp)[0];
            Assert.That(Animals(company), Is.Not.Empty, "Precondition: no animal came near the sleeper.");
            attended = Animals(company)[0];
        });

        // An item that turns up later is not one the animal was born with.
        await server.WaitRunTicks(5);
        await server.WaitAssertion(() =>
        {
            foreach (var uid in new[] { wild, pulled, laden, housed, attended })
                server.System<MobStateSystem>().ChangeMobState(uid, MobState.Dead);

            var pulling = server.System<PullingSystem>();
            var hauler = em.SpawnAttachedTo("MobHuman", em.GetComponent<TransformComponent>(pulled).Coordinates);
            Assert.That(pulling.TryStartPull(hauler, pulled), Is.True, "Precondition: the pull did not start.");
            pulling.TryStopPull(pulled, em.GetComponent<PullableComponent>(pulled));
            em.DeleteEntity(hauler);

            em.SpawnAttachedTo("SheetSteel1", new EntityCoordinates(laden, Vector2.Zero));

            var grid = em.GetComponent<MapGridComponent>(ground);
            floor = maps.LocalToTile(ground, grid, em.GetComponent<TransformComponent>(housed).Coordinates) + new Vector2i(1, 0);
            maps.SetTile(ground, grid, floor, new Tile(server.ResolveDependency<ITileDefinitionManager>()[FloorTile].TileId));

            // A body with a mind and no player, as one who lost their connection leaves.
            var beside = em.GetComponent<TransformComponent>(attended).Coordinates.Offset(new Vector2(40, 0));
            sleeper = em.SpawnAttachedTo("MobHuman", beside);
            mind = minds.CreateMind(null).Owner;
            minds.TransferTo(mind, sleeper);
        });

        // Long enough for the atmosphere to take up the floor.
        await server.WaitRunTicks(pair.SecondsToTicks(2f));
        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<AtmosphereSystem>().WgHasBuiltTile(ground, floor, floor), Is.True,
                "Precondition: the laid floor doesn't count as built.");
            RetireLongDead();
        });

        await server.WaitRunTicks(2);
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(em.Deleted(wild), Is.True, "A wild corpse nobody came back for stayed.");
                Assert.That(em.Deleted(pulled), Is.False, "A corpse somebody dragged was deleted.");
                Assert.That(em.Deleted(laden), Is.False, "A corpse with somebody's item on it was deleted.");
                Assert.That(em.Deleted(housed), Is.False, "A corpse beside a built floor was deleted.");
                Assert.That(em.Deleted(attended), Is.False, "A corpse near a sleeping player's body was deleted.");
            });

            minds.TransferTo(mind, null, createGhost: false);
            em.DeleteEntity(mind);
            em.DeleteEntity(sleeper);
            RetireLongDead();
        });

        await server.WaitRunTicks(2);
        await server.WaitAssertion(() =>
            Assert.That(em.Deleted(attended), Is.True, "The corpse stayed once the sleeper was gone, so something else had kept it."));

        await Teardown(pair, layers);
        await pair.CleanReturnAsync();
        return;

        // The wild animals of a herd that are still there.
        List<EntityUid> Animals(int herd)
        {
            var found = new List<EntityUid>();
            var query = em.EntityQueryEnumerator<WGPlanetWildlifeComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var wildlife, out var xform))
            {
                if (wildlife.Ground == ground && xform.LocalPosition.X > herd - 40 && xform.LocalPosition.X < herd + 90)
                    found.Add(uid);
            }

            return found;
        }

        // Notes the dead, moves their last visit past the wait and looks again.
        void RetireLongDead()
        {
            ecology.RefreshPopulation(nobody);
            var longAgo = server.ResolveDependency<IGameTiming>().CurTime - TimeSpan.FromSeconds(PlanetCVars.CorpseRetire.DefaultValue + 1);
            foreach (var uid in new[] { wild, pulled, laden, housed, attended })
            {
                if (em.TryGetComponent(uid, out WGPlanetWildlifeComponent? wildlife))
                    wildlife.LastNearby = longAgo;
            }

            ecology.RefreshPopulation(nobody);
        }
    }
    /// <summary>A spill on bare ground goes after its time; one on a floor somebody built stays.</summary>
    [Test]
    public async Task OnlyPuddlesOnBareGroundGo()
    {
        await using var pair = await PoolManager.GetServerClient();
        await EnableFeature(pair);
        var layers = await BuildStandalone(pair);
        var server = pair.Server;
        var em = server.EntMan;
        var ground = layers[0];
        var puddles = server.System<WGPlanetPuddleSystem>();
        var bare = new Vector2i(200, 40);
        var floor = new Vector2i(240, 40);
        EntityUid wild = default, indoors = default;

        await CavernFixture.LoadChunks(pair, ground, bare, bare + new Vector2i(23, 23));
        await CavernFixture.LoadChunks(pair, ground, floor, floor);
        await LayTiles(pair, ground, floor - new Vector2i(2, 2), floor + new Vector2i(2, 2));
        await server.WaitRunTicks(pair.SecondsToTicks(2f));

        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(PlanetCVars.PuddleRetire, 1f);
            var spills = server.System<PuddleSystem>();

            bare = DryGround(pair, ground, bare);
            // Blood, as TrySpillAt answers false for a reagent that spills through its own tile reaction, such as slime.
            Assert.That(spills.TrySpillAt(new EntityCoordinates(ground, CavernFixture.TileCentre(bare)), new Solution("Blood", 10), out wild, false), Is.True);
            Assert.That(spills.TrySpillAt(new EntityCoordinates(ground, CavernFixture.TileCentre(floor)), new Solution("Blood", 10), out indoors, false), Is.True);
            puddles.Sweep();
        });

        await server.WaitRunTicks(pair.SecondsToTicks(1.5f));
        await server.WaitPost(puddles.Sweep);
        await server.WaitRunTicks(2);
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(em.Deleted(wild), Is.True, "A puddle on bare ground nobody is near stayed.");
                Assert.That(em.Deleted(indoors), Is.False, "A puddle on a built floor was deleted.");
            });
        });

        await Teardown(pair, layers);
        await pair.CleanReturnAsync();
    }

    /// <summary>A spill a player is near, or one they watch from there through a camera or an AI's eye, stays.</summary>
    [Test]
    public async Task PuddlesSomebodyIsNearOrWatchesStay()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        await EnableFeature(pair);
        var layers = await BuildStandalone(pair);
        var server = pair.Server;
        var em = server.EntMan;
        var ground = layers[0];
        var puddles = server.System<WGPlanetPuddleSystem>();
        var views = server.System<ViewSubscriberSystem>();
        var spots = new[] { new Vector2i(200, 40), new Vector2i(320, 40), new Vector2i(440, 40) };
        EntityUid alone = default, near = default, watched = default, camera = default;

        foreach (var spot in spots)
            await CavernFixture.LoadChunks(pair, ground, spot, spot + new Vector2i(23, 23));

        await AttachViewer(pair, ground, CavernFixture.TileCentre(spots[1]));
        await server.WaitAssertion(() =>
        {
            camera = em.SpawnAttachedTo("CrowbarRed", new EntityCoordinates(ground, CavernFixture.TileCentre(spots[2])));
            views.AddViewSubscriber(camera, pair.Player!);
            server.CfgMan.SetCVar(PlanetCVars.PuddleRetire, 1f);
            alone = Spill(spots[0]);
            near = Spill(spots[1]);
            watched = Spill(spots[2]);
        });

        await SweepAfterTheWait();
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(em.Deleted(alone), Is.True, "A puddle nobody is near stayed.");
                Assert.That(em.Deleted(near), Is.False, "A puddle a player stands by was deleted.");
                Assert.That(em.Deleted(watched), Is.False, "A puddle in a camera's view was deleted.");
            });
            views.RemoveViewSubscriber(camera, pair.Player!);
        });

        await SweepAfterTheWait();
        await server.WaitAssertion(() =>
            Assert.That(em.Deleted(watched), Is.True, "The puddle stayed with the camera off, so something else had kept it."));

        await Teardown(pair, layers);
        await pair.CleanReturnAsync();
        return;

        EntityUid Spill(Vector2i from)
        {
            var at = new EntityCoordinates(ground, CavernFixture.TileCentre(DryGround(pair, ground, from)));
            Assert.That(server.System<PuddleSystem>().TrySpillAt(at, new Solution("Blood", 10), out var puddle, false), Is.True);
            return puddle;
        }

        // One look starts the wait, another ends it.
        async Task SweepAfterTheWait()
        {
            await pair.RunTicksSync(pair.SecondsToTicks(1f));
            await server.WaitPost(puddles.Sweep);
            await pair.RunTicksSync(pair.SecondsToTicks(1.5f));
            await server.WaitPost(puddles.Sweep);
            await pair.RunTicksSync(2);
        }
    }

    /// <summary>A tile the ground's own biome lays or digging leaves, which doesn't count as built; call on the server thread.</summary>
    private static Tile BareGround(TestPair pair, EntityUid ground)
    {
        var tiles = pair.Server.ResolveDependency<ITileDefinitionManager>();
        var open = pair.Server.EntMan.GetComponent<WGTerrainAtmosphereComponent>(ground).OpenTiles
            .Where(id => id != Tile.Empty.TypeId && IsDry(tiles[id]))
            .Order()
            .ToList();
        Assert.That(open, Is.Not.Empty, "Precondition: this world has no dry ground of its own.");
        return new Tile(open[0]);
    }

    /// <summary>The first dry tile with nothing on it in the 24 by 24 from a corner; call on the server thread.</summary>
    private static Vector2i DryGround(TestPair pair, EntityUid ground, Vector2i from)
    {
        var maps = pair.Server.System<SharedMapSystem>();
        var grid = pair.Server.EntMan.GetComponent<MapGridComponent>(ground);
        var tiles = pair.Server.ResolveDependency<ITileDefinitionManager>();
        for (var x = 0; x < 24; x++)
        for (var y = 0; y < 24; y++)
        {
            var index = from + new Vector2i(x, y);
            if (maps.TryGetTileRef(ground, grid, index, out var tile)
                && !tile.Tile.IsEmpty
                && IsDry(tiles[tile.Tile.TypeId])
                && !maps.GetAnchoredEntities(ground, grid, index).Any())
                return index;
        }

        Assert.Fail($"Precondition: no dry, empty ground from {from}.");
        return default;
    }

    private static bool IsDry(ITileDefinition tile)
    {
        return tile is ContentTileDefinition { WGLiquidDepth: <= 0, WGBedDepth: <= 0, WGBasinDepth: <= 0 };
    }
}
