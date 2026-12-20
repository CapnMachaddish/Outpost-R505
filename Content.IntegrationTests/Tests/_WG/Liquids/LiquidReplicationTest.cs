#nullable enable
using System;
using System.Linq;
using System.Numerics;
using Robust.Shared.Serialization;
using Robust.Client.Graphics;
using Robust.Shared.Timing;
using WGLiquidVisualsSystem = Content.Client._WG.Liquids.WGLiquidVisualsSystem;
using WGLiquidImmersionSystem = Content.Client._WG.Liquids.WGLiquidImmersionSystem;
using Content.IntegrationTests.Pair;
using Content.Shared.CCVar;
using Robust.Shared.Audio.Components;
using Robust.Shared.Configuration;
using Content.Server._WG.BloodTrail;
using Content.Server._WG.Liquids;
using Content.Shared._WG.Liquids;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Robust.Client.GameObjects;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Gravity;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Liquids;

/// <summary>A late arrival sees an existing pool and its final removal.</summary>
[TestFixture]
[TestOf(typeof(WGLiquidNetworkSystem))]
public sealed class LiquidReplicationTest
{
    [Test]
    public async Task ProjectorGaugeTracksRefill()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var scene = await pair.CreateTestMap();
        var em = server.EntMan;
        var solutions = server.System<SharedSolutionContainerSystem>();
        var gun = EntityUid.Invalid;
        var viewer = EntityUid.Invalid;
        var expected = Color.White;
        await server.WaitPost(() =>
        {
            viewer = em.SpawnAttachedTo("MobHuman", scene.GridCoords);
            gun = em.SpawnAttachedTo("WGChemicalProjectorMilitary", scene.GridCoords);
        });
        await pair.RunTicksSync(3);
        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, viewer));
        await pair.RunTicksSync(15);
        var net = em.GetNetEntity(gun);
        void Check(string? fill)
        {
            var uid = client.EntMan.GetEntity(net);
            var sprite = client.EntMan.GetComponent<SpriteComponent>(uid);
            var sprites = client.System<SpriteSystem>();
            Assert.That(sprites.LayerGetRsiState((uid, sprite), 0).Name, Is.EqualTo("military"));
            Assert.That(sprites.LayerMapTryGet((uid, sprite), SolutionContainerLayers.Fill, out var index, false));
            Assert.That(sprite[index].Visible, Is.EqualTo(fill != null));
            if (fill == null)
                return;
            Assert.That(sprites.LayerGetRsiState((uid, sprite), index).Name, Is.EqualTo(fill));
            Assert.That(sprite[index].Color, Is.EqualTo(expected));
        }

        var proto = server.ResolveDependency<Robust.Shared.Prototypes.IPrototypeManager>();
        await server.WaitPost(() => expected = new Solution("SulfuricAcid", 100).GetColor(proto));
        await client.WaitAssertion(() => Check("fill-4"));
        await server.WaitAssertion(() =>
        {
            Assert.That(solutions.TryGetSolution(gun, "chamber", out var chamber, out _));
            solutions.SplitSolution(chamber!.Value, 100);
        });
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() => Check(null));
        await server.WaitAssertion(() =>
        {
            Assert.That(solutions.TryGetSolution(gun, "chamber", out var chamber, out _));
            var mix = new Solution("Water", 50);
            expected = mix.GetColor(proto);
            solutions.TryAddSolution(chamber!.Value, mix);
        });
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() => Check("fill-2"));
        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, null));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SeatedListenerHearsFloodAndRecovery()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var grid = (await pair.CreateTestMap()).Grid;
        var maps = server.System<SharedMapSystem>();
        var em = server.EntMan;
        var passenger = EntityUid.Invalid;
        await server.WaitAssertion(() =>
        {
            GroundCover.GroundCoverTest.LayOpenGround(pair, grid);
            var gravity = em.EnsureComponent<GravityComponent>(grid);
            gravity.Enabled = gravity.Inherent = true;
            em.Dirty(grid, gravity);
            var pos = maps.GridTileToLocal(grid, grid.Comp, Vector2i.Zero);
            var chair = em.SpawnAttachedTo("ChairWood", pos);
            passenger = em.SpawnAttachedTo("MobHuman", pos);
            Assert.That(server.System<Content.Shared.Buckle.SharedBuckleSystem>().TryBuckle(passenger, passenger, chair));
            server.System<WGLiquidSystem>().SetColumn(grid, Vector2i.Zero, new WGLiquidColumn(1f, 1f, Color.Blue, false));
        });
        await pair.RunTicksSync(3);
        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, passenger));
        await pair.RunTicksSync(pair.SecondsToTicks(1));
        var viewer = client.EntMan.GetEntity(em.GetNetEntity(passenger));
        await client.WaitAssertion(() =>
        {
            var listener = client.System<WGLiquidImmersionSystem>();
            Assert.That(listener.Sample(viewer).Submerged, Is.Positive);
            Assert.That(listener.SurfOcclusion, Is.Positive);
        });
        await server.WaitPost(() => server.System<WGLiquidSystem>().SetColumn(grid, Vector2i.Zero, default));
        await pair.RunTicksSync(pair.SecondsToTicks(1));
        await client.WaitAssertion(() => Assert.That(client.System<WGLiquidImmersionSystem>().SurfOcclusion, Is.Zero));
        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, null));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CoastAndSeabedShareOneLocalLoop()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var scene = await pair.CreateTestMap();
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var cfg = client.ResolveDependency<IConfigurationManager>();
        var volume = 0f;
        var grid = scene.Grid;
        var cell = Vector2i.Zero;
        EntityUid diver = default;
        void Lay(string id) => maps.SetTile(grid, cell, new Tile(tiles[id].TileId));

        await client.WaitPost(() =>
        {
            volume = cfg.GetCVar(CCVars.AmbienceVolume);
            cfg.SetCVar(CCVars.AmbienceVolume, 1f);
        });
        await server.WaitPost(() =>
        {
            GroundCover.GroundCoverTest.LayOpenGround(pair, grid);
            Lay("WGBeachSand");
            var gravity = server.EntMan.EnsureComponent<GravityComponent>(grid);
            gravity.Enabled = gravity.Inherent = true;
            server.EntMan.Dirty(grid, gravity);
            diver = server.EntMan.SpawnAttachedTo("MobHuman", maps.GridTileToLocal(grid, grid.Comp, cell));
        });
        await pair.RunTicksSync(3);
        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, diver));
        await pair.RunTicksSync(pair.SecondsToTicks(1));
        var viewer = client.EntMan.GetEntity(server.EntMan.GetNetEntity(diver));
        EntityUid? loop = null;
        void Check(float depth, bool beach = false, bool dry = false)
        {
            var listener = client.System<WGLiquidImmersionSystem>();
            var view = listener.Sample(viewer);
            var visuals = client.System<Content.Client._WG.Liquids.WGLiquidNetworkSystem>();
            var owner = client.EntMan.GetComponent<TransformComponent>(viewer).GridUid!.Value;
            var localGrid = client.EntMan.GetComponent<Robust.Shared.Map.Components.MapGridComponent>(owner);
            Assert.That(visuals.HasSurface((owner, localGrid), Vector2i.Zero), Is.EqualTo(!dry));
            Assert.That(view.Beach, Is.EqualTo(beach));
            Assert.That(view.Submerged, Is.EqualTo(depth));
            Assert.That(view.Darkness, Is.EqualTo(depth / 8f));
            var clips = client.EntMan.EntityQueryEnumerator<AudioComponent>();
            var count = 0;
            while (clips.MoveNext(out var uid, out var clip))
            {
                if (clip.FileName != "/Audio/_CE/Ambience/water.ogg")
                    continue;
                loop ??= uid;
                Assert.That(uid, Is.EqualTo(loop.Value));
                // HeadlessAudioManager shares one DummyAudioSource between every clip.
                Assert.That(listener.SurfOcclusion, Is.EqualTo(depth > 0f ? 6f : 0f));
                count++;
            }
            Assert.That(count, Is.EqualTo(dry ? 0 : 1));
        }

        await client.WaitAssertion(() => Check(0f, beach: true));
        await server.WaitPost(() => Lay("WGSeaShallows"));
        await pair.RunTicksSync(pair.SecondsToTicks(1));
        await client.WaitAssertion(() => Check(0f));
        await server.WaitPost(() =>
        {
            server.EntMan.EnsureComponent<WGSwimBelowComponent>(grid);
            Lay("WGChannelBed");
        });
        await pair.RunTicksSync(pair.SecondsToTicks(1));
        await client.WaitAssertion(() => Check(3f));
        NetEntity borg = default;
        await server.WaitPost(() =>
        {
            var uid = server.EntMan.SpawnAttachedTo("BorgChassisSelectable", maps.GridTileToLocal(grid, grid.Comp, cell));
            borg = server.EntMan.GetNetEntity(uid);
        });
        await pair.RunTicksSync(5);
        await client.WaitAssertion(() =>
        {
            var listener = client.System<WGLiquidImmersionSystem>();
            Assert.That(listener.Sample(viewer).Bubbles, Is.Positive);
            var submergedBorg = listener.Sample(client.EntMan.GetEntity(borg));
            Assert.That(submergedBorg.Submerged, Is.EqualTo(3f));
            Assert.That(submergedBorg.Bubbles, Is.Zero);
        });
        await server.WaitPost(() => Lay("WGTrenchBed"));
        await pair.RunTicksSync(pair.SecondsToTicks(1));
        await client.WaitAssertion(() => Check(8f));
        await server.WaitPost(() =>
        {
            server.EntMan.RemoveComponent<WGSwimBelowComponent>(grid);
            Lay("FloorSteel");
        });
        await pair.RunTicksSync(pair.SecondsToTicks(2));
        await client.WaitAssertion(() => Check(0f, dry: true));
        loop = null;
        await server.WaitPost(() => Lay("WGSeaShallows"));
        await pair.RunTicksSync(pair.SecondsToTicks(1));
        await client.WaitAssertion(() => Check(0f));
        await client.WaitPost(() => cfg.SetCVar(CCVars.AmbienceVolume, volume));
        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, null));
        await pair.CleanReturnAsync();
    }

    /// <summary>Rinses share a plume per cell, never a new dose, even under a burst of simultaneous washes.</summary>
    [Test]
    public async Task RinseDispersal()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var grid = (await pair.CreateTestMap()).Grid;
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var em = server.EntMan;
        var coats = server.System<WGCoatingSystem>();
        var sea = server.System<WGSeaSpillSystem>();
        var pools = server.System<WGBasinSystem>();
        var cell = Vector2i.Zero;
        var overlay = client.ResolveDependency<IOverlayManager>().GetOverlay<Content.Client._WG.Liquids.WGSplashOverlay>();
        EntityCoordinates Pos(Vector2i at) => maps.GridTileToLocal(grid, grid.Comp, at);
        EntityUid swimmer = default;
        await server.WaitAssertion(() =>
        {
            GroundCover.GroundCoverTest.LayOpenGround(pair, grid);
            maps.SetTile(grid, cell, new Tile(tiles["WGBasin"].TileId));
            var gravity = em.EnsureComponent<GravityComponent>(grid);
            gravity.Enabled = gravity.Inherent = true;
            em.Dirty(grid, gravity);
            Assert.That(pools.TryPour(maps.GetTileRef(grid, grid.Comp, cell), new Solution("Water", 1000)));
            swimmer = em.SpawnAttachedTo("MobHuman", Pos(cell));
        });
        await pair.RunTicksSync(3);
        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, swimmer));
        await pair.RunTicksSync(pair.SecondsToTicks(1));
        var local = client.EntMan.GetEntity(em.GetNetEntity(grid));
        await server.WaitAssertion(() =>
        {
            var suit = em.SpawnAttachedTo("ClothingOuterCoatLab", Pos(cell));
            var inv = server.System<Content.Shared.Inventory.InventorySystem>();
            Assert.That(inv.TryEquip(swimmer, suit, "outerClothing", silent: true, force: true));
            var gloves = em.SpawnAttachedTo("ClothingHandsGlovesColorBlack", Pos(cell));
            Assert.That(inv.TryEquip(swimmer, gloves, "gloves", silent: true, force: true));
            coats.Stain(swimmer, Color.Red, WGFinish.Blood, 0.1f);
            coats.Stain(gloves, Color.Blue, WGFinish.Oil, 0.3f);
            coats.Stain(em.SpawnAttachedTo("Crowbar", Pos(cell)), Color.White, WGFinish.Water, 1f);
            coats.UpdateExposed();
            Assert.That(em.HasComponent<WGCoatingComponent>(swimmer), Is.False);
            Assert.That(em.HasComponent<WGCoatingComponent>(suit), Is.False);
            Assert.That(em.HasComponent<WGCoatingComponent>(gloves), Is.False);
            Assert.That(pools.Contents(grid, cell)!.GetTotalPrototypeQuantity("Water").Float(), Is.EqualTo(1000f));
            Assert.That(sea.At(grid, cell), Is.Null);
            Assert.That(sea.Scent(grid, Vector2.Zero), Is.Null);
        });
        await pair.RunTicksSync(pair.SecondsToTicks(1));
        await client.WaitAssertion(() =>
        {
            var puff = overlay.Plumes.Single(p => p.Grid == local).Puff;
            Assert.That(puff.Origin.Floored(), Is.EqualTo(cell));
            Assert.That(puff.Flow, Is.EqualTo(Vector2.Zero));
            Assert.That(puff.Tint.R, Is.EqualTo(0.25f).Within(0.01f));
            Assert.That(puff.Tint.B, Is.EqualTo(0.75f).Within(0.01f));
            Assert.That(puff.Strength, Is.EqualTo(0.58f).Within(0.01f));
        });

        // Acid washed from a detached item must never become a second chemical exposure.
        Color acid = default;
        await server.WaitAssertion(() =>
        {
            var tool = em.SpawnAttachedTo("Crowbar", Pos(cell));
            server.System<ReactiveSystem>().DoEntityReaction(tool,
                new Solution("FluorosulfuricAcid", 5), ReactionMethod.Touch);
            acid = em.GetComponent<WGAcidFilmComponent>(tool).Mark.Tint;
            coats.UpdateExposed();
            Assert.That(em.HasComponent<WGAcidFilmComponent>(tool), Is.False);
            var mix = pools.Contents(grid, cell)!;
            Assert.That(mix.Volume.Float(), Is.EqualTo(1000f));
            Assert.That(mix.GetTotalPrototypeQuantity("FluorosulfuricAcid").Float(), Is.Zero);
        });
        await pair.RunTicksSync(pair.SecondsToTicks(1));
        await client.WaitAssertion(() =>
        {
            var puffs = overlay.Plumes.Where(p => p.Grid == local).ToArray();
            Assert.That(puffs, Has.Length.EqualTo(2));
            Assert.That(puffs.Last().Puff.Tint, Is.EqualTo(acid));
        });

        await server.WaitAssertion(() =>
        {
            var tools = new EntityUid[128];
            for (var i = 0; i < tools.Length; i++)
            {
                var at = new Vector2i(1 + i % 4, i / 4 % 4);
                if (i < 16)
                    maps.SetTile(grid, at, new Tile(tiles["WGSea"].TileId));
                tools[i] = em.SpawnAttachedTo("Crowbar", Pos(at));
                coats.Stain(tools[i], Color.Yellow, (i / 16 % 3) switch
                {
                    0 => WGFinish.Alcohol,
                    1 => WGFinish.Spatter,
                    _ => WGFinish.Stain,
                }, 0.2f);
            }
            var created = 0;
            void Spawned(Entity<MetaDataComponent> ent) => created++;
            em.EntityInitialized += Spawned;
            try
            {
                var allocated = GC.GetAllocatedBytesForCurrentThread();
                var start = System.Diagnostics.Stopwatch.GetTimestamp();
                coats.UpdateExposed();
                var elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(start);
                var bytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
                TestContext.Out.WriteLine($"128 rinses, {elapsed.TotalMilliseconds:F3} ms, {bytes} B on server thread, {created} entities.");
            }
            finally
            {
                em.EntityInitialized -= Spawned;
            }
            Assert.That(created, Is.Zero);
            Assert.That(tools.Any(uid => em.HasComponent<WGCoatingComponent>(uid)), Is.False);
            Assert.That(sea.Active, Is.Zero);
        });
        await pair.RunTicksSync(pair.SecondsToTicks(1));
        await client.WaitAssertion(() =>
        {
            var burst = overlay.Plumes.Where(p => p.Grid == local && p.Puff.Origin.Floored() != cell).ToArray();
            Assert.That(burst, Has.Length.EqualTo(8));
            Assert.That(burst.Select(p => p.Puff.Origin.Floored()).Distinct().Count(), Is.EqualTo(8));
            using var stream = new System.IO.MemoryStream();
            var serializer = client.ResolveDependency<IRobustSerializer>();
            foreach (var (_, puff, _) in burst)
            {
                Assert.That(puff.Flow.Length(), Is.EqualTo(1f).Within(0.01f));
                Assert.That(puff.Tint, Is.EqualTo(Color.Yellow));
                serializer.Serialize(stream, puff);
            }
            TestContext.Out.WriteLine($"Rinse burst sent {burst.Length} events, {stream.Length} B serialized before transport.");
        });
        // A coloured puddle can leave only footprints, without a corresponding clothing stain.
        await server.WaitAssertion(() =>
        {
            maps.SetTile(grid, Vector2i.Left, new Tile(tiles["WGSeaShallows"].TileId));
            coats.WetSoles(swimmer, new Solution("SpaceLube", 5), 5);
            server.System<FootPrintsSystem>().Stain(swimmer, Color.Green);
            server.System<SharedTransformSystem>().SetCoordinates(swimmer, Pos(Vector2i.Left));
        });
        await pair.RunTicksSync(pair.SecondsToTicks(1));
        await client.WaitAssertion(() =>
        {
            var trace = overlay.Plumes.Single(p => p.Grid == local && p.Puff.Origin.Floored() == Vector2i.Left);
            Assert.That(trace.Puff.Tint, Is.EqualTo(Color.Green));
            Assert.That(trace.Puff.Flow, Is.EqualTo(Vector2.Zero));
        });
        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, null));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LooseObjectsEnterAndLeavePools()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var grid = map.Grid;
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var water = server.System<WGLiquidSystem>();
        var transform = server.System<SharedTransformSystem>();
        EntityUid user = default, tool = default, plank = default;
        var pool = maps.GridTileToLocal(grid, grid.Comp, Vector2i.Zero);
        var deck = maps.GridTileToLocal(grid, grid.Comp, Vector2i.Right);
        await server.WaitPost(() =>
        {
            GroundCover.GroundCoverTest.LayOpenGround(pair, grid);
            maps.SetTile(grid, Vector2i.Zero, new Tile(tiles["WGBasin"].TileId));
            var gravity = server.EntMan.EnsureComponent<GravityComponent>(grid);
            gravity.Enabled = gravity.Inherent = true;
            server.EntMan.Dirty(grid, gravity);
            user = server.EntMan.SpawnAttachedTo("MobHuman", deck);
            plank = server.EntMan.SpawnAttachedTo("MaterialWoodPlank1", pool);
            tool = server.EntMan.SpawnAttachedTo("Crowbar", deck);
            water.SetColumn(grid, Vector2i.Zero, new WGLiquidColumn(1f, 0f, Color.Yellow, false));
            server.PlayerMan.SetAttachedEntity(pair.Player!, user);
        });
        await pair.RunTicksSync(pair.SecondsToTicks(1));
        var wood = client.EntMan.GetEntity(server.EntMan.GetNetEntity(plank));
        var iron = client.EntMan.GetEntity(server.EntMan.GetNetEntity(tool));
        async Task Check(bool wetWood, bool wetIron)
        {
            await pair.RunTicksSync(12);
            await client.WaitAssertion(() =>
            {
                client.System<WGLiquidVisualsSystem>().FrameUpdate(0f);
                client.System<Content.Client._Mono.Tiles.TileEntityShaderSystem>().FrameUpdate(0f);
                var sprites = client.System<SpriteSystem>();
                Assert.That(client.System<WGLiquidSystem>().Floats(wood), Is.True);
                Assert.That(client.System<WGLiquidSystem>().Floats(iron), Is.False);
                Assert.That(sprites.HasPostShader(wood, "TileEntityShader"), Is.EqualTo(wetWood));
                Assert.That(sprites.HasPostShader(iron, "TileEntityShader"), Is.EqualTo(wetIron));
                Assert.That(client.EntMan.HasComponent<Content.Shared._Mono.Tiles.TileShaderTargetComponent>(iron), Is.EqualTo(wetIron));
            });
        }
        await Check(true, false);
        await server.WaitPost(() => server.System<Content.Shared.Throwing.ThrowingSystem>()
            .TryThrow(tool, -Vector2.UnitX, 2f, compensateFriction: true));
        await pair.RunTicksSync(pair.SecondsToTicks(1));
        await server.WaitAssertion(() => Assert.That(water.Contact(tool).Depth, Is.EqualTo(1f)));
        await Check(true, true);
        await server.WaitPost(() => transform.SetCoordinates(tool, deck));
        await Check(true, false);
        await server.WaitPost(() => water.SetColumn(grid, Vector2i.Zero, new WGLiquidColumn(1f, 0f, Color.Yellow, false, Frozen: true)));
        await Check(false, false);
        await server.WaitPost(() => water.SetColumn(grid, Vector2i.Zero, new WGLiquidColumn(1f, 0f, Color.Yellow, false)));
        await Check(true, false);
        await server.WaitPost(() => water.SetColumn(grid, Vector2i.Zero, default));
        await Check(false, false);
        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, null));
        await pair.CleanReturnAsync();
    }

    [Test]
    public void SplashSizeRespondsToSpeedSizeAndDepth()
    {
        var dropped = WGLiquidVisualsSystem.ImpactSize(Vector2.One, 0f, 1f);
        Assert.That(WGLiquidVisualsSystem.ImpactSize(Vector2.One, 7f, 1f), Is.GreaterThan(dropped));
        Assert.That(WGLiquidVisualsSystem.ImpactSize(Vector2.One * 2f, 0f, 1f), Is.GreaterThan(dropped));
        Assert.That(WGLiquidVisualsSystem.ImpactSize(Vector2.One, 0f, 0.1f), Is.LessThan(dropped));
    }

    [Test]
    public async Task FilledBeforeJoining()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var pools = server.System<WGBasinSystem>();
        var net = server.System<WGLiquidNetworkSystem>();
        var grid = map.Grid.Owner;
        var cell = Vector2i.Zero;
        var basin = new Tile(tiles["WGBasin"].TileId);
        EntityUid mob = default;
        await server.WaitAssertion(() =>
        {
            Content.IntegrationTests.Tests._WG.GroundCover.GroundCoverTest.LayOpenGround(pair, map.Grid);
            maps.SetTile(grid, map.Grid.Comp, cell, basin);
            var gravity = server.EntMan.EnsureComponent<GravityComponent>(grid);
            gravity.Enabled = true;
            gravity.Inherent = true;
            server.EntMan.Dirty(grid, gravity);
            var at = maps.GetTileRef(grid, map.Grid.Comp, cell);
            for (var n = 0; n < 8; n++)
            {
                pools.TryPour(at, new Solution("Water", 400));
                Assert.That(pools.Draw(grid, cell, 400)?.Volume.Float(), Is.EqualTo(400));
            }
            Assert.That(net.ActiveChunks, Is.Zero);
            pools.TryPour(at, new Solution("Water", 750));
            mob = server.EntMan.SpawnAttachedTo("MobHuman", maps.GridTileToLocal(grid, map.Grid.Comp, cell));
        });
        await pair.RunTicksSync(3);
        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, mob));
        await pair.RunTicksSync(pair.SecondsToTicks(2));
        var local = client.EntMan.GetEntity(server.EntMan.GetNetEntity(grid));
        var swimmer = client.EntMan.GetEntity(server.EntMan.GetNetEntity(mob));
        await client.WaitAssertion(() =>
        {
            var water = client.System<WGLiquidSystem>();
            var visuals = client.System<Content.Client._WG.Liquids.WGLiquidNetworkSystem>();
            var mapGrid = client.EntMan.GetComponent<Robust.Shared.Map.Components.MapGridComponent>(local);
            Assert.That(visuals.HasSurface((local, mapGrid), Content.Shared._WG.GroundCover.WGSnowCover.ChunkOf(cell)), Is.True);
            Assert.That(water.At(local, cell, basin).Depth, Is.EqualTo(0.75f));
            var transform = client.EntMan.GetComponent<TransformComponent>(swimmer);
            Assert.That(transform.ParentUid, Is.EqualTo(local));
            Assert.That(transform.LocalPosition.Floored(), Is.EqualTo(cell));
            Assert.That(client.System<SharedGravitySystem>().IsWeightless(swimmer), Is.False);
            Assert.That(water.Contact(swimmer).Depth, Is.EqualTo(0.75f));
            var view = client.System<WGLiquidImmersionSystem>().Sample(swimmer);
            Assert.That(view.Feet, Is.EqualTo(0.75f));
            Assert.That(view.Sea, Is.False);
            Assert.That(view.Submerged, Is.Zero);
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(pools.Draw(grid, cell, 750)?.Volume.Float(), Is.EqualTo(750));
            Assert.That(net.ActiveChunks, Is.Zero);
        });
        await pair.RunTicksSync(pair.SecondsToTicks(1));
        await client.WaitAssertion(() =>
        {
            Assert.That(client.System<WGLiquidSystem>().Contact(swimmer).Depth, Is.Zero);
            var visuals = client.System<Content.Client._WG.Liquids.WGLiquidNetworkSystem>();
            var mapGrid = client.EntMan.GetComponent<Robust.Shared.Map.Components.MapGridComponent>(local);
            Assert.That(visuals.HasSurface((local, mapGrid), Content.Shared._WG.GroundCover.WGSnowCover.ChunkOf(cell)), Is.False);
        });
        // A deep pool leaves a short trail in the replicated liquid colour only after exiting.
        var overlay = client.ResolveDependency<IOverlayManager>().GetOverlay<Content.Client._WG.Liquids.WGSplashOverlay>();
        var timing = client.ResolveDependency<IGameTiming>();
        async Task CheckDrips(bool expected, int seconds = 1)
        {
            await pair.RunTicksSync(pair.SecondsToTicks(seconds));
            await client.WaitAssertion(() =>
            {
                client.System<Content.Client._WG.Liquids.WGCoatingVisualsSystem>().FrameUpdate(0f);
                Assert.That(overlay.Drops.Any(drop => drop.Grid == local && drop.Tint == Color.Yellow &&
                    drop.Born > timing.CurTime - TimeSpan.FromSeconds(1)), Is.EqualTo(expected));
            });
        }

        await server.WaitPost(() => server.System<WGLiquidSystem>().SetColumn(map.Grid, cell,
            new WGLiquidColumn(1f, 0, Color.Yellow, false)));
        await CheckDrips(false);
        await server.WaitPost(() => server.System<WGLiquidSystem>().SetColumn(map.Grid, cell, default));
        await CheckDrips(true);
        await CheckDrips(false, 10);

        // Use every possible byte index, then replace the chunk with two equal columns.
        var chunk = new Vector2i(-1, 0);
        Vector2i Position(int i) => Content.Shared._WG.GroundCover.WGSnowCover.TileAt(chunk, (byte) i);
        WGLiquidColumn Column(int i) => new((i + 1) / 256f, 0, Color.Blue, false, Frozen: i % 2 == 0);
        await server.WaitPost(() =>
        {
            var water = server.System<WGLiquidSystem>();
            for (var i = 0; i < 256; i++)
                water.SetColumn(map.Grid, Position(i), Column(i));
        });
        await pair.RunTicksSync(pair.SecondsToTicks(1));
        await client.WaitAssertion(() =>
        {
            var water = client.System<WGLiquidSystem>();
            for (var i = 0; i < 256; i++)
                Assert.That(water.At(local, Position(i), basin), Is.EqualTo(Column(i)));
        });
        await server.WaitPost(() =>
        {
            var water = server.System<WGLiquidSystem>();
            for (var i = 0; i < 256; i++)
                water.SetColumn(map.Grid, Position(i), i is 0 or 255 ? Column(7) : default);
        });
        await pair.RunTicksSync(pair.SecondsToTicks(1));
        await client.WaitAssertion(() =>
        {
            var water = client.System<WGLiquidSystem>();
            Assert.That(water.At(local, Position(0), basin), Is.EqualTo(Column(7)));
            Assert.That(water.At(local, Position(255), basin), Is.EqualTo(Column(7)));
            Assert.That(water.HasColumn(local, Position(7)), Is.False);
        });
        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, null));
        await pair.CleanReturnAsync();
    }
}
