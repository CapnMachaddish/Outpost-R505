#nullable enable
using System.Collections.Generic;
using System.Numerics;
using System.Linq;
using Content.Server.Physics.Controllers;
using Content.Shared.DoAfter;
using Content.Shared.Movement.Components;
using System.IO;
using Robust.Shared.EntitySerialization.Systems;
using Content.Server._WG.Liquids;
using Content.Server.Fluids.EntitySystems;
using Content.Shared._Mono.Tiles;
using Content.Shared._WG.Liquids;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Components;
using Content.Shared.FixedPoint;
using Robust.Server.Physics;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Liquids;

/// <summary>Exercise the live spill path and the server's reaction holder.</summary>
[TestFixture]
[TestOf(typeof(WGBasinSystem))]
public sealed class BasinTest
{
    [TestCase(false)]
    [TestCase(true)]
    public async Task HoldMovementToClimbOntoDeck(bool full)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var grid = (await pair.CreateTestMap()).Grid;
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var mover = server.System<MoverController>();
        var mob = EntityUid.Invalid;
        void Move(bool held) => mover.SetVelocityDirection((mob, em.GetComponent<InputMoverComponent>(mob)),
            Direction.North, 0, held);
        float Height() => em.GetComponent<TransformComponent>(mob).LocalPosition.Y;
        int Climbing() => em.GetComponent<DoAfterComponent>(mob).DoAfters.Values.Count(action =>
            action.Args.Event is WGPoolClimbEvent && !action.Completed && !action.Cancelled);

        await server.WaitAssertion(() =>
        {
            var cells = new List<(Vector2i, Tile)>();
            for (var y = 0; y < 12; y++)
            {
                var id = y switch { 0 => "FloorTilePool", 1 => "GoonFloorPoolBlue", _ => "FloorSteel" };
                cells.Add((new Vector2i(0, y), new Tile(tiles[id].TileId)));
            }
            maps.SetTiles(grid, grid.Comp, cells);
            var gravity = em.EnsureComponent<Content.Shared.Gravity.GravityComponent>(grid);
            gravity.Enabled = gravity.Inherent = true;
            if (full)
            {
                var pools = server.System<WGBasinSystem>();
                Assert.That(pools.TryPour(maps.GetTileRef(grid, grid.Comp, Vector2i.Zero), new Solution("Water", 2000)));
                Assert.That(pools.Contents(grid, Vector2i.Up)!.Volume.Float(), Is.EqualTo(2000f));
            }

            mob = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, 0.5f, 0.85f));
            em.RemoveComponent<Content.Server.Atmos.Components.BarotraumaComponent>(mob);
        });
        await server.WaitRunTicks(4);
        await server.WaitAssertion(() => Move(true));
        await server.WaitRunTicks(pair.SecondsToTicks(0.75f));
        await server.WaitAssertion(() =>
        {
            Assert.That(Height(), Is.InRange(1.6f, 1.99999f), "Cross the internal seam but stop before the rim.");
            Assert.That(Climbing(), Is.EqualTo(1));
            Move(false);
        });
        await server.WaitRunTicks(pair.SecondsToTicks(0.6f));
        await server.WaitAssertion(() =>
        {
            Assert.That(Climbing(), Is.Zero);
            Assert.That(Height(), Is.LessThan(2f));
            Move(true);
        });
        await server.WaitRunTicks(pair.SecondsToTicks(0.5f));
        await server.WaitAssertion(() => Assert.That(Climbing(), Is.EqualTo(1)));
        await server.WaitRunTicks(pair.SecondsToTicks(0.95f));
        await server.WaitAssertion(() =>
        {
            Assert.That(Height(), Is.GreaterThan(2f));
            Assert.That(Climbing(), Is.Zero);
            Move(false);
        });
        await pair.CleanReturnAsync();
    }

    [TestCase("WGBasin", "FloorSteel", true, false)]
    [TestCase("WGBasinDeep", "WGBasinShallow", false, false)]
    [TestCase("FloorSteel", "FloorTilePoolDark", false, false)]
    [TestCase("WGSeaShallows", "FloorSteel", false, false)]
    [TestCase("ParaFloorPlasteelReactorPoolLadder", "FloorSteel", false, true)]
    public async Task PoolEdgeShortcuts(string start, string end, bool bridge, bool ladder)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var grid = (await pair.CreateTestMap()).Grid;
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var mover = server.System<MoverController>();
        var mob = EntityUid.Invalid;
        await server.WaitAssertion(() =>
        {
            maps.SetTile(grid, Vector2i.Zero, new Tile(tiles[start].TileId));
            for (var y = 1; y < 8; y++)
                maps.SetTile(grid, new Vector2i(0, y), new Tile(tiles[end].TileId));
            var gravity = em.EnsureComponent<Content.Shared.Gravity.GravityComponent>(grid);
            gravity.Enabled = gravity.Inherent = true;
            if (bridge)
                em.SpawnAttachedTo("Catwalk", maps.GridTileToLocal(grid, grid.Comp, Vector2i.Zero));
            mob = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, 0.5f, 0.9f));
        });
        await server.WaitRunTicks(4);
        void Move(bool held) => mover.SetVelocityDirection((mob, em.GetComponent<InputMoverComponent>(mob)),
            Direction.North, 0, held);
        await server.WaitAssertion(() => Move(true));
        await server.WaitRunTicks(pair.SecondsToTicks(0.25f));
        await server.WaitAssertion(() =>
        {
            var actions = em.GetComponent<DoAfterComponent>(mob).DoAfters.Values;
            Assert.That(actions.Any(a => a.Args.Event is WGPoolClimbEvent), Is.EqualTo(ladder));
            Assert.That(em.GetComponent<TransformComponent>(mob).LocalPosition.Y < 1f, Is.EqualTo(ladder));
        });
        await server.WaitRunTicks(pair.SecondsToTicks(0.45f));
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<TransformComponent>(mob).LocalPosition.Y, Is.GreaterThan(1f));
            Move(false);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MixedDepthPoolFillsFromTheBottomAndExposesTheShelfFirst()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var grid = (await pair.CreateTestMap()).Grid;
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var pools = server.System<WGBasinSystem>();
        var water = server.System<WGLiquidSystem>();
        await server.WaitAssertion(() =>
        {
            EntityUid Place(string id, Vector2i cell)
            {
                var floor = (Content.Shared.Maps.ContentTileDefinition) tiles[id];
                maps.SetTile(grid, cell, new Tile(floor.TileId));
                var pos = maps.GridTileToLocal(grid, grid.Comp, cell);
                var stack = em.SpawnAttachedTo(floor.ItemDropPrototypeName, pos);
                Assert.That(em.GetComponent<Content.Shared.Stacks.StackComponent>(stack).StackTypeId, Is.EqualTo(id + "Tile"));
                Assert.That(em.GetComponent<Content.Shared.Tiles.FloorTileComponent>(stack).OutputTiles,
                    Is.EqualTo(new[] { "Plating", id }));
                return em.SpawnAttachedTo("MobHuman", pos);
            }

            var gravity = em.EnsureComponent<Content.Shared.Gravity.GravityComponent>(grid);
            gravity.Enabled = gravity.Inherent = true;
            var wader = Place("WGBasinShallow", Vector2i.Zero);
            var swimmer = Place("WGBasinDeep", Vector2i.Right);
            var shelf = maps.GetTileRef(grid, grid.Comp, Vector2i.Zero);
            Assert.That(pools.TryPour(shelf, new Solution("Water", 1000)));
            Assert.That(water.Contact(wader).Depth, Is.Zero);
            Assert.That(water.Contact(swimmer).Depth, Is.EqualTo(WGSwimming.MinimumDepth));
            Assert.That(pools.TryPour(shelf, new Solution("Water", 1000)));
            Assert.That(water.Contact(wader).Depth, Is.EqualTo(0.5f));
            Assert.That(water.Contact(swimmer).Depth, Is.EqualTo(1.5f));
            Assert.That(pools.Draw(grid, Vector2i.Zero, 250)?.Volume.Float(), Is.EqualTo(250f));
            water.Update(0f);
            Assert.That(water.Swimming(wader), Is.False);
            Assert.That(water.Swimming(swimmer));
            Assert.That(water.Contact(swimmer).Depth, Is.EqualTo(1.375f));
            Assert.That(pools.Draw(grid, Vector2i.Zero, 1000)?.Volume.Float(), Is.EqualTo(750f));
            Assert.That(pools.Draw(grid, Vector2i.Zero, 1), Is.Null);
            Assert.That(pools.Draw(grid, Vector2i.Right, 1)?.Volume.Float(), Is.EqualTo(1f));
            water.Update(0f);
            Assert.That(water.Swimming(swimmer), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GhostsPassThroughWater()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var grid = (await pair.CreateTestMap()).Grid;
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var water = server.System<WGLiquidSystem>();
        await server.WaitAssertion(() =>
        {
            maps.SetTile(grid, Vector2i.Zero, new Tile(tiles["WGBasinDeep"].TileId));
            var gravity = em.EnsureComponent<Content.Shared.Gravity.GravityComponent>(grid);
            gravity.Enabled = gravity.Inherent = true;
            var pos = maps.GridTileToLocal(grid, grid.Comp, Vector2i.Zero);
            var swimmer = em.SpawnAttachedTo("MobHuman", pos);
            var ghost = em.SpawnAttachedTo("MobObserver", pos);
            Assert.That(server.System<WGBasinSystem>().TryPour(maps.GetTileRef(grid, grid.Comp, Vector2i.Zero), new Solution("Water", 1000)));
            water.Refresh(ghost);
            water.Update(0f);
            Assert.That(water.Swimming(swimmer), "The pool is too shallow, so the test proves nothing.");
            Assert.That(water.IsWet(ghost), Is.False);

            // The seabed counts as deep water whatever stands on it.
            em.EnsureComponent<WGSwimBelowComponent>(grid);
            Assert.That(water.HeadUnder(swimmer, default));
            Assert.That(water.HeadUnder(ghost, default), Is.False);
            water.Refresh(ghost);
            water.Update(0f);
            Assert.That(water.Swimming(ghost), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MarkerFillsEachConnectedPoolOnce()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var destination = await pair.CreateTestMap();
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var loader = server.System<MapLoaderSystem>();
        var pools = server.System<WGBasinSystem>();
        var loadedGrid = EntityUid.Invalid;
        var separate = new Vector2i(3, 0);
        await server.WaitAssertion(() =>
        {
            maps.CreateMap(out var source, runMapInit: false);
            var grid = maps.CreateGridEntity(source);
            EntityUid Place(Vector2i at) => em.SpawnAttachedTo("WGBasinFill", maps.GridTileToLocal(grid, grid.Comp, at));
            // Keep the beds on one physical grid, divided by a dry tile.
            var bed = new Tile(tiles["WGBasin"].TileId);
            maps.SetTiles(grid, grid.Comp, new List<(Vector2i, Tile)>
            {
                (Vector2i.Zero, new Tile(tiles["WGBasinShallow"].TileId)),
                (Vector2i.Right, new Tile(tiles["WGBasinDeep"].TileId)),
                (new Vector2i(2, 0), new Tile(tiles["FloorSteel"].TileId)),
                (separate, bed),
            });
            var fill = em.GetComponent<WGBasinFillComponent>(Place(Vector2i.Zero));
            fill.Reagent = "Blood";
            fill.Fraction = 0.75f;
            Place(separate);
            using var writer = new StringWriter();
            Assert.That(loader.TrySaveGrid(grid.Owner, writer));
            Assert.That(writer.ToString(), Does.Contain("WGBasinFill").And.Contain("Blood"));
            maps.DeleteMap(source);
            using var reader = new StringReader(writer.ToString());
            Assert.That(loader.TryLoadGrid(destination.MapId, reader, "mapped-pool", out var loaded,
                offset: new Vector2(30, 30)));
            loadedGrid = loaded!.Value.Owner;
        });
        await server.WaitRunTicks(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.EntityExists(loadedGrid));
            var mix = pools.Contents(loadedGrid, Vector2i.Right);
            Assert.That(mix, Is.Not.Null);
            Assert.That(mix!.Volume.Float(), Is.EqualTo(1500f));
            Assert.That(mix.GetTotalPrototypeQuantity("Blood").Float(), Is.EqualTo(1500f));
            var columns = em.GetComponent<WGLiquidSurfaceComponent>(loadedGrid).Columns;
            Assert.That(columns[Vector2i.Zero].Depth, Is.EqualTo(0.25f));
            Assert.That(columns[Vector2i.Right].Depth, Is.EqualTo(1.25f));
            var water = pools.Contents(loadedGrid, separate);
            Assert.That(water, Is.Not.Null);
            Assert.That(water!.GetTotalPrototypeQuantity("Water").Float(), Is.EqualTo(1000f));
            var children = em.GetComponent<TransformComponent>(loadedGrid).ChildEnumerator;
            while (children.MoveNext(out var child))
                Assert.That(em.HasComponent<WGBasinFillComponent>(child), Is.False);
            em.SpawnAttachedTo("WGBasinFill", new EntityCoordinates(loadedGrid, 1.5f, 0.5f));
        });
        await server.WaitRunTicks(2);
        await server.WaitAssertion(() =>
            Assert.That(pools.Contents(loadedGrid, Vector2i.Right)!.Volume.Float(), Is.EqualTo(1500f)));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CatwalkRemovalAndPumpThresholdRefreshStationarySwimmer()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var grid = (await pair.CreateTestMap()).Grid;
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var water = server.System<WGLiquidSystem>();
        var pools = server.System<WGBasinSystem>();
        var swimmer = EntityUid.Invalid;
        var bridge = EntityUid.Invalid;
        await server.WaitAssertion(() =>
        {
            maps.SetTile(grid, Vector2i.Zero, new Tile(tiles["WGBasin"].TileId));
            var gravity = em.EnsureComponent<Content.Shared.Gravity.GravityComponent>(grid);
            gravity.Enabled = gravity.Inherent = true;
            pools.TryPour(maps.GetTileRef(grid, grid.Comp, Vector2i.Zero), new Solution("Water", 1000));
            var pos = maps.GridTileToLocal(grid, grid.Comp, Vector2i.Zero);
            bridge = em.SpawnAttachedTo("Catwalk", pos);
            swimmer = em.SpawnAttachedTo("MobHuman", pos);
        });
        await server.WaitRunTicks(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(water.IsWet(swimmer), Is.False);
            em.DeleteEntity(bridge);
        });
        await server.WaitRunTicks(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(water.Swimming(swimmer));
            pools.Draw(grid, Vector2i.Zero, 10);
            water.Update(0f);
            Assert.That(water.Swimming(swimmer), Is.False);
            var queries = water.OccupantQueries;
            pools.Draw(grid, Vector2i.Zero, 10);
            water.Update(0f);
            Assert.That(water.OccupantQueries, Is.EqualTo(queries));
            Assert.That(water.Contact(swimmer).Depth, Is.EqualTo(0.98f).Within(0.001f));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task VacuumFreezesWaterAndWarmAirThawsTheSamePool()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var scene = await pair.CreateTestMap();
        var grid = scene.Grid;
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var pools = server.System<WGBasinSystem>();
        var water = server.System<WGLiquidSystem>();
        var atmos = server.System<Content.Server.Atmos.EntitySystems.AtmosphereSystem>();
        var cell = Vector2i.Zero;
        var bed = new Tile(tiles["FloorTilePoolDark"].TileId);
        await server.WaitAssertion(() =>
        {
            maps.SetTile(grid, cell, bed);
            var gravity = em.EnsureComponent<Content.Shared.Gravity.GravityComponent>(grid);
            gravity.Enabled = gravity.Inherent = true;
            pools.TryPour(maps.GetTileRef(grid, grid.Comp, cell), new Solution("Water", 1000));
            var swimmer = em.SpawnAttachedTo("MobHuman", maps.GridTileToLocal(grid, grid.Comp, cell));
            var state = em.GetComponent<WGBasinGridComponent>(grid);
            var mix = pools.Contents(grid, cell)!;
            var now = server.ResolveDependency<Robust.Shared.Timing.IGameTiming>().CurTime;
            void Step() => pools.ExchangeHeat(grid, state, scene.MapUid, now += System.TimeSpan.FromSeconds(5));
            pools.ExchangeHeat(grid, state, scene.MapUid, now);
            Assert.That(mix.Volume.Float(), Is.EqualTo(1000f), "A fresh fill gets a full interval.");
            Assert.That(water.Contact(swimmer).Depth, Is.EqualTo(1f));
            Step();
            Assert.That(mix.Volume.Float(), Is.InRange(990f, 999f));
            Assert.That(mix.Temperature, Is.LessThan(293.15f));
            for (var i = 0; i < 16; i++)
                Step();
            Assert.That(water.At(grid, cell, bed).Frozen);
            Assert.That(water.Contact(swimmer).Depth, Is.Zero);
            Assert.That(pools.Draw(grid, cell, 10), Is.Null);
            var frozenVolume = mix.Volume;
            Step();
            Assert.That(mix.Volume, Is.EqualTo(frozenVolume));

            var warm = GroundCover.GroundCoverTest.Air(300f);
            atmos.SetMapAtmosphere(scene.MapUid, false, warm);
            if (atmos.GetTileMixture(grid.Owner, scene.MapUid, cell) is { Immutable: false } air)
                air.CopyFrom(warm);
            for (var i = 0; i < 6; i++)
                Step();
            Assert.That(water.At(grid, cell, bed).Frozen, Is.False);
            Assert.That(water.Contact(swimmer).Depth, Is.Positive);
            Assert.That(mix.Volume, Is.EqualTo(frozenVolume));
            Assert.That(maps.GetTileRef(grid, grid.Comp, cell).Tile.TypeId, Is.EqualTo(bed.TypeId));
            Assert.That(pools.Draw(grid, cell, 10)!.Volume.Float(), Is.EqualTo(10f));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OnlyABrokenBedLeaksAndAPatchStopsIt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var scene = await pair.CreateTestMap();
        var grid = scene.Grid;
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var pools = server.System<WGBasinSystem>();
        await server.WaitAssertion(() =>
        {
            var bed = new Tile(tiles["WGBasin"].TileId);
            var cell = Vector2i.Zero;
            maps.SetTile(grid, cell, bed);
            maps.SetTile(grid, Vector2i.Right, bed);
            var state = server.EntMan.GetComponent<WGBasinGridComponent>(grid);
            var now = server.ResolveDependency<Robust.Shared.Timing.IGameTiming>().CurTime;
            void Step() => pools.ExchangeHeat(grid, state, scene.MapUid, now += System.TimeSpan.FromSeconds(5));
            var dose = new Solution("Water", 400);
            dose.AddReagent("SulfuricAcid", 400);
            pools.TryPour(maps.GetTileRef(grid, grid.Comp, cell), dose);
            Step();
            var mix = pools.Contents(grid, cell)!;
            Assert.That(mix.GetTotalPrototypeQuantity("SulfuricAcid").Float(), Is.EqualTo(400f));
            Assert.That(mix.GetTotalPrototypeQuantity("Water").Float(), Is.InRange(390f, 399f));

            maps.SetTile(grid, Vector2i.Right, Tile.Empty);
            pools.Update(0f);
            mix = pools.Contents(grid, cell)!;
            var remaining = mix.Volume.Float();
            Step();
            Assert.That(remaining - mix.Volume.Float(), Is.InRange(250f, 260f));
            var acid = mix.GetTotalPrototypeQuantity("SulfuricAcid");
            Assert.That(0 < acid && acid < 400);
            maps.SetTile(grid, Vector2i.Right, new Tile(tiles["FloorSteel"].TileId));
            Step();
            Assert.That(mix.GetTotalPrototypeQuantity("SulfuricAcid"), Is.EqualTo(acid));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SealedRim()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var scene = await pair.CreateTestMap();
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var grid = scene.Grid;
        var pools = server.System<WGBasinSystem>();
        await server.WaitAssertion(() =>
        {
            maps.SetTile(grid, Vector2i.Zero, new Tile(tiles["WGBasin"].TileId));
            var outlet = EntityUid.Invalid;
            foreach (var dir in new[] { Vector2i.Up, Vector2i.Down, Vector2i.Left, Vector2i.Right })
            {
                maps.SetTile(grid, dir, new Tile(tiles["FloorSteel"].TileId));
                outlet = server.EntMan.SpawnAttachedTo("WallSolid", maps.GridTileToLocal(grid, grid.Comp, dir));
            }
            pools.TryPour(maps.GetTileRef(grid, grid.Comp, Vector2i.Zero), new Solution("Water", 1250));
            Assert.That(pools.Contents(grid, Vector2i.Zero)?.Volume.Float(), Is.EqualTo(1250f));
            server.EntMan.DeleteEntity(outlet);
        });
        await server.WaitRunTicks(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(pools.Contents(grid, Vector2i.Zero)?.Volume.Float(), Is.EqualTo(1000f));
            var spills = server.System<PuddleSystem>();
            Assert.That(spills.TryGetPuddle(maps.GetTileRef(grid, grid.Comp, Vector2i.Right), out var pool));
            Assert.That(spills.CurrentVolume(pool).Float(), Is.GreaterThan(240f));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SameLookingReplacementStillExposesStationarySwimmer()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var grid = (await pair.CreateTestMap()).Grid;
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var pools = server.System<WGBasinSystem>();
        var water = server.System<WGLiquidSystem>();
        var em = server.EntMan;
        await server.WaitAssertion(() =>
        {
            maps.SetTile(grid, Vector2i.Zero, new Tile(tiles["WGBasin"].TileId));
            var gravity = em.EnsureComponent<Content.Shared.Gravity.GravityComponent>(grid);
            gravity.Enabled = gravity.Inherent = true;
            var tile = maps.GetTileRef(grid, grid.Comp, Vector2i.Zero);
            var swimmer = em.SpawnAttachedTo("MobHuman", maps.GridTileToLocal(grid, grid.Comp, Vector2i.Zero));
            pools.TryPour(tile, new Solution("Water", 650));
            var acid = new Solution("FluorosulfuricAcid", 650);
            var tint = acid.GetColor(server.ResolveDependency<Robust.Shared.Prototypes.IPrototypeManager>());
            var display = water.At(grid, Vector2i.Zero, tile.Tile) with { Tint = tint.WithAlpha(1f) };
            water.SetColumn(grid, Vector2i.Zero, display);
            water.Update(0f);
            Assert.That(water.IsWet(swimmer));
            Assert.That(em.HasComponent<WGAcidFilmComponent>(swimmer), Is.False);
            pools.Draw(grid, Vector2i.Zero, 650);
            pools.TryPour(tile, acid);
            Assert.That(water.At(grid, Vector2i.Zero, tile.Tile), Is.EqualTo(display));
            water.Update(0f);
            Assert.That(em.HasComponent<WGAcidFilmComponent>(swimmer));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StandingBath()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var scene = await pair.CreateTestMap();
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var grid = scene.Grid;
        var pools = server.System<WGBasinSystem>();
        var swimmer = EntityUid.Invalid;
        await server.WaitAssertion(() =>
        {
            maps.SetTile(grid, Vector2i.Zero, new Tile(tiles["WGBasin"].TileId));
            var gravity = em.EnsureComponent<Content.Shared.Gravity.GravityComponent>(grid);
            gravity.Enabled = gravity.Inherent = true;
            em.Dirty(grid, gravity);
            pools.TryPour(maps.GetTileRef(grid, grid.Comp, Vector2i.Zero),
                new Solution("FluorosulfuricAcid", 650) { Temperature = 281f });
            swimmer = em.SpawnAttachedTo("MobHuman", maps.GridTileToLocal(grid, grid.Comp, Vector2i.Zero));
            Assert.That(server.System<WGSeaSpillSystem>().Immersion(swimmer, out var fraction), Is.EqualTo(281f).Within(0.01));
            Assert.That(fraction, Is.EqualTo(0.65f).Within(0.01));
        });
        await server.WaitRunTicks(pair.SecondsToTicks(0.4f));
        var first = TimeSpan.Zero;
        await server.WaitAssertion(() => first = em.GetComponent<WGAcidFilmComponent>(swimmer).Applied);
        await server.WaitRunTicks(pair.SecondsToTicks(3.2f));
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<WGAcidFilmComponent>(swimmer).Applied, Is.GreaterThan(first));
            Assert.That(pools.Contents(grid, Vector2i.Zero)?.Volume.Float(), Is.EqualTo(650f));
            first = em.GetComponent<WGAcidFilmComponent>(swimmer).Applied;
            server.System<WGLiquidSystem>().SetColumn(grid, Vector2i.Zero, new WGLiquidColumn(1f, 1f, Color.Blue, false));
        });
        await server.WaitRunTicks(pair.SecondsToTicks(3f));
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<WGAcidFilmComponent>(swimmer).Applied, Is.EqualTo(first),
                "A covered bath cannot apply fresh acid through the floodwater.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DryTrace()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var scene = await pair.CreateTestMap();
        var maps = server.System<SharedMapSystem>();
        var grid = scene.Grid;
        var spills = server.System<PuddleSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var blood = EntityUid.Invalid;
        var evidence = EntityUid.Invalid;
        await server.WaitAssertion(() =>
        {
            maps.SetTile(grid, Vector2i.Zero, new Tile(tiles["FloorSteel"].TileId));
            maps.SetTile(grid, Vector2i.Right, new Tile(tiles["FloorSteel"].TileId));
            spills.TrySpillAt(maps.GetTileRef(grid, grid.Comp, Vector2i.Zero), new Solution("Blood", 4), out blood, false);
            spills.TrySpillAt(maps.GetTileRef(grid, grid.Comp, Vector2i.Right), new Solution("Blood", 4), out evidence, false);
            server.EntMan.EnsureComponent<Content.Server.Forensics.ForensicsComponent>(evidence).DNAs.Add("test");
            Assert.That(server.EntMan.EntityExists(blood));
        });
        await server.WaitRunTicks(pair.SecondsToTicks(36));
        await server.WaitAssertion(() =>
        {
            Assert.That(server.EntMan.EntityExists(blood), Is.False);
            Assert.That(spills.CurrentVolume(evidence).Float(), Is.EqualTo(4f));
            var stains = server.System<Content.Server.Decals.DecalSystem>();
            Assert.That(stains.GetDecalsInRange(grid, new System.Numerics.Vector2(0.5f), 1f,
                d => d.Cleanable && d.Id == "WGWolfmedBloodFloor1"), Has.Count.EqualTo(1));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RefillOnlyFromExposedSeabed()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var grid = (await pair.CreateTestMap()).Grid;
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var chem = server.System<SharedSolutionContainerSystem>();
        await server.WaitAssertion(() =>
        {
            var cell = Vector2i.Zero;
            var pos = maps.GridTileToLocal(grid, grid.Comp, cell);
            maps.SetTile(grid, cell, new Tile(tiles["WGChannelBed"].TileId));
            var actor = em.SpawnAttachedTo("MobHuman", pos);
            var bucket = em.SpawnAttachedTo("Bucket", pos);
            Assert.That(server.System<Content.Shared.Hands.EntitySystems.SharedHandsSystem>().TryPickupAnyHand(actor, bucket));
            Assert.That(chem.TryGetSolution(bucket, "bucket", out _, out var mix));
            var refill = em.GetComponent<RefillableSolutionComponent>(bucket);
            refill.MaxRefill = 10;

            void Scoop(bool reachable = true) => em.EventBus.RaiseLocalEvent(bucket,
                new Content.Shared.Interaction.AfterInteractEvent(actor, bucket, null, pos, reachable));

            Scoop();
            Assert.That(mix!.Volume.Float(), Is.Zero, "A decorative seabed tile on land has no water.");
            em.EnsureComponent<WGSwimBelowComponent>(grid);
            Scoop(false);
            Assert.That(mix.Volume.Float(), Is.Zero);
            Scoop();
            Assert.That(mix.GetTotalPrototypeQuantity("Water").Float(), Is.EqualTo(10f));
            var water = server.System<WGLiquidSystem>();
            water.SetColumn(grid, cell, new WGLiquidColumn(0f, 0f, Color.Blue, false, Compartment: true));
            Scoop();
            Assert.That(mix.Volume.Float(), Is.EqualTo(10f), "A dry compartment blocks the sea below it.");
            water.SetColumn(grid, cell, default);
            maps.SetTile(grid, cell, new Tile(tiles["WGTrenchBed"].TileId));
            Scoop();
            Assert.That(mix.Volume.Float(), Is.EqualTo(20f));
            maps.SetTile(grid, cell, new Tile(tiles["WGIslandBase"].TileId));
            Scoop();
            Assert.That(mix.Volume.Float(), Is.EqualTo(20f));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task BucketAndRain()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var pools = server.System<WGBasinSystem>();
        var fills = server.System<TileReagentSystem>();
        var chem = server.System<SharedSolutionContainerSystem>();
        var grid = map.Grid.Owner;
        var em = server.EntMan;
        var sea = new Vector2i(-1, 0);
        var cell = Vector2i.Zero;
        var covered = new Vector2i(2, 2);
        var basin = new Tile(tiles["WGBasin"].TileId);
        EntityCoordinates Position(Vector2i at) => maps.GridTileToLocal(grid, map.Grid.Comp, at);
        await server.WaitAssertion(() =>
        {
            Content.IntegrationTests.Tests._WG.GroundCover.GroundCoverTest.LayOpenGround(pair, map.Grid);
            maps.SetTile(grid, map.Grid.Comp, cell, basin);
            maps.SetTile(grid, map.Grid.Comp, covered, basin);
            maps.SetTile(grid, map.Grid.Comp, sea, new Tile(tiles["WGSea"].TileId));
            var weeds = server.System<Content.Shared._WG.Xenonids.Weeds.SharedXenoWeedsSystem>();
            Assert.That(weeds.CanSpreadWeedsPopup(map.Grid, sea, null, null), Is.False);
            var actor = em.SpawnAttachedTo("MobHuman", Position(Vector2i.Down));
            var bucket = em.SpawnAttachedTo("Bucket", Position(Vector2i.Down));
            var refill = em.GetComponent<RefillableSolutionComponent>(bucket);
            Assert.That(fills.TryFill((bucket, refill), Position(sea), actor), Is.True);
            Assert.That(chem.TryGetSolution(bucket, "bucket", out _, out var mix), Is.True);
            Assert.That(mix!.Volume.Float(), Is.EqualTo(250f));
            Assert.That(fills.TryFill((bucket, refill), Position(cell), actor), Is.True);
            Assert.That(mix.Volume.Float(), Is.Zero);
            Assert.That(pools.Contents(grid, cell)?.Volume.Float(), Is.EqualTo(250f));
            Assert.That(fills.TryFill((bucket, refill), Position(cell), actor), Is.True);
            Assert.That(mix.Volume.Float(), Is.EqualTo(250f));
            Assert.That(pools.Contents(grid, cell), Is.Null);
            var state = em.GetComponent<WGBasinGridComponent>(grid);
            pools.CollectRain(map.Grid, state, 1f);
            Assert.That(pools.Contents(grid, cell)?.Volume.Float(), Is.EqualTo(5f));
            pools.CollectRain(map.Grid, state, 0.5f);
            Assert.That(pools.Contents(grid, cell)?.Volume.Float(), Is.EqualTo(7.5f));
            Assert.That(pools.Contents(grid, covered), Is.Null);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DetachedBedKeepsItsShare()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var pools = server.System<WGBasinSystem>();
        var net = server.System<WGLiquidNetworkSystem>();
        var grid = map.Grid;
        var basin = new Tile(tiles["WGBasin"].TileId);
        await server.WaitAssertion(() =>
        {
            var before = net.ActiveChunks;
            maps.SetTile(grid, Vector2i.Zero, basin);
            maps.SetTile(grid, Vector2i.Right, basin);
            var cell = maps.GetTileRef(grid, grid.Comp, Vector2i.Zero);
            Assert.That(pools.TryPour(cell, new Solution("Water", 1400)), Is.True);
            var fragment = maps.CreateGridEntity(map.MapId);
            maps.SetTile(fragment, Vector2i.Right, basin);
            maps.SetTile(grid, Vector2i.Right, Tile.Empty);
            var split = new PostGridSplitEvent(grid, fragment);
            server.EntMan.EventBus.RaiseEvent(EventSource.Local, ref split);
            pools.Update(0f);
            Assert.That(pools.Contents(grid, Vector2i.Zero)?.Volume.Float(), Is.EqualTo(700f));
            Assert.That(pools.Contents(grid, Vector2i.Right), Is.Null);
            Assert.That(pools.Contents(fragment, Vector2i.Right)?.Volume.Float(), Is.EqualTo(700f));
            Assert.That(net.ActiveChunks, Is.EqualTo(before + 2));
            server.EntMan.DeleteEntity(fragment);
            Assert.That(net.ActiveChunks, Is.EqualTo(before + 1));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CurrentMovesOnceAndLeavesReplacementPoolAlone()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var scene = await pair.CreateTestMap();
        var grid = scene.Grid;
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var sea = server.System<WGSeaSpillSystem>();
        var pools = server.System<WGBasinSystem>();
        await server.WaitAssertion(() =>
        {
            for (var x = 0; x <= 8; x++)
            {
                var cell = new Vector2i(x, 0);
                maps.SetTile(grid, cell, new Tile(tiles["WGSea"].TileId));
                if (x != 8)
                    sea.Absorb(maps.GetTileRef(grid, grid.Comp, cell), new Solution("Blood", 25));
            }

            sea.Step();
            Assert.That(sea.At(grid, Vector2i.Zero), Is.Null);
            for (var x = 1; x <= 8; x++)
                Assert.That(sea.At(grid, new Vector2i(x, 0))?.Volume.Float(), Is.EqualTo(15f));

            var at = new Vector2i(8, 0);
            maps.SetTile(grid, at, new Tile(tiles["WGBasin"].TileId));
            pools.TryPour(maps.GetTileRef(grid, grid.Comp, at), new Solution("Water", 400));
            sea.Step();
            Assert.That(sea.At(grid, at), Is.Null);
            Assert.That(pools.Draw(grid, at, 400)?.Volume.Float(), Is.EqualTo(400));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LargeSplitBatchesLevelChangesAndPreservesFractions()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var scene = await pair.CreateTestMap();
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var pools = server.System<WGBasinSystem>();
        await server.WaitAssertion(() =>
        {
            var parent = scene.Grid;
            var part = maps.CreateGridEntity(scene.MapId);
            var cells = new List<(Vector2i, Tile)>();
            var removed = new List<(Vector2i, Tile)>();
            var bed = new Tile(tiles["WGBasin"].TileId);
            for (var x = 0; x < 32; x++)
            for (var y = 0; y < 32; y++)
            {
                cells.Add((new Vector2i(x, y), bed));
                removed.Add((new Vector2i(x, y), Tile.Empty));
            }
            maps.SetTiles(part.Owner, part.Comp, cells);
            cells.Add((Vector2i.Left, bed));
            maps.SetTiles(parent.Owner, parent.Comp, cells);
            var source = maps.GetTileRef(parent, parent.Comp, Vector2i.Zero);
            pools.TryPour(source, new Solution("Water", 512500));
            pools.TryPour(source, new Solution("Blood", 1));
            var water = server.System<WGLiquidSystem>();
            Assert.That(water.At(parent, Vector2i.Zero, bed).Depth, Is.EqualTo(0.5f));
            pools.Update(0f);
            Assert.That(water.At(parent, Vector2i.Zero, bed).Depth, Is.GreaterThan(0.5f));

            var before = water.OccupantQueries;
            water.Update(0f);
            Assert.That(water.OccupantQueries - before, Is.EqualTo(5), "Four full chunks and one extra cell");
            maps.SetTiles(parent.Owner, parent.Comp, removed);
            var split = new PostGridSplitEvent(parent, part);
            var start = System.Diagnostics.Stopwatch.GetTimestamp();
            server.EntMan.EventBus.RaiseEvent(EventSource.Local, ref split);
            TestContext.Out.WriteLine($"32x32 pool split {System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds:F2} ms");
            pools.Update(0f);
            var moved = pools.Contents(part, Vector2i.Zero)!;
            var kept = pools.Contents(parent, Vector2i.Left)!;
            Assert.That(moved.Volume.Float(), Is.EqualTo(512001f).Within(0.05f));
            Assert.That((moved.Volume + kept.Volume).Float(), Is.EqualTo(512501f));
            Assert.That((moved.GetTotalPrototypeQuantity("Blood") + kept.GetTotalPrototypeQuantity("Blood")).Float(), Is.EqualTo(1f));
        });
        await pair.CleanReturnAsync();
    }

    [TestCase("SpaceGlue")]
    [TestCase("SpaceLube")]
    public async Task RetainedSpillTransfersOnce(string reagent)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var grid = (await pair.CreateTestMap()).Grid;
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var spills = server.System<PuddleSystem>();
        await server.WaitAssertion(() =>
        {
            void Pour(Vector2i at, string floor)
            {
                maps.SetTile(grid.Owner, grid.Comp, at, new Tile(tiles[floor].TileId));
                var tile = maps.GetTileRef(grid.Owner, grid.Comp, at);
                spills.TrySpillAt(tile, new Solution(reagent, 10), out _, false);
                Assert.That(spills.TryGetPuddle(tile, out _), Is.False);
            }

            Pour(Vector2i.Zero, "WGBasin");
            Pour(Vector2i.Up, "WGSea");
            Assert.That(server.System<WGBasinSystem>().Contents(grid.Owner, Vector2i.Zero)?.Volume.Float(), Is.EqualTo(10f));
            Assert.That(server.System<WGSeaSpillSystem>().At(grid.Owner, Vector2i.Up)?.Volume.Float(), Is.EqualTo(10f));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RepeatedHullSplitsKeepWaterOnTheRightDeck()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var scene = await pair.CreateTestMap();
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var flood = server.System<WGFloodSystem>();
        var em = server.EntMan;
        await server.WaitAssertion(() =>
        {
            var ocean = em.EnsureComponent<WGOceanLayerComponent>(scene.MapUid);
            ocean.Submerged = true;
            var parent = scene.Grid;
            var floor = new Tile(tiles["FloorSteel"].TileId);
            for (var x = 0; x < 5; x++)
                maps.SetTile(parent, new Vector2i(x, 0), floor);
            flood.Wake(parent);
            for (var i = 0; i < 5; i++)
                flood.Step();
            ocean.Submerged = false;
            flood.Wake(parent);
            flood.Step();

            for (var x = 4; x > 0; x--)
            {
                var cell = new Vector2i(x, 0);
                var part = maps.CreateGridEntity(scene.MapId);
                maps.SetTile(part, cell, floor);
                maps.SetTile(parent, cell, Tile.Empty);
                var split = new PostGridSplitEvent(parent, part);
                em.EventBus.RaiseEvent(EventSource.Local, ref split);
                flood.Step();
                Assert.That(em.GetComponent<WGFloodComponent>(parent).Water.Count, Is.EqualTo(x));
                Assert.That(flood.Pump(part, cell, 2000)?.Volume.Float(), Is.EqualTo(1000f));
            }
            Assert.That(flood.Pump(parent, Vector2i.Zero, 2000)?.Volume.Float(), Is.EqualTo(1000f));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task BusyOceanStillDilutesAndCarriesScent()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var maps = server.System<SharedMapSystem>();
        var sea = server.System<WGSeaSpillSystem>();
        var water = new Tile(server.ResolveDependency<ITileDefinitionManager>()["WGSea"].TileId);
        await server.WaitAssertion(() =>
        {
            var cells = new List<(Vector2i, Tile)>();
            var dry = new Tile(server.ResolveDependency<ITileDefinitionManager>()["FloorSteel"].TileId);
            for (var y = 0; y <= 30; y++)
            for (var x = 0; x <= 62; x++)
                cells.Add((new Vector2i(x, y), (x | y) % 2 == 0 ? water : dry));
            var grid = map.Grid.Owner;
            maps.SetTiles(grid, map.Grid.Comp, cells);
            foreach (var (cell, floor) in cells)
            {
                if (floor.TypeId != water.TypeId)
                    continue;
                var tile = maps.GetTileRef(grid, map.Grid.Comp, cell);
                Assert.That(sea.Absorb(tile, new Solution("SpaceCleaner", 200)));
            }
            Assert.That(sea.Active, Is.EqualTo(512));
            var last = cells[^1].Item1;
            var origin = (Vector2) last + new Vector2(0.5f);
            Assert.That(sea.Bleed(grid, origin, Color.Red, 1f));
            Assert.That(sea.Scent(grid, origin), Is.EqualTo(origin));
            sea.Step();
            Assert.That(sea.At(grid, last)?.Volume.Float(), Is.EqualTo(190f));
            for (var i = 1; i < 20; i++)
                sea.Step();
            Assert.That(sea.Active, Is.Zero);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CurrentAndDilution()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var sea = server.System<WGSeaSpillSystem>();
        var spills = server.System<PuddleSystem>();
        var water = new Tile(tiles["WGSea"].TileId);
        await server.WaitAssertion(() =>
        {
            var edge = new Vector2i(15, 0);
            var next = edge + Vector2i.Right;
            var grid = map.Grid.Owner;
            var strip = new List<(Vector2i, Tile)>();
            for (var x = 0; x < 20; x++)
                strip.Add((new Vector2i(x, 0), water));
            maps.SetTiles(grid, map.Grid.Comp, strip);
            var tile = maps.GetTileRef(grid, map.Grid.Comp, edge);
            var start = sea.Diluted;
            spills.TrySpillAt(tile, new Solution("Blood", 300), out _, false);
            Assert.That(spills.TryGetPuddle(tile, out _), Is.False);
            Assert.That(sea.At(grid, edge)?.Volume.Float(), Is.EqualTo(200f));
            sea.Step();
            Assert.That(sea.At(grid, edge), Is.Null);
            Assert.That(sea.At(grid, next)?.Volume.Float(), Is.EqualTo(190f));
            server.EntMan.SpawnAttachedTo("WallReinforced", maps.GridTileToLocal(grid, map.Grid.Comp, next + Vector2i.Right));
            sea.Step();
            Assert.That(sea.At(grid, next)?.Volume.Float(), Is.EqualTo(180f));
            for (var i = 0; i < 18; i++)
                sea.Step();
            Assert.That(sea.Active, Is.Zero);
            Assert.That(sea.Diluted - start, Is.EqualTo(300d));
            Assert.That(server.EntMan.GetComponent<WGLiquidSurfaceComponent>(grid).Columns, Is.Empty);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OnlyTouchingPoolsChangeWhenASealCloses()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var scene = await pair.CreateTestMap();
        var grid = scene.Grid;
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var pools = server.System<WGBasinSystem>();
        await server.WaitAssertion(() =>
        {
            var bed = new Tile(tiles["WGBasin"].TileId);
            var deck = new Tile(tiles["FloorSteel"].TileId);
            var remote = new Vector2i(4, 0);
            var right = new Vector2i(2, 0);
            for (var i = 0; i < 7; i++)
                maps.SetTile(grid, new Vector2i(i, 0), i is 3 or 5 or 6 ? deck : bed);
            TileRef At(Vector2i at) => maps.GetTileRef(grid, grid.Comp, at);
            pools.TryPour(At(Vector2i.Zero), new Solution("Water", 900));
            pools.TryPour(At(remote), new Solution("Blood", 300));
            var original = pools.Contents(grid, remote);
            Assert.That(original, Is.Not.Null);
            maps.SetTile(grid, new Vector2i(6, 0), bed);
            Assert.That(pools.Pending, Is.Zero);

            var wall = server.EntMan.SpawnAttachedTo("WallReinforced", maps.GridTileToLocal(grid, grid.Comp, Vector2i.Right));
            pools.Update(0f);
            Assert.That(pools.Contents(grid, remote), Is.SameAs(original));
            Assert.That(pools.Draw(grid, right, 900)!.Volume.Float(), Is.EqualTo(450f));
            Assert.That(pools.Contents(grid, Vector2i.Zero)!.Volume.Float(), Is.EqualTo(450f));
            Assert.That(pools.TryPour(At(Vector2i.Right), new Solution("Water", 10)), Is.False);
            server.EntMan.DeleteEntity(wall);
            pools.Update(0f);
            Assert.That(pools.Draw(grid, right, 900)!.Volume.Float(), Is.EqualTo(450f));
            Assert.That(pools.Contents(grid, remote), Is.SameAs(original));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FloodCoversPoolUntilDrained()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var scene = await pair.CreateTestMap();
        var grid = scene.Grid;
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var pools = server.System<WGBasinSystem>();
        var flood = server.System<WGFloodSystem>();
        var water = server.System<WGLiquidSystem>();
        await server.WaitAssertion(() =>
        {
            var at = Vector2i.Zero;
            var bed = new Tile(tiles["WGBasin"].TileId);
            var cells = new List<(Vector2i, Tile)>();
            for (var x = 0; x < 24; x++)
            for (var y = 0; y < 24; y++)
                cells.Add((new Vector2i(x, y), bed));
            maps.SetTiles(grid.Owner, grid.Comp, cells);
            var tile = maps.GetTileRef(grid, grid.Comp, at);
            var last = FixedPoint2.FromCents(1);
            pools.TryPour(tile, new Solution("Water", last));
            Assert.That(pools.Draw(grid, at, 1)?.Volume, Is.EqualTo(last));

            pools.TryPour(tile, new Solution("Blood", 57600));
            server.EntMan.EnsureComponent<WGOceanLayerComponent>(scene.MapUid).Submerged = true;
            flood.Wake(grid);
            for (var i = 0; i < 70; i++)
                flood.Step();
            Assert.That(water.At(grid, at, bed).Flood, Is.True);
            Assert.That(pools.Draw(grid, at, 1), Is.Null);
            pools.TryPour(tile, new Solution("Blood", 57600));
            pools.Update(0f);
            Assert.That(water.At(grid, at, bed).Flood, Is.True);
            Assert.That(flood.Pump(grid, at, 1000)!.Volume.Float(), Is.EqualTo(1000f));
            Assert.That(water.At(grid, at, bed).Depth, Is.EqualTo(0.2f).Within(0.0001f));
            Assert.That(pools.Draw(grid, at, 115200)!.GetTotalPrototypeQuantity("Blood").Float(), Is.EqualTo(115200f));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FillSplitJoinAndDrain()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var pools = server.System<WGBasinSystem>();
        var spills = server.System<PuddleSystem>();
        var water = server.System<WGLiquidSystem>();
        var corner = new Vector2i(1, 1);
        var far = new Vector2i(3, 3);
        var floor = new Tile(tiles["FloorSteel"].TileId);
        var basin = new Tile(tiles["WGBasin"].TileId);
        TileRef At(Vector2i at) => maps.GetTileRef(map.Grid.Owner, map.Grid.Comp, at);
        await server.WaitAssertion(() =>
        {
            var patch = new List<(Vector2i, Tile)>();
            for (var x = 0; x < 5; x++)
            for (var y = 0; y < 5; y++)
                patch.Add((new Vector2i(x, y), x is > 0 and < 4 && y is > 0 and < 4 ? basin : floor));
            maps.SetTiles(map.Grid.Owner, map.Grid.Comp, patch);
            var input = new Solution("Water", 4500) { Temperature = 301f };
            Assert.That(spills.TrySpillAt(At(corner), input, out var puddleId, false), Is.False);
            Assert.That(puddleId, Is.EqualTo(EntityUid.Invalid));
            Assert.That(spills.TryGetPuddle(At(corner), out _), Is.False);
            Assert.That(water.At(map.Grid, far, basin).Depth, Is.EqualTo(0.5f));
            var mix = pools.Contents(map.Grid, far);
            Assert.That(mix, Is.SameAs(pools.Contents(map.Grid, corner)));
            Assert.That(mix!.Temperature, Is.EqualTo(301f).Within(0.01));
            var tint = water.At(map.Grid, far, basin).Tint;
            spills.TrySpillAt(At(corner), new Solution("Blood", 900), out _, false);
            Assert.That(water.At(map.Grid, far, basin).Tint, Is.Not.EqualTo(tint));
            var sample = pools.Draw(map.Grid, far, 900);
            Assert.That(sample!.GetTotalPrototypeQuantity("Blood").Float(), Is.EqualTo(150f));
            Assert.That(mix.Volume.Float(), Is.EqualTo(4500f));
            for (var y = 1; y <= 3; y++)
                maps.SetTile(map.Grid, new Vector2i(2, y), floor);
        });
        await server.WaitRunTicks(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(pools.Contents(map.Grid, corner), Is.Not.SameAs(pools.Contents(map.Grid, far)));
            Assert.That(pools.Contents(map.Grid, corner)!.Volume.Float(), Is.EqualTo(2250f));
            Assert.That(pools.Contents(map.Grid, far)!.Volume.Float(), Is.EqualTo(2250f));
            for (var y = 1; y <= 3; y++)
                maps.SetTile(map.Grid, new Vector2i(2, y), basin);
        });
        await server.WaitRunTicks(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(pools.Contents(map.Grid, corner)!.Volume.Float(), Is.EqualTo(4500f));
            spills.TrySpillAt(At(far), new Solution("Water", 6010), out _, false);
            Assert.That(pools.Contents(map.Grid, far)!.Volume.Float(), Is.EqualTo(9000f));
            var overflow = FixedPoint2.Zero;
            for (var x = 0; x < 5; x++)
            for (var y = 0; y < 5; y++)
            {
                if (spills.TryGetPuddle(At(new Vector2i(x, y)), out var puddle))
                    overflow += spills.CurrentVolume(puddle);
            }
            Assert.That(overflow.Float(), Is.EqualTo(1510f));
            Assert.That(pools.Draw(map.Grid, far, 10000)!.Volume.Float(), Is.EqualTo(9000f));
            Assert.That(pools.Draw(map.Grid, corner, 1), Is.Null);
            Assert.That(water.At(map.Grid, far, basin).Depth, Is.Zero);
            spills.TrySpillAt(At(corner), new Solution("Water", 250), out _, false);
            Assert.That(pools.Draw(map.Grid, far, 250)!.Volume.Float(), Is.EqualTo(250f));
        });
        await pair.CleanReturnAsync();
    }
}
