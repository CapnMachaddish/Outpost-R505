#nullable enable
using System.Collections.Generic;
using System.Numerics;
using System.Linq;
using Moq;
using Robust.Client.Graphics;
using Content.IntegrationTests.Tests._WG.Planets;
using Content.Server._WG.Foraging;
using Content.Server._WG.Liquids;
using Content.Server._WG.PlanetComms;
using Content.Server._WG.PlanetPois;
using Content.Server.Construction;
using Content.Shared._FarHorizons.StarSystem.Prototypes;
using Content.Server._WG.Planets;
using Content.Server.Body.Systems;
using Content.Server.Parallax;
using Content.Server.Power.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared._WG.Liquids;
using Content.Shared._WG.Planets;
using Content.Shared._WG.PixelShift;
using Content.Shared.Atmos;
using Content.Shared.Actions;
using Robust.Shared.Timing;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Maps;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Gravity;
using Content.Shared.Inventory;
using Content.Shared.Movement.Components;
using Content.Shared.Throwing;
using Content.Shared.Parallax.Biomes;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Liquids;

/// <summary>Surface generation, diving and the return trip on a real planet stack.</summary>
[TestFixture]
[TestOf(typeof(WGOceanSystem))]
public sealed class OceanTest
{
    private static readonly ProtoId<BiomeTemplatePrototype> Islands = "WGArchipelago";
    private static readonly ProtoId<WGPlanetSurfacePrototype> Neris = "WGSurfaceNeris";

    [TestCase(20260913)]
    [TestCase(314159)]
    [TestCase(271828)]
    public async Task IslandAccess(int seed)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var testMap = await pair.CreateTestMap();
        var uid = testMap.MapUid;
        var biomes = server.System<BiomeSystem>();
        await server.WaitAssertion(() =>
        {
            var proto = server.ResolveDependency<IPrototypeManager>().Index(Islands);
            biomes.EnsurePlanet(uid, proto, seed);
            var biome = server.EntMan.GetComponent<BiomeComponent>(uid);
            var prototypes = server.ResolveDependency<IPrototypeManager>();
            var surface = prototypes.Index(Neris);
            var body = prototypes.Index<StarSystemPrototype>("SystemKyphrus").Planets.Single(p => p.Planet == surface.PlanetType);
            var centre = new Vector2(System.MathF.Cos(body.Angle), System.MathF.Sin(body.Angle)) * body.Distance;
            Assert.That(Vector2.Distance(centre, new Vector2(9088, -7552)), Is.GreaterThan(surface.OrbitRange + 3000f),
                "Keep the orbit well away from the Wilds beacon and surrounding asteroids.");
            biomes.WgLandingIsland(uid, centre, surface.LandingIsland, false, surface.IslandOffsets);
            var dry = new HashSet<Vector2i>();
            var beach = false;
            var turf = server.System<TurfSystem>();
            for (var x = -surface.Radius; x < surface.Radius; x += 2)
            for (var y = -surface.Radius; y < surface.Radius; y += 2)
            {
                var cell = centre.Floored() + new Vector2i(x, y);
                if (biomes.WgIsWater((uid, biome), cell))
                    continue;
                dry.Add(cell);
                if (!biomes.WgIsWater((uid, biome), cell + Vector2i.Right))
                    continue;

                beach = true;
                biomes.TryGetBiomeTile(cell, biome.Layers, biome.Seed, (Entity<MapGridComponent>?) null, out var sand);
                Assert.That(turf.GetContentTileDefinition(sand!.Value).ID, Is.EqualTo("WGBeachSand"), $"Coast at {cell}");
            }
            // Count connected land masses at the same two-tile spacing used for sampling.
            var sizes = new List<int>();
            var queue = new Queue<Vector2i>();
            var steps = new[] { Vector2i.Up, Vector2i.Down, Vector2i.Right, Vector2i.Left };
            while (dry.Count > 0)
            {
                var before = dry.Count;
                queue.Enqueue(dry.First());
                while (queue.TryDequeue(out var at))
                {
                    if (!dry.Remove(at))
                        continue;
                    foreach (var step in steps)
                        queue.Enqueue(at + step * 2);
                }
                sizes.Add((before - dry.Count) * 4);
            }
            sizes.Sort();
            Assert.That(sizes, Has.Count.EqualTo(3), "One landing island and two offshore islands.");
            Assert.That(sizes[0], Is.InRange(800, 1300));
            Assert.That(sizes[1], Is.InRange(800, 1300));
            Assert.That(sizes[2], Is.InRange(5000, 6500));
            Assert.That(beach, Is.True);
        });
        await pair.CleanReturnAsync();
    }

    [TestCase(0.6f)]
    [TestCase(1f)]
    [TestCase(1.4f)]
    public void WaterlineTracksHeight(float height)
    {
        Assert.That(WGSwimming.Waterline(0.25f, height, 1f), Is.EqualTo(0.14f).Within(0.001f));
        Assert.That(WGSwimming.Waterline(3f, height, 1f), Is.EqualTo(0.54f * height).Within(0.001f));
        Assert.That(WGSwimming.Waterline(8f, height, 0.15f), Is.InRange(0.65f * height, 0.75f * height));
        Assert.That(WGSwimming.Waterline(3f, height, 0f), Is.GreaterThan(height));
    }

    [TestCase("MobHuman", false)]
    [TestCase("MobHuman", true)]
    [TestCase("MobFeroxi", false)]
    public async Task SubmergedBreathing(string species, bool useTank)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var scene = await pair.CreateTestMap();
        var grid = scene.Grid;
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        EntityUid diver = default;
        var needsBreath = species == "MobHuman" && !useTank;
        float OxygenDamage() => em.GetComponent<DamageableComponent>(diver).Damage.DamageDict
            .GetValueOrDefault("Asphyxiation").Float();

        await server.WaitAssertion(() =>
        {
            em.EnsureComponent<WGSwimBelowComponent>(grid);
            maps.SetTile(grid, Vector2i.Zero, new Tile(tiles["WGChannelBed"].TileId));
            var coords = maps.GridTileToLocal(grid, grid.Comp, Vector2i.Zero);
            diver = em.SpawnAttachedTo(species, coords);
            if (!useTank)
                return;

            var inventory = server.System<InventorySystem>();
            var mask = em.SpawnAttachedTo("ClothingMaskBreath", coords);
            var tank = em.SpawnAttachedTo("EmergencyOxygenTankFilled", coords);
            Assert.That(inventory.TryEquip(diver, mask, "mask", silent: true, force: true), Is.True);
            Assert.That(inventory.TryEquip(diver, tank, "belt", silent: true, force: true), Is.True);
            Assert.That(server.System<InternalsSystem>().ToggleInternals(diver, diver, force: true), Is.True);
        });

        await server.WaitRunTicks(pair.SecondsToTicks(10.5f));
        await server.WaitAssertion(() =>
        {
            var stamina = em.GetComponent<StaminaComponent>(diver);
            Assert.That(OxygenDamage(), Is.Zero);
            Assert.That(stamina.StaminaDamage, Is.EqualTo(needsBreath ? 50f : 0f).Within(0.1f));
        });

        await server.WaitRunTicks(pair.SecondsToTicks(10f));
        await server.WaitAssertion(() =>
        {
            var stamina = em.GetComponent<StaminaComponent>(diver);
            Assert.That(OxygenDamage(), Is.Zero);
            Assert.That(WGSwimming.Reserve(stamina) <= 0f, Is.EqualTo(needsBreath));
        });

        await server.WaitRunTicks(pair.SecondsToTicks(10f));
        await server.WaitAssertion(() =>
        {
            var stamina = em.GetComponent<StaminaComponent>(diver);
            Assert.That(stamina.Critical, Is.False);
            if (needsBreath)
            {
                Assert.That(WGSwimming.Reserve(stamina), Is.Zero);
                Assert.That(OxygenDamage(), Is.Positive);
            }
            else
            {
                Assert.That(stamina.StaminaDamage, Is.Zero);
                Assert.That(OxygenDamage(), Is.Zero);
            }
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FeroxiSwimFasterAndTreadAtHalfCost()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var scene = await pair.CreateTestMap();
        var grid = scene.Grid;
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var pools = server.System<WGBasinSystem>();
        var water = server.System<WGLiquidSystem>();
        EntityUid human = default, feroxi = default;
        float Speed(EntityUid uid) => em.GetComponent<MovementSpeedModifierComponent>(uid).CurrentWalkSpeed;
        float Spent(EntityUid uid) => em.GetComponent<StaminaComponent>(uid).StaminaDamage;

        await server.WaitAssertion(() =>
        {
            var air = GroundCover.GroundCoverTest.Air(Atmospherics.T20C);
            server.System<Content.Server.Atmos.EntitySystems.AtmosphereSystem>().SetMapAtmosphere(scene.MapUid, false, air);
            var gravity = em.EnsureComponent<GravityComponent>(grid);
            gravity.Enabled = gravity.Inherent = true;
            em.Dirty(grid, gravity);
            var bed = new Tile(tiles["WGBasin"].TileId);
            maps.SetTile(grid, Vector2i.Zero, bed);
            maps.SetTile(grid, Vector2i.Right, bed);
            Assert.That(pools.TryPour(maps.GetTileRef(grid, grid.Comp, Vector2i.Zero), new Solution("Water", 2000)));
            human = em.SpawnAttachedTo("MobHuman", maps.GridTileToLocal(grid, grid.Comp, Vector2i.Zero));
            feroxi = em.SpawnAttachedTo("MobFeroxi", maps.GridTileToLocal(grid, grid.Comp, Vector2i.Right));
        });

        await server.WaitRunTicks(pair.SecondsToTicks(2.5f));
        await server.WaitAssertion(() =>
        {
            Assert.That(Spent(human), Is.InRange(3.3f, 5.1f), "Two or three ticks at 100 stamina per minute.");
            Assert.That(Spent(feroxi), Is.EqualTo(Spent(human) * 0.5f).Within(0.01f));
            Assert.That(Speed(feroxi), Is.EqualTo(Speed(human) * 1.15f).Within(0.001f));
            var fins = em.SpawnAttachedTo("ClothingShoesFlippers", em.GetComponent<TransformComponent>(feroxi).Coordinates);
            Assert.That(server.System<InventorySystem>().TryEquip(feroxi, fins, "shoes", silent: true, force: true));
            Assert.That(water.SwimmingModifiers(feroxi).Speed, Is.EqualTo(1.15f * 1.55f).Within(0.001f));
            Assert.That(water.SwimmingModifiers(feroxi).Effort, Is.EqualTo(0.5f * 0.65f).Within(0.001f));
            Assert.That(pools.Draw(grid.Owner, Vector2i.Zero, 1000), Is.Not.Null);
        });

        await server.WaitRunTicks(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(water.Contact(feroxi).Depth, Is.EqualTo(0.5f));
            Assert.That(Speed(feroxi), Is.EqualTo(Speed(human)).Within(0.001f));
        });
        await pair.CleanReturnAsync();
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task ExhaustionStopsSurfaceBreathing(bool pool)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var scene = await pair.CreateTestMap();
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var grid = scene.Grid;
        EntityUid swimmer = default;
        await server.WaitAssertion(() =>
        {
            var air = GroundCover.GroundCoverTest.Air(Atmospherics.T20C);
            server.System<Content.Server.Atmos.EntitySystems.AtmosphereSystem>().SetMapAtmosphere(scene.MapUid, false, air);
            var patch = new List<(Vector2i, Tile)>();
            for (var x = -20; x <= 20; x++)
            for (var y = -4; y <= 4; y++)
                patch.Add((new Vector2i(x, y), new Tile(tiles["WGSea"].TileId)));
            maps.SetTiles(grid, grid.Comp, patch);
            if (pool)
            {
                maps.SetTile(grid, Vector2i.Zero, new Tile(tiles["WGBasin"].TileId));
                server.System<WGBasinSystem>().TryPour(maps.GetTileRef(grid.Owner, grid.Comp, Vector2i.Zero),
                    new Solution("Water", 1000));
            }
            var gravity = em.EnsureComponent<GravityComponent>(grid);
            gravity.Enabled = gravity.Inherent = true;
            em.Dirty(grid, gravity);
            swimmer = em.SpawnAttachedTo("MobHuman", maps.GridTileToLocal(grid, grid.Comp, Vector2i.Zero));
            var normal = new InhaleLocationEvent();
            em.EventBus.RaiseLocalEvent(swimmer, ref normal);
            Assert.That(normal.Gas, Is.Null);
        });
        await server.WaitRunTicks(pair.SecondsToTicks(2.5f));
        await server.WaitAssertion(() =>
        {
            var stamina = em.GetComponent<StaminaComponent>(swimmer);
            Assert.That(stamina.StaminaDamage, Is.Positive);
            Assert.That(em.GetComponent<DamageableComponent>(swimmer).Damage.DamageDict.GetValueOrDefault("Asphyxiation").Float(), Is.Zero);
            stamina.StaminaDamage = stamina.CritThreshold - 1f;
        });
        await server.WaitRunTicks(pair.SecondsToTicks(15));
        await server.WaitAssertion(() =>
        {
            // Cosmetic offsets must not move the breathing point to the neighbouring tile.
            var shift = em.EnsureComponent<WGPixelShiftComponent>(swimmer);
            shift.Offset = new Vector2i(16, 16);
            shift.Tilt = 30;
            em.Dirty(swimmer, shift);
            var tired = new InhaleLocationEvent();
            em.EventBus.RaiseLocalEvent(swimmer, ref tired);
            Assert.That(tired.Gas?.GetMoles(Gas.WaterVapor), Is.Positive);
            Assert.That(em.GetComponent<DamageableComponent>(swimmer).Damage.DamageDict.GetValueOrDefault("Asphyxiation").Float(), Is.Positive);
            var coords = em.GetComponent<TransformComponent>(swimmer).Coordinates;
            var at = em.GetComponent<TransformComponent>(swimmer).LocalPosition.Floored();
            var inventory = server.System<Content.Shared.Inventory.InventorySystem>();
            var vest = em.SpawnAttachedTo("WGLifeJacket", coords);
            var fins = em.SpawnAttachedTo("ClothingShoesFlippers", coords);
            Assert.That(inventory.TryEquip(swimmer, vest, "outerClothing", silent: true, force: true));
            Assert.That(inventory.TryEquip(swimmer, fins, "shoes", silent: true, force: true));
            var water = server.System<WGLiquidSystem>();
            Assert.That(water.SwimmingModifiers(swimmer).Speed, Is.GreaterThan(1f));
            Assert.That(water.SwimmingModifiers(swimmer).Effort, Is.LessThan(1f));
            Assert.That(water.HeadUnder(swimmer, water.Contact(swimmer)), Is.False);
            var rescued = new InhaleLocationEvent();
            em.EventBus.RaiseLocalEvent(swimmer, ref rescued);
            Assert.That(rescued.Gas, Is.Null);
            if (pool)
                server.System<WGBasinSystem>().Draw(grid.Owner, at, 1000);
            maps.SetTile(grid, at, new Tile(tiles["WGSeaShallows"].TileId));
            shift.Offset = new Vector2i(-16, -16);
            em.Dirty(swimmer, shift);
            var safe = new InhaleLocationEvent();
            em.EventBus.RaiseLocalEvent(swimmer, ref safe);
            Assert.That(safe.Gas, Is.Null);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task BuckledPassengerBreathesFloodwater()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var scene = await pair.CreateTestMap();
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var grid = scene.Grid;
        var at = new Vector2i(3, 0);
        var water = server.System<WGLiquidSystem>();
        EntityUid passenger = default;
        await server.WaitAssertion(() =>
        {
            for (var x = 0; x <= 3; x++)
                maps.SetTile(grid, new Vector2i(x, 0), new Tile(tiles["FloorSteel"].TileId));
            var gravity = em.EnsureComponent<GravityComponent>(grid);
            gravity.Enabled = gravity.Inherent = true;
            var point = maps.GridTileToLocal(grid, grid.Comp, at);
            var chair = em.SpawnAttachedTo("ChairWood", point);
            passenger = em.SpawnAttachedTo("MobHuman", point);
            Assert.That(server.System<Content.Shared.Buckle.SharedBuckleSystem>().TryBuckle(passenger, passenger, chair), Is.True);
            em.EnsureComponent<WGFloodComponent>(grid);
            var coats = server.System<WGCoatingSystem>();
            coats.Stain(passenger, Color.Yellow, WGFinish.Stain, 0.3f);
            water.SetColumn(grid, at, new WGLiquidColumn(1f, 1f, Color.Blue, false));
            coats.UpdateExposed();
            Assert.That(em.HasComponent<WGCoatingComponent>(passenger), Is.False);
            Assert.That(water.Contact(passenger).Depth, Is.EqualTo(1f));
            var breath = new InhaleLocationEvent();
            em.EventBus.RaiseLocalEvent(passenger, ref breath);
            Assert.That(breath.Gas?.GetMoles(Gas.WaterVapor), Is.Positive);
        });
        await server.WaitRunTicks(pair.SecondsToTicks(4.5f));
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<StaminaComponent>(passenger).StaminaDamage, Is.EqualTo(20f).Within(0.1f));
            water.SetColumn(grid, at, default);
            var dry = new InhaleLocationEvent();
            em.EventBus.RaiseLocalEvent(passenger, ref dry);
            Assert.That(dry.Gas, Is.Null);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SurfaceSeesSunkenFlareAndDiverStandsInShallows()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var levels = server.System<WGOceanSystem>();
        var biomes = server.System<BiomeSystem>();
        var layers = new List<EntityUid>();
        var cell = new Vector2i(64, 64);
        EntityUid ground = default, bed = default, swimmer = default, flare = default;
        NetEntity surfaceNet = default, flareNet = default, hiddenNet = default, interiorNet = default;
        NetEntity diverNet = default, pocketNet = default, toolNet = default, cabinNet = default;
        var cabin = cell + new Vector2i(-2, 0);
        // The integration pool normally replicates every entity, masking cross-level visibility bugs.
        await server.WaitPost(() => server.CfgMan.SetCVar(Robust.Shared.CVars.NetPVS, true));
        await pair.RunTicksSync(2);
        await PlanetFixture.EnableFeature(pair);
        try
        {
            await server.WaitAssertion(() =>
            {
                var proto = server.ResolveDependency<IPrototypeManager>().Index(Neris);
                var built = server.System<WGPlanetNetworkSystem>().BuildNetwork(proto, Vector2.Zero, "Neris", null);
                var network = em.GetComponent<WGPlanetNetworkComponent>(built!.Value);
                layers.AddRange(network.Layers);
                ground = layers[0];
                bed = network.LowerLayers[0];
                var grid = em.GetComponent<MapGridComponent>(ground);
                var tiles = server.ResolveDependency<ITileDefinitionManager>();
                biomes.WgLoadStairsLanding((ground, em.GetComponent<BiomeComponent>(ground), grid), cell);
                maps.SetTile(ground, grid, cell, new Tile(tiles["WGSea"].TileId));
                maps.SetTile(ground, grid, cell + Vector2i.Right, new Tile(tiles["WGSeaReef"].TileId));
                maps.SetTile(ground, grid, cell + Vector2i.Left, new Tile(tiles["WGSeaShallows"].TileId));
                maps.SetTile(ground, grid, cell + Vector2i.Up, new Tile(tiles["WGBeachSand"].TileId));
                Assert.That(tiles["WGSeaShallows"].EdgeSpritePriority,
                    Is.GreaterThanOrEqualTo(tiles["WGBeachSand"].EdgeSpritePriority));
                var point = maps.GridTileToLocal(ground, grid, cell);
                swimmer = em.SpawnAttachedTo("MobHuman", point);
                flare = em.SpawnAttachedTo("FlareActivated", point);
                surfaceNet = em.GetNetEntity(ground);
                flareNet = em.GetNetEntity(flare);
                var lower = em.GetComponent<MapGridComponent>(bed);
                biomes.WgLoadStairsLanding((bed, em.GetComponent<BiomeComponent>(bed), lower), cell);
                var sea = cell + Vector2i.Down;
                maps.SetTile(ground, grid, sea, new Tile(tiles["WGSea"].TileId));
                maps.SetTile(bed, lower, sea, new Tile(tiles["WGChannelBed"].TileId));
                var at = maps.GridTileToLocal(bed, lower, sea);
                var diver = em.SpawnAttachedTo("MobHuman", at);
                diverNet = em.GetNetEntity(diver);
                var inventory = server.System<InventorySystem>();
                void Equip(string item, string slot) =>
                    Assert.That(inventory.TryEquip(diver, em.SpawnAttachedTo(item, at), slot, silent: true, force: true));
                Equip("ClothingOuterArmorBasic", "outerClothing");
                Equip("ClothingHeadHelmetBasic", "head");
                var pocket = em.SpawnAttachedTo("Pen", at);
                Assert.That(inventory.TryEquip(diver, pocket, "pocket1", silent: true, force: true));
                pocketNet = em.GetNetEntity(pocket);
                var tool = em.SpawnAttachedTo("Crowbar", at);
                Assert.That(server.System<Content.Shared.Hands.EntitySystems.SharedHandsSystem>().TryPickupAnyHand(diver, tool));
                toolNet = em.GetNetEntity(tool);
                var roof = cell + new Vector2i(2, 0);
                maps.SetTile(ground, grid, roof, new Tile(tiles["WGSea"].TileId));
                maps.SetTile(ground, grid, roof + Vector2i.Up, new Tile(tiles["WGBeachSand"].TileId));
                var station = maps.CreateGridEntity(em.GetComponent<TransformComponent>(bed).MapID);
                server.System<SharedTransformSystem>().SetLocalPosition(station.Owner, roof);
                em.EnsureComponent<Content.Server._NF.Shuttles.Components.ForceAnchorComponent>(station.Owner);
                maps.SetTile(station, Vector2i.Zero, new Tile(tiles["FloorSteel"].TileId));
                maps.SetTile(station, Vector2i.Up, new Tile(tiles["FloorSteel"].TileId));
                interiorNet = em.GetNetEntity(em.SpawnAttachedTo("Crowbar", maps.GridTileToLocal(station.Owner, station.Comp, Vector2i.Zero)));
                maps.SetTile(ground, grid, cabin, new Tile(tiles["WGSea"].TileId));
                maps.SetTile(bed, lower, cabin, new Tile(tiles["FloorSteel"].TileId));
                maps.SetTile(ground, grid, cabin + Vector2i.Up, new Tile(tiles["WGSea"].TileId));
                maps.SetTile(bed, lower, cabin + Vector2i.Up, new Tile(tiles["FloorGlass"].TileId));
                cabinNet = em.GetNetEntity(em.SpawnAttachedTo("FlareActivated", maps.GridTileToLocal(bed, lower, cabin)));
                hiddenNet = em.GetNetEntity(em.SpawnAttachedTo("Crowbar", maps.GridTileToLocal(bed, lower, cell + Vector2i.Up)));
                server.PlayerMan.SetAttachedEntity(pair.Player!, swimmer);
            });
            await pair.RunTicksSync(pair.SecondsToTicks(1.5f));
            await client.WaitAssertion(() =>
            {
                var entities = client.EntMan;
                var surface = entities.GetEntity(surfaceNet);
                var levelsClient = client.System<Content.Shared._CE.ZLevels.Core.EntitySystems.CESharedZLevelsSystem>();
                Assert.That(levelsClient.TryMapDown(surface, out var bottom), Is.True);
                Assert.That(entities.HasComponent<WGSwimBelowComponent>(bottom.Owner), Is.True);
                Assert.That(entities.TryGetEntity(hiddenNet, out _), Is.False, "Land must hide the lower level.");
                Assert.That(entities.TryGetEntity(interiorNet, out _), Is.False, "The roof must not reveal cabin contents.");
                var diver = entities.GetEntity(diverNet);
                var worn = entities.GetComponent<Content.Client.Inventory.InventorySlotsComponent>(diver).VisualLayerKeys;
                foreach (var slot in new[] { "outerClothing", "head" })
                    Assert.That(worn.TryGetValue(slot, out var keys) && keys.Count > 0, Is.True, $"Missing {slot} visuals.");
                Assert.That(entities.TryGetEntity(toolNet, out _), Is.True, "Held equipment should be visible.");
                Assert.That(entities.TryGetEntity(pocketNet, out _), Is.False, "A diver's pockets must remain private.");
                Assert.That(entities.TryGetEntity(flareNet, out var item), Is.True);
                var sprite = entities.GetComponent<Robust.Client.GameObjects.SpriteComponent>(item!.Value);
                Assert.That(sprite.AddToTree, Is.True);
                Assert.That(entities.GetComponent<TransformComponent>(item.Value).ParentUid, Is.EqualTo(bottom.Owner));
                Entity<MapGridComponent> map = (surface, entities.GetComponent<MapGridComponent>(surface));
                var overlay = client.ResolveDependency<IOverlayManager>().GetOverlay<Content.Client._Mono.Water.WaterOverlay>();
                var world = new Mock<DrawingHandleWorld>(new object[] { null! });
                var previous = overlay.Grid;
                try
                {
                    overlay.Grid = map;
                    overlay.WgDrawSeabedEntities(world.Object, Box2.CenteredAround(cell, new Vector2(6f)), Angle.Zero);
                    var pass = world.Invocations.Single(i => i.Method.Name == nameof(DrawingHandleWorld.RenderSpritePostShaders) &&
                        i.Arguments[0] is Entity<Robust.Client.GameObjects.SpriteComponent> body && body.Owner == diver);
                    var shaders = (IReadOnlyList<Robust.Client.GameObjects.SpriteComponent.PostShaderEntry>) pass.Arguments[1];
                    Assert.That(shaders.Single().Id, Is.EqualTo("WGSeabedDiver"));
                    var hull = client.ResolveDependency<Robust.Client.ResourceManagement.IResourceCache>()
                        .GetResource<Robust.Client.ResourceManagement.TextureResource>("/Textures/Tiles/hull.png").Texture;
                    Assert.That(world.Invocations.Count(i => i.Method.Name == nameof(DrawingHandleWorld.DrawTextureRectRegion) &&
                        ReferenceEquals(i.Arguments[0], hull)), Is.EqualTo(1), "Only the half of the grid below water should show.");
                    var roofing = client.ResolveDependency<Robust.Client.ResourceManagement.IResourceCache>()
                        .GetResource<Robust.Client.ResourceManagement.TextureResource>("/Textures/Tiles/plating.png").Texture;
                    Assert.That(world.Invocations.Count(i => i.Method.Name == nameof(DrawingHandleWorld.DrawTextureRectRegion) &&
                        ReferenceEquals(i.Arguments[0], roofing)), Is.EqualTo(1), "Only solid seabed construction needs a roof.");
                    Assert.That(entities.TryGetEntity(cabinNet, out _), Is.False, "The surface must not reveal a light inside the base.");
                    Assert.That(world.Invocations.Any(i => i.Method.Name == nameof(DrawingHandleWorld.DrawTextureRect)), Is.True);
                    Assert.That(world.Invocations.Any(i => i.Method.Name == nameof(DrawingHandleWorld.DrawCircle)), Is.True);
                    Assert.That(world.Object.Modulate, Is.EqualTo(Color.White));
                    var sprites = client.System<Robust.Client.GameObjects.SpriteSystem>();
                    var stealth = client.ResolveDependency<IPrototypeManager>().Index<ShaderPrototype>("Stealth").InstanceUnique();
                    sprites.SetPostShader((item.Value, sprite),
                        new Robust.Client.GameObjects.SpriteComponent.PostShaderArgs("Stealth", stealth));
                    try
                    {
                        world.Invocations.Clear();
                        var spot = Box2.CenteredAround((Vector2) cell + new Vector2(0.5f), Vector2.One);
                        overlay.WgDrawSeabedEntities(world.Object, spot, Angle.Zero);
                        Assert.That(world.Invocations.Any(i => i.Method.Name == nameof(DrawingHandleWorld.DrawCircle)), Is.False);
                        Assert.That(world.Invocations.Any(i => i.Method.Name == nameof(DrawingHandleWorld.DrawTextureRect)), Is.False);
                    }
                    finally
                    {
                        sprites.RemovePostShader((item.Value, sprite), "Stealth");
                    }
                }
                finally
                {
                    overlay.Grid = previous;
                }
                var water = client.System<WGLiquidSystem>();
                Assert.That(water.SeabedViewDepth(map, cell), Is.EqualTo(3f));
                Assert.That(water.SeabedViewDepth(map, cell + Vector2i.Up), Is.Zero);
            });
            await server.WaitPost(() => maps.SetTile(bed, em.GetComponent<MapGridComponent>(bed), cabin,
                new Tile(server.ResolveDependency<ITileDefinitionManager>()["WGChannelBed"].TileId)));
            await pair.RunTicksSync(pair.SecondsToTicks(1));
            await client.WaitAssertion(() => Assert.That(client.EntMan.TryGetEntity(cabinNet, out _), Is.True,
                "Removing the floor should expose the flare to the surface again."));
            await server.WaitAssertion(() =>
            {
                var transform = server.System<SharedTransformSystem>();
                var lower = em.GetComponent<MapGridComponent>(bed);
                var top = em.GetComponent<MapGridComponent>(ground);
                Assert.That(em.GetComponent<TransformComponent>(flare).MapUid, Is.EqualTo(bed));
                var water = server.System<WGLiquidSystem>();
                var action = em.GetComponent<WGSwimmerActionComponent>(swimmer).Action;
                Assert.That(action, Is.Not.Null);
                for (var cycle = 0; cycle < 12; cycle++)
                {
                    Assert.That(levels.TryCross(swimmer, false), Is.True);
                    water.Update(0f);
                    levels.Update(0f);
                    Assert.That(em.GetComponent<TransformComponent>(swimmer).MapUid, Is.EqualTo(bed));
                    Assert.That(levels.TryCross(swimmer, true), Is.True);
                    water.Update(0f);
                    levels.Update(0f);
                    Assert.That(em.GetComponent<TransformComponent>(swimmer).MapUid, Is.EqualTo(ground));
                    Assert.That(em.GetComponent<WGSwimmerActionComponent>(swimmer).Action, Is.EqualTo(action));
                }
                foreach (var direction in new[] { Vector2i.Left, Vector2i.Right })
                {
                    transform.SetCoordinates(swimmer, maps.GridTileToLocal(ground, top, cell));
                    Assert.That(levels.TryCross(swimmer, false), Is.True);
                    levels.Update(0f);
                    Assert.That(em.GetComponent<TransformComponent>(swimmer).MapUid, Is.EqualTo(bed));
                    var shallow = cell + direction;
                    var wall = em.SpawnAttachedTo("WallReinforced", maps.GridTileToLocal(ground, top, shallow));
                    transform.SetCoordinates(swimmer, maps.GridTileToLocal(bed, lower, shallow));
                    levels.Update(0f);
                    Assert.That(em.GetComponent<TransformComponent>(swimmer).MapUid, Is.EqualTo(bed));
                    Assert.That(em.GetComponent<TransformComponent>(swimmer).LocalPosition.Floored(), Is.EqualTo(cell));
                    em.DeleteEntity(wall);
                    transform.SetCoordinates(swimmer, maps.GridTileToLocal(bed, lower, shallow));
                    levels.Update(0f);
                    Assert.That(em.GetComponent<TransformComponent>(swimmer).MapUid, Is.EqualTo(ground));
                    Assert.That(em.GetComponent<TransformComponent>(swimmer).LocalPosition.Floored(), Is.EqualTo(shallow));
                    Assert.That(levels.TryCross(swimmer, false), Is.False);
                }

                // Reaching the reef on foot must not make its specimens inaccessible.
                var tiles = server.ResolveDependency<ITileDefinitionManager>();
                var reef = Vector2i.Zero;
                maps.SetTile(ground, top, reef, new Tile(tiles["WGSeaReef"].TileId));
                transform.SetCoordinates(swimmer, maps.GridTileToLocal(ground, top, reef));
                Assert.That(levels.TryGather(swimmer, ground, reef), Is.True);
                Assert.That(em.GetComponent<WGHarvestedBedComponent>(bed).Picked.Contains(reef), Is.True);
                Assert.That(levels.TryGather(swimmer, ground, reef), Is.False);
                server.PlayerMan.SetAttachedEntity(pair.Player!, null);
            });
        }
        finally
        {
            await server.WaitPost(() => server.CfgMan.SetCVar(Robust.Shared.CVars.NetPVS, false));
            if (layers.Count > 0)
                await PlanetFixture.Teardown(pair, layers);
        }
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ConstructionPreservesDepthAndPhysicalBodiesRespectShore()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var layers = new List<EntityUid>();
        await PlanetFixture.EnableFeature(pair);
        try
        {
            await server.WaitAssertion(() =>
            {
                var proto = server.ResolveDependency<IPrototypeManager>().Index(Neris);
                var built = server.System<WGPlanetNetworkSystem>().BuildNetwork(proto, Vector2.Zero, "Neris", null);
                var network = em.GetComponent<WGPlanetNetworkComponent>(built!.Value);
                layers.AddRange(network.Layers);
                var top = layers[0];
                var bed = network.LowerLayers[0];
                var grid = em.GetComponent<MapGridComponent>(top);
                var lower = em.GetComponent<MapGridComponent>(bed);
                var biomes = server.System<BiomeSystem>();
                var maps = server.System<SharedMapSystem>();
                var tiles = server.ResolveDependency<ITileDefinitionManager>();
                var ocean = server.System<WGOceanSystem>();
                var transform = server.System<SharedTransformSystem>();
                var at = new Vector2i(64, 64);
                biomes.WgLoadStairsLanding((top, em.GetComponent<BiomeComponent>(top), grid), at);
                biomes.WgLoadStairsLanding((bed, em.GetComponent<BiomeComponent>(bed), lower), at);
                void Paint(Vector2i cell, string tile) => maps.SetTile(top, grid, cell, new Tile(tiles[tile].TileId));
                EntityCoordinates Below(Vector2i cell) => maps.GridTileToLocal(bed, lower, cell);
                EntityCoordinates Above(Vector2i cell) => maps.GridTileToLocal(top, grid, cell);
                EntityCoordinates Position(EntityUid uid) => em.GetComponent<TransformComponent>(uid).Coordinates;
                void Step(EntityUid uid, Vector2i cell)
                {
                    transform.SetCoordinates(uid, Below(cell));
                    ocean.Update(0f);
                }

                var rock = at + Vector2i.Up;
                var pier = at + Vector2i.Left;
                var bank = at + Vector2i.Right;
                var reef = at + Vector2i.Down;
                Paint(at, "WGSea");
                Paint(rock, "WGBeachSand");
                Paint(pier, "WGSeaTrench");
                Paint(bank, "WGSeaShallows");
                Paint(reef, "WGSeaReef");
                Paint(pier, "FloorSteel");
                Paint(bank, "FloorSteel");
                Assert.That(maps.GetTileRef(bed, lower, pier).Tile.TypeId, Is.EqualTo(tiles["WGTrenchBed"].TileId));
                Assert.That(maps.GetTileRef(bed, lower, bank).Tile.TypeId, Is.EqualTo(tiles["WGSandBed"].TileId));

                var diver = em.SpawnAttachedTo("MobHuman", Below(at));
                Step(diver, rock);
                Assert.That(Position(diver), Is.EqualTo(Below(at)));
                Step(diver, bank);
                Assert.That(Position(diver), Is.EqualTo(Below(at)));
                Step(diver, pier);
                Assert.That(Position(diver), Is.EqualTo(Below(pier)));
                Assert.That(ocean.TryCross(diver, true), Is.False);
                Step(diver, at);
                Paint(bank, "WGSeaShallows");
                var crate = em.SpawnAttachedTo("CrateGenericSteel", Below(at));
                Step(crate, rock);
                Assert.That(Position(crate), Is.EqualTo(Below(at)));
                Step(crate, bank);
                Assert.That(Position(crate), Is.EqualTo(Above(bank)));
                Assert.That(ocean.TryCross(diver, true), Is.True);
                var pulling = server.System<Content.Shared.Movement.Pulling.Systems.PullingSystem>();
                Assert.That(pulling.TryStartPull(diver, crate), Is.True);
                Assert.That(ocean.TryCross(diver, false), Is.False);
                Assert.That(Position(crate), Is.EqualTo(Above(bank)));
                em.DeleteEntity(diver);
                em.DeleteEntity(crate);

                var tool = em.SpawnAttachedTo("Crowbar", Below(reef));
                ocean.Update(0f);
                Assert.That(Position(tool), Is.EqualTo(Above(reef)));
                var casualty = em.SpawnAttachedTo("MobHuman", Below(at));
                server.System<Content.Shared.Mobs.Systems.MobStateSystem>().ChangeMobState(casualty, Content.Shared.Mobs.MobState.Critical);
                Step(casualty, reef);
                Assert.That(Position(casualty), Is.EqualTo(Above(reef)));

                var rescuer = em.SpawnAttachedTo("MobHuman", Below(at));
                var load = em.SpawnAttachedTo("CrateGenericSteel", Below(at));
                Assert.That(pulling.TryStartPull(rescuer, load), Is.True);
                Step(rescuer, bank);
                ocean.Update(0f);
                Assert.That(Position(rescuer), Is.EqualTo(Above(bank)));
                Assert.That(Position(load), Is.EqualTo(Above(bank)));
            });
        }
        finally
        {
            if (layers.Count > 0)
                await PlanetFixture.Teardown(pair, layers);
        }
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HoverbikesStayDryAndShoreThrowsRemainReachable()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var biomes = server.System<BiomeSystem>();
        var water = server.System<WGLiquidSystem>();
        var layers = new List<EntityUid>();
        var at = new Vector2i(64, 64);
        TransformComponent Position(EntityUid uid) => em.GetComponent<TransformComponent>(uid);
        EntityUid ground = default, bed = default, bike = default, rider = default, parked = default;
        EntityUid shore = default, rock = default;
        await PlanetFixture.EnableFeature(pair);
        try
        {
            await server.WaitAssertion(() =>
            {
                var proto = server.ResolveDependency<IPrototypeManager>().Index(Neris);
                var built = server.System<WGPlanetNetworkSystem>().BuildNetwork(proto, Vector2.Zero, "Neris", null);
                var network = em.GetComponent<WGPlanetNetworkComponent>(built!.Value);
                layers.AddRange(network.Layers);
                ground = layers[0];
                bed = network.LowerLayers[0];
                var top = em.GetComponent<MapGridComponent>(ground);
                var bottom = em.GetComponent<MapGridComponent>(bed);
                biomes.WgLoadStairsLanding((ground, em.GetComponent<BiomeComponent>(ground), top), at);
                biomes.WgLoadStairsLanding((bed, em.GetComponent<BiomeComponent>(bed), bottom), at);
                var tiles = server.ResolveDependency<ITileDefinitionManager>();
                for (var y = -2; y <= 2; y++)
                for (var x = -1; x <= 6; x++)
                {
                    var type = x < 2 ? "WGSea" : x == 2 && y == 0 ? "WGSeaShallows" : "WGBeachSand";
                    maps.SetTile(ground, top, at + new Vector2i(x, y), new Tile(tiles[type].TileId));
                }

                var point = maps.GridTileToLocal(ground, top, at + Vector2i.Down);
                bike = em.SpawnAttachedTo("VehicleHoverbikeNFKeys", point);
                rider = em.SpawnAttachedTo("MobHuman", point);
                Assert.That(server.System<Content.Shared.Buckle.SharedBuckleSystem>().TryBuckle(rider, rider, bike), Is.True);
                parked = em.SpawnAttachedTo("VehicleHoverbikeMailcarrier", maps.GridTileToLocal(bed, bottom, at + Vector2i.Up));
                shore = em.SpawnAttachedTo("Crowbar", maps.GridTileToLocal(bed, bottom, at));
                rock = em.SpawnAttachedTo("Crowbar", maps.GridTileToLocal(bed, bottom, at + Vector2i.Up * 2));
                var throwing = server.System<ThrowingSystem>();
                throwing.TryThrow(shore, new Vector2(5, 0), 8f);
                throwing.TryThrow(rock, new Vector2(5, 0), 8f);
                Assert.That(em.HasComponent<ThrownItemComponent>(shore), Is.True);
                Assert.That(em.HasComponent<ThrownItemComponent>(rock), Is.True);
            });
            await server.WaitRunTicks(pair.SecondsToTicks(1.5f));
            await server.WaitAssertion(() =>
            {
                Assert.That(Position(bike).MapUid, Is.EqualTo(ground));
                Assert.That(Position(rider).ParentUid, Is.EqualTo(bike));
                Assert.That(water.Contact(rider).Depth, Is.Zero);
                Assert.That(water.Contact(bike).Depth, Is.Zero);
                Assert.That(Position(parked).MapUid, Is.EqualTo(ground));
                Assert.That(Position(shore).MapUid, Is.EqualTo(ground));
                Assert.That(Position(shore).LocalPosition.X, Is.GreaterThanOrEqualTo(at.X + 2));
                Assert.That(Position(rock).MapUid, Is.EqualTo(bed));
                Assert.That(Position(rock).LocalPosition.Floored(), Is.EqualTo(at + new Vector2i(1, 2)));
                Assert.That(em.HasComponent<ThrownItemComponent>(rock), Is.False);
            });
        }
        finally
        {
            if (layers.Count > 0)
                await PlanetFixture.Teardown(pair, layers);
        }
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LooseObjectsSinkOnContact()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var biomes = server.System<BiomeSystem>();
        var maps = server.System<SharedMapSystem>();
        var layers = new List<EntityUid>();
        var at = new Vector2i(64, 64);
        EntityUid ground = default, below = default, thrown = default, loose = default, floating = default;
        EntityUid plank = default, capped = default, full = default;
        EntityUid supported = default, wading = default, stationary = default, bridge = default;
        TransformComponent Position(EntityUid uid) => em.GetComponent<TransformComponent>(uid);

        await PlanetFixture.EnableFeature(pair);
        try
        {
            await server.WaitAssertion(() =>
            {
                var proto = server.ResolveDependency<IPrototypeManager>().Index(Neris);
                var built = server.System<WGPlanetNetworkSystem>().BuildNetwork(proto, Vector2.Zero, "Neris", null);
                var network = em.GetComponent<WGPlanetNetworkComponent>(built!.Value);
                layers.AddRange(network.Layers);
                ground = layers[0];
                below = network.LowerLayers[0];
                var grid = em.GetComponent<MapGridComponent>(ground);
                var biome = em.GetComponent<BiomeComponent>(ground);
                biomes.WgLoadStairsLanding((ground, biome, grid), at);
                var tiles = server.ResolveDependency<ITileDefinitionManager>();
                EntityCoordinates Point(int x, int y) => maps.GridTileToLocal(ground, grid, at + new Vector2i(x, y));
                for (var x = -2; x <= 6; x++)
                for (var y = -2; y <= 2; y++)
                    maps.SetTile((ground, grid), at + new Vector2i(x, y), new Tile(tiles["WGSea"].TileId));
                maps.SetTile((ground, grid), at + new Vector2i(-2, 0), new Tile(tiles["WGSeaShallows"].TileId));

                thrown = em.SpawnAttachedTo("Crowbar", Point(0, 0));
                server.System<ThrowingSystem>().TryThrow(thrown, new Vector2(4, 0), 5f);
                loose = em.SpawnAttachedTo("Bucket", Point(0, 2));
                plank = em.SpawnAttachedTo("MaterialWoodPlank1", Point(1, 2));
                full = em.SpawnAttachedTo("DrinkWaterBottleFull", Point(2, -2));
                capped = em.SpawnAttachedTo("DrinkWaterBottleFull", Point(1, -2));
                var liquids = server.System<Content.Shared.Chemistry.EntitySystems.SharedSolutionContainerSystem>();
                Assert.That(liquids.TryGetSolution(capped, "drink", out var holder, out _));
                liquids.SplitSolution(holder!.Value, 30);
                floating = em.SpawnAttachedTo("Crowbar", Point(0, -2));
                em.EnsureComponent<WGBuoyantComponent>(floating);
                bridge = em.SpawnAttachedTo("Catwalk", Point(2, 2));
                supported = em.SpawnAttachedTo("Crowbar", Point(2, 2));
                wading = em.SpawnAttachedTo("Crowbar", Point(-2, 0));
                stationary = em.SpawnAttachedTo("Crowbar", Point(-2, 0));
            });
            await server.WaitRunTicks(pair.SecondsToTicks(0.3f));
            await server.WaitAssertion(() =>
            {
                Assert.That(em.HasComponent<ThrownItemComponent>(thrown), Is.True);
                Assert.That(Position(thrown).MapUid, Is.EqualTo(ground));
                Assert.That(Position(loose).MapUid, Is.EqualTo(below));
                Assert.That(Position(loose).LocalPosition.Floored(), Is.EqualTo(at + new Vector2i(0, 2)));
                Assert.That(Position(wading).MapUid, Is.EqualTo(ground));
                server.System<SharedTransformSystem>().SetCoordinates(wading,
                    maps.GridTileToLocal(ground, em.GetComponent<MapGridComponent>(ground), at));
                Assert.That(Position(stationary).MapUid, Is.EqualTo(ground));
                var tiles = server.ResolveDependency<ITileDefinitionManager>();
                maps.SetTile((ground, em.GetComponent<MapGridComponent>(ground)), at + new Vector2i(-2, 0),
                    new Tile(tiles["WGSea"].TileId));
            });
            await server.WaitRunTicks(pair.SecondsToTicks(1f));
            await server.WaitAssertion(() =>
            {
                Assert.That(em.HasComponent<ThrownItemComponent>(thrown), Is.False);
                Assert.That(Position(thrown).MapUid, Is.EqualTo(below));
                Assert.That(Position(thrown).LocalPosition.X, Is.GreaterThan(at.X + 2));
                Assert.That(Position(wading).MapUid, Is.EqualTo(below));
                Assert.That(Position(stationary).MapUid, Is.EqualTo(below));
                Assert.That(Position(floating).MapUid, Is.EqualTo(ground));
                Assert.That(Position(supported).MapUid, Is.EqualTo(ground));
                Assert.That(Position(plank).MapUid, Is.EqualTo(ground));
                Assert.That(Position(full).MapUid, Is.EqualTo(below));
                Assert.That(Position(capped).MapUid, Is.EqualTo(ground));
                server.System<Content.Shared.Nutrition.EntitySystems.OpenableSystem>().SetOpen(capped);
                em.DeleteEntity(bridge);
                em.RemoveComponent<WGBuoyantComponent>(floating);
            });
            await server.WaitRunTicks(3);
            await server.WaitAssertion(() =>
            {
                Assert.That(Position(supported).MapUid, Is.EqualTo(below));
                Assert.That(Position(floating).MapUid, Is.EqualTo(below));
                Assert.That(Position(capped).MapUid, Is.EqualTo(below));
            });
        }
        finally
        {
            if (layers.Count > 0)
                await PlanetFixture.Teardown(pair, layers);
        }
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StrandedFishNeedWater()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var scene = await pair.CreateTestMap();
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        await server.WaitAssertion(() =>
        {
            var grid = scene.Grid;
            var cell = new Vector2i(12, 12);
            maps.SetTile(grid, cell, new Tile(tiles["FloorSteel"].TileId));
            var pos = maps.GridTileToLocal(grid, grid.Comp, cell);
            var stranded = em.SpawnAttachedTo("WGReefCarp", pos);
            var space = em.SpawnAttachedTo("MobCarp", pos);
            var ai = server.System<WGAquaticSystem>();
            ai.Update(0f);
            float Loss(EntityUid uid) => em.GetComponent<DamageableComponent>(uid).Damage.DamageDict
                .GetValueOrDefault("Asphyxiation").Float();
            Assert.That(Loss(stranded), Is.Positive);
            Assert.That(Loss(space), Is.Zero);
            maps.SetTile(grid, cell, new Tile(tiles["WGSeaTrench"].TileId));
            var hunter = em.SpawnAttachedTo("WGTrenchShark", pos);
            ai.Update(0f);
            Assert.That(Loss(hunter), Is.Zero);
            var spills = server.System<WGSeaSpillSystem>();
            Assert.That(spills.Bleed(grid, pos.Position, Color.Green, 3f), Is.True);
            Assert.That(spills.Scent(grid, pos.Position + Vector2.UnitX), Is.EqualTo(pos.Position));
            Assert.That(spills.Scent(grid, pos.Position + 11 * Vector2.UnitX), Is.Null);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FloodSamplesAgainAfterPumpingDry()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var scene = await pair.CreateTestMap();
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var flood = server.System<WGFloodSystem>();
        await server.WaitAssertion(() =>
        {
            var surface = scene.Grid;
            var sea = em.EnsureComponent<WGOceanLayerComponent>(scene.MapUid);
            sea.Submerged = true;
            sea.Other = surface.Owner;
            var deck = maps.CreateGridEntity(scene.MapId);
            var cell = new Vector2i(12, 12);
            server.System<SharedTransformSystem>().SetLocalPosition(deck.Owner, cell);
            maps.SetTile(surface, cell, new Tile(tiles["WGBloodLakeWater"].TileId));
            maps.SetTile(deck, Vector2i.Zero, new Tile(tiles["FloorSteel"].TileId));
            flood.Wake(deck.Owner);
            flood.Step();
            var first = flood.Pump(deck.Owner, Vector2i.Zero, 50)!;
            Assert.That(first.GetTotalPrototypeQuantity("Blood").Float(), Is.EqualTo(50));
            maps.SetTile(surface, cell, new Tile(tiles["WGSea"].TileId));
            var rest = flood.Pump(deck.Owner, Vector2i.Zero, 1000)!;
            Assert.That(rest.GetTotalPrototypeQuantity("Blood").Float(), Is.EqualTo(200));
            flood.Step();
            var next = flood.Pump(deck.Owner, Vector2i.Zero, 1000)!;
            Assert.That(next.GetTotalPrototypeQuantity("Water").Float(), Is.EqualTo(250));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DrainsShareFloodBudgetAndReachDistantCells()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var scene = await pair.CreateTestMap();
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var em = server.EntMan;
        var flood = server.System<WGFloodSystem>();
        await server.WaitAssertion(() =>
        {
            em.EnsureComponent<WGOceanLayerComponent>(scene.MapUid).Submerged = true;
            EntityUid Hull(int offset, int width)
            {
                var hull = maps.CreateGridEntity(em.GetComponent<TransformComponent>(scene.MapUid).MapID);
                server.System<SharedTransformSystem>().SetLocalPosition(hull.Owner, new Vector2i(offset, 10));
                var deck = new List<(Vector2i, Tile)>();
                for (var x = 0; x < width; x++)
                for (var y = 0; y < width; y++)
                    deck.Add((new Vector2i(x, y), new Tile(tiles["FloorSteel"].TileId)));
                maps.SetTiles(hull.Owner, hull.Comp, deck);
                flood.Wake(hull.Owner);
                return hull.Owner;
            }
            var large = Hull(10, 32);
            var small = Hull(60, 5);
            var scanned = flood.ScannedCells;
            flood.Step();
            Assert.That(flood.ScannedCells - scanned, Is.InRange(1L, 1024L));
            Assert.That(em.GetComponent<WGFloodComponent>(large).InitialIndex, Is.True);
            Assert.That(em.GetComponent<WGFloodComponent>(small).InitialIndex, Is.False);
            int Wet(EntityUid uid) => em.TryGetComponent<WGLiquidSurfaceComponent>(uid, out var surface) ? surface.Columns.Count : 0;
            var corner = Vector2i.Zero;
            var allocations = GC.GetAllocatedBytesForCurrentThread();
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            for (var n = 1; n <= 120; n++)
            {
                flood.Step();
                if (n % 2 == 0)
                    flood.Pump(large, corner, 6);
            }
            var elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(started);
            var bytes = GC.GetAllocatedBytesForCurrentThread() - allocations;
            TestContext.Out.WriteLine($"120 flood steps and 60 draws, {elapsed.TotalMilliseconds:F2} ms, {bytes} B on server thread.");
            Assert.That(Wet(large), Is.EqualTo(1024));
            Assert.That(Wet(small), Is.EqualTo(25));
            // More than 32 pump positions must still reach the opposite corner.
            for (var j = 0; j < 33; j++)
                flood.Pump(large, new Vector2i(j % 6, j / 6), 1500000);
            Assert.That(Wet(large), Is.Zero);
            var grid = em.GetComponent<MapGridComponent>(large);
            var wall = em.SpawnAttachedTo("WallReinforced", maps.GridTileToLocal(large, grid, new Vector2i(12, 12)));
            var block = em.GetComponent<Content.Server.Atmos.Components.AirtightComponent>(wall);
            var airtight = server.System<Content.Server.Atmos.EntitySystems.AirtightSystem>();
            for (var n = 0; n < 160; n++)
            {
                if (n % 4 == 0)
                    airtight.SetAirblocked((wall, block), n % 8 != 0);
                flood.Step();
            }
            Assert.That(Wet(large), Is.GreaterThanOrEqualTo(1023));
            airtight.SetAirblocked((wall, block), false);
            for (var n = 0; n < 12; n++)
                flood.Step();
            var center = new Vector2i(16, 16);
            for (var n = 0; n < 8; n++)
                flood.Pump(large, center, 1500000);
            Assert.That(Wet(large), Is.Zero);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PumpRespectsClosingAndReopeningBulkhead()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var scene = await pair.CreateTestMap();
        var grid = scene.Grid;
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var flood = server.System<WGFloodSystem>();
        await server.WaitAssertion(() =>
        {
            var sea = em.EnsureComponent<WGOceanLayerComponent>(scene.MapUid);
            sea.Submerged = true;
            for (var i = 0; i < 3; i++)
                maps.SetTile(grid, new Vector2i(i, 0), new Tile(tiles["FloorSteel"].TileId));
            flood.Wake(grid);
            for (var i = 0; i < 8; i++)
                flood.Step();
            Assert.That(flood.IntakeStatus(grid, Vector2i.Zero), Is.EqualTo("wg-bilge-ingress"));
            sea.Submerged = false;
            flood.Wake(grid);
            flood.Step();

            var inlet = Vector2i.Zero;
            Assert.That(flood.IntakeStatus(grid, inlet), Is.EqualTo("wg-bilge-isolated"));
            Assert.That(flood.Pump(grid, inlet, 1000)!.Volume.Float(), Is.EqualTo(1000f));
            var wall = em.SpawnAttachedTo("WallReinforced", maps.GridTileToLocal(grid, grid.Comp, Vector2i.Right));
            Assert.That(flood.Pump(grid, inlet, 3000), Is.Null);
            flood.Step();
            Assert.That(flood.Pump(grid, inlet, 3000), Is.Null);
            em.DeleteEntity(wall);
            flood.Step();
            Assert.That(flood.Pump(grid, inlet, 3000)!.Volume.Float(), Is.EqualTo(1000f));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task UnrelatedSealCannotStarvePump()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var scene = await pair.CreateTestMap();
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var flood = server.System<WGFloodSystem>();
        await server.WaitAssertion(() =>
        {
            em.EnsureComponent<WGOceanLayerComponent>(scene.MapUid).Submerged = true;
            var grid = scene.Grid;
            var deck = new List<(Vector2i, Tile)>();
            EntityUid Wall(int x, int y) => em.SpawnAttachedTo("WallReinforced",
                maps.GridTileToLocal(grid, grid.Comp, new Vector2i(x, y)));
            for (var x = 0; x < 22; x++)
            for (var y = 0; y < 22; y++)
                deck.Add((new Vector2i(x, y), new Tile(tiles["FloorSteel"].TileId)));
            maps.SetTiles(grid.Owner, grid.Comp, deck);
            flood.Wake(grid);
            for (var i = 0; i < 22; i++)
            {
                Wall(i, 0);
                Wall(i, 21);
                if (i is 0 or 21)
                    continue;
                if (i != 1)
                    Wall(0, i);
                Wall(21, i);
            }
            Wall(19, 20);
            Wall(20, 19);
            var barrier = Wall(20, 20);
            var seal = em.GetComponent<Content.Server.Atmos.Components.AirtightComponent>(barrier);
            var air = server.System<Content.Server.Atmos.EntitySystems.AirtightSystem>();
            for (var i = 0; i < 150; i++)
                flood.Step();
            Wall(0, 1);
            flood.Step();

            var columns = em.GetComponent<WGLiquidSurfaceComponent>(grid).Columns;
            Assert.That(columns.Count, Is.EqualTo(397));
            var pump = em.SpawnAttachedTo("WGBilgePump", maps.GridTileToLocal(grid, grid.Comp, new Vector2i(1, 1)));
            em.GetComponent<ApcPowerReceiverComponent>(pump).Powered = true;
            var pumps = server.System<WGBilgePumpSystem>();
            for (var i = 0; i < 800; i++)
            {
                air.SetAirblocked((barrier, seal), i % 2 == 1);
                flood.Step();
                flood.Step();
                pumps.Step();
            }
            Assert.That(columns, Is.Empty);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task BrokenIslandGroundDoesNotDropPlayersIntoBedrock()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var biomes = server.System<BiomeSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var layers = new List<EntityUid>();
        EntityUid walker = default, bed = default;
        var at = new Vector2i(3, 3);
        var remote = new Vector2i(192, 192);
        Tile Floor(EntityUid layer, Vector2i index) => maps.GetTileRef(layer, em.GetComponent<MapGridComponent>(layer), index).Tile;
        await PlanetFixture.EnableFeature(pair);
        try
        {
            await server.WaitAssertion(() =>
            {
                var proto = server.ResolveDependency<IPrototypeManager>().Index(Neris);
                var built = server.System<WGPlanetNetworkSystem>().BuildNetwork(proto, Vector2.Zero, "Neris", null);
                var network = em.GetComponent<WGPlanetNetworkComponent>(built!.Value);
                layers.AddRange(network.Layers);
                var top = layers[0];
                bed = network.LowerLayers[0];
                var grid = em.GetComponent<MapGridComponent>(top);
                var lower = em.GetComponent<MapGridComponent>(bed);
                var biome = em.GetComponent<BiomeComponent>(top);
                biomes.WgLoadStairsLanding((top, biome, grid), at);
                biomes.WgLoadStairsLanding((bed, em.GetComponent<BiomeComponent>(bed), lower), at);
                Assert.That(Floor(bed, at).TypeId, Is.EqualTo(tiles["WGIslandBase"].TileId));
                walker = em.SpawnAttachedTo("MobHuman", maps.GridTileToLocal(top, grid, at));
                var breaks = server.System<WGPlanetTileBreakSystem>();
                var space = (ContentTileDefinition) tiles[ContentTileDefinition.SpaceID];
                Assert.That(breaks.BlastTile(maps.GetTileRef(top, grid, at), space), Is.Not.Null);
                maps.SetTile(top, grid, at, Tile.Empty);
                maps.SetTile(bed, lower, at, Tile.Empty);
                maps.SetTile(top, grid, at + Vector2i.Right, Tile.Empty);
                maps.SetTile(top, grid, at + Vector2i.Right, new Tile(tiles["FloorSteel"].TileId));
                biomes.WgLoadChunk((top, biome, grid), remote);
                Assert.That(biomes.WgUnloadChunk((top, biome, grid), remote), Is.True);
            });
            await server.WaitRunTicks(pair.SecondsToTicks(1));
            await server.WaitAssertion(() =>
            {
                var top = layers[0];
                Assert.That(Floor(top, at).IsEmpty, Is.False);
                Assert.That(Floor(bed, at).TypeId, Is.EqualTo(tiles["WGIslandBase"].TileId));
                Assert.That(em.GetComponent<TransformComponent>(walker).MapUid, Is.EqualTo(top));
                Assert.That(Floor(top, at + Vector2i.Right).TypeId, Is.EqualTo(tiles["FloorSteel"].TileId));
                Assert.That(Floor(top, remote).IsEmpty, Is.True);
            });
        }
        finally
        {
            if (layers.Count > 0)
                await PlanetFixture.Teardown(pair, layers);
        }
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PumpOnSeabedDrainsBuiltRoomAndBreachesRefloodIt()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var biomes = server.System<BiomeSystem>();
        var flood = server.System<WGFloodSystem>();
        var pumps = server.System<WGBilgePumpSystem>();
        var liquids = server.System<WGLiquidSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var layers = new List<EntityUid>();
        var at = new Vector2i(64, 64);
        EntityUid bed = default, wall = default, diver = default, pump = default;
        NetEntity observer = default;
        void CheckWaterline(bool wet)
        {
            var client = pair.Client;
            var uid = client.EntMan.GetEntity(observer);
            client.System<Content.Client._Mono.Tiles.TileEntityShaderSystem>().FrameUpdate(0f);
            var sprites = client.System<Robust.Client.GameObjects.SpriteSystem>();
            Assert.That(sprites.HasPostShader(uid, "TileEntityShader"), Is.EqualTo(wet));
        }

        void Advance(int steps)
        {
            for (var i = 0; i < steps; i++)
                flood.Step();
            liquids.Update(0f);
        }

        await PlanetFixture.EnableFeature(pair);
        try
        {
            await server.WaitAssertion(() =>
            {
                var proto = server.ResolveDependency<IPrototypeManager>().Index(Neris);
                var built = server.System<WGPlanetNetworkSystem>().BuildNetwork(proto, Vector2.Zero, "Neris", null);
                var network = em.GetComponent<WGPlanetNetworkComponent>(built!.Value);
                layers.AddRange(network.Layers);
                bed = network.LowerLayers[0];
                var grid = em.GetComponent<MapGridComponent>(bed);
                var top = layers[0];
                var surface = em.GetComponent<MapGridComponent>(top);
                biomes.WgLoadStairsLanding((top, em.GetComponent<BiomeComponent>(top), surface), at);
                biomes.WgLoadStairsLanding((bed, em.GetComponent<BiomeComponent>(bed), grid), at);
                var scanned = flood.ScannedCells;
                EntityCoordinates Point(Vector2i cell) => maps.GridTileToLocal(bed, grid, cell);
                for (var x = -1; x <= 3; x++)
                for (var y = -1; y <= 1; y++)
                {
                    var cell = at + new Vector2i(x, y);
                    maps.SetTile(top, surface, cell, new Tile(tiles["WGSea"].TileId));
                    if (x != -1)
                        maps.SetTile(bed, grid, cell, new Tile(tiles["FloorSteel"].TileId));
                    if (y != 0 || x is -1 or 3)
                    {
                        var barrier = em.SpawnAttachedTo("WallReinforced", Point(cell));
                        if (x == -1 && y == 0)
                            wall = barrier;
                    }
                }

                pump = em.SpawnAttachedTo("WGBilgePump", Point(at));
                diver = em.SpawnAttachedTo("MobHuman", Point(at));
                server.PlayerMan.SetAttachedEntity(pair.Player!, diver);
                observer = em.GetNetEntity(diver);
                Advance(12);
                var state = em.GetComponent<WGFloodComponent>(bed);
                Assert.That(flood.ScannedCells - scanned, Is.LessThan(256));
                Assert.That(state.Deck.Count, Is.EqualTo(3));
                Assert.That(flood.IntakeStatus(bed, at), Is.EqualTo("wg-bilge-isolated"));
                Assert.That(flood.IntakeStatus(bed, at + new Vector2i(-2, 0)), Is.EqualTo("wg-bilge-seabed"));
                Assert.That(liquids.HeadUnder(diver, liquids.Contact(diver)), Is.True);
                var power = em.GetComponent<ApcPowerReceiverComponent>(pump);
                power.Powered = false;
                pumps.Step();
                Assert.That(state.Water[at].Float(), Is.EqualTo(1000f));
            });
            await pair.RunTicksSync(pair.SecondsToTicks(1));
            await pair.Client.WaitAssertion(() => CheckWaterline(true));
            await server.WaitAssertion(() =>
            {
                var state = em.GetComponent<WGFloodComponent>(bed);
                em.GetComponent<ApcPowerReceiverComponent>(pump).Powered = true;
                pumps.Step();
                Assert.That(state.Water[at].Float(), Is.EqualTo(500f));
                for (var i = 0; i < 5; i++)
                    pumps.Step();
                Advance(8);
                Assert.That(state.Water, Is.Empty);
                Assert.That(liquids.HeadUnder(diver, liquids.Contact(diver)), Is.False);
                Assert.That(liquids.Swimming(diver), Is.False);
                Assert.That(server.System<WGSeaSpillSystem>().Immersion(diver, out _), Is.Null);
                Assert.That(server.System<WGOceanSystem>().TryCross(diver, true), Is.False);
            });
            await pair.RunTicksSync(pair.SecondsToTicks(1));
            await pair.Client.WaitAssertion(() =>
            {
                var uid = pair.Client.EntMan.GetEntity(observer);
                var view = pair.Client.System<Content.Client._WG.Liquids.WGLiquidImmersionSystem>().Sample(uid);
                Assert.That(view.Submerged, Is.Zero);
                Assert.That(view.Feet, Is.Zero);
                CheckWaterline(false);
            });
            await server.WaitAssertion(() =>
            {
                var grid = em.GetComponent<MapGridComponent>(bed);
                var state = em.GetComponent<WGFloodComponent>(bed);
                em.GetComponent<ApcPowerReceiverComponent>(pump).Powered = false;
                var middle = maps.GridTileToLocal(bed, grid, at + Vector2i.Right);
                var door = em.SpawnAttachedTo("Airlock", middle);
                Advance(4);
                Assert.That(state.Deck.Count, Is.EqualTo(2));
                var seal = em.GetComponent<Content.Server.Atmos.Components.AirtightComponent>(door);
                server.System<Content.Server.Atmos.EntitySystems.AirtightSystem>().SetAirblocked((door, seal), false);
                Advance(8);
                Assert.That(state.Deck.Count, Is.EqualTo(3));
                Assert.That(state.Water, Is.Empty, "Opening an interior door between dry rooms must not create water.");
                em.DeleteEntity(door);
                em.DeleteEntity(wall);
                Advance(16);
                Assert.That(flood.IntakeStatus(bed, at), Is.EqualTo("wg-bilge-ingress"));
                Assert.That(state.Water.Count, Is.EqualTo(3));
                Assert.That(liquids.HeadUnder(diver, liquids.Contact(diver)), Is.True);
                em.SpawnAttachedTo("WallReinforced", maps.GridTileToLocal(bed, grid, at + Vector2i.Left));
                Advance(8);
                Assert.That(flood.Pump(bed, at, 4000)?.Volume.Float(), Is.EqualTo(3000f));
                Advance(8);
                Assert.That(state.Water, Is.Empty);
                var hole = at + Vector2i.Right;
                maps.SetTile(bed, grid, hole, new Tile(tiles["WGChannelBed"].TileId));
                Advance(12);
                Assert.That(state.Water.Count, Is.EqualTo(2));
                Assert.That(liquids.OpenSea(bed, hole), Is.True);
                Assert.That(flood.Pump(bed, hole, 1000), Is.Null);
                maps.SetTile(bed, grid, hole, new Tile(tiles["FloorSteel"].TileId));
                Advance(12);
                Assert.That(flood.Pump(bed, at, 4000)?.Volume.Float(), Is.EqualTo(3000f));
                Advance(12);
                Assert.That(state.Water, Is.Empty);
                server.PlayerMan.SetAttachedEntity(pair.Player!, null);
            });
        }
        finally
        {
            if (layers.Count > 0)
                await PlanetFixture.Teardown(pair, layers);
        }
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FloodingAndSinking()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var biomes = server.System<BiomeSystem>();
        var maps = server.System<SharedMapSystem>();
        var layers = new List<EntityUid>();
        await PlanetFixture.EnableFeature(pair);
        try
        {
            await server.WaitAssertion(() =>
            {
                var proto = server.ResolveDependency<IPrototypeManager>().Index(Neris);
                var built = server.System<WGPlanetNetworkSystem>().BuildNetwork(proto, Vector2.Zero, "Neris", null);
                Assert.That(built, Is.Not.Null);
                var network = em.GetComponent<WGPlanetNetworkComponent>(built!.Value);
                layers.AddRange(network.Layers);
                Assert.That(network.LowerLayers.Count, Is.EqualTo(1));
                var ground = layers[0];
                var below = network.LowerLayers[0];
                var flood = server.System<WGFloodSystem>();
                var tiles = server.ResolveDependency<ITileDefinitionManager>();
                var grid = em.GetComponent<MapGridComponent>(ground);
                var bed = em.GetComponent<MapGridComponent>(below);
                var biome = em.GetComponent<BiomeComponent>(ground);
                var lower = em.GetComponent<BiomeComponent>(below);
                var origin = new Vector2i(3, 3);
                biomes.WgLoadStairsLanding((ground, biome, grid), origin);
                biomes.WgLoadStairsLanding((below, lower, bed), origin);
                TransformComponent Xform(EntityUid uid) => em.GetComponent<TransformComponent>(uid);
                var hull = maps.CreateGridEntity(Xform(ground).MapID);
                server.System<SharedTransformSystem>().SetLocalPosition(hull.Owner, origin);
                var deck = new List<(Vector2i, Tile)>();
                var sea = new Tile(tiles["WGSeaTrench"].TileId);
                for (var x = 0; x < 5; x++)
                for (var y = 0; y < 5; y++)
                {
                    var at = new Vector2i(x, y);
                    maps.SetTile(ground, grid, origin + at, sea);
                    deck.Add((at, new Tile(tiles["FloorSteel"].TileId)));
                }
                maps.SetTiles(hull.Owner, hull.Comp, deck);
                EntityCoordinates OnDeck(int x, int y) => maps.GridTileToLocal(hull.Owner, hull.Comp, new Vector2i(x, y));
                for (var x = 0; x < 5; x++)
                for (var y = 0; y < 5; y++)
                {
                    if ((x is 0 or 4 || y is 0 or 4) && (x != 0 || y != 2))
                        em.SpawnAttachedTo("WallReinforced", OnDeck(x, y));
                }
                var patch = em.SpawnAttachedTo("WallReinforced", OnDeck(0, 2));
                var rider = em.SpawnAttachedTo("MobHuman", OnDeck(2, 2));
                var cargo = em.SpawnAttachedTo("Crowbar", OnDeck(2, 3));
                var cabin = new Vector2i(2, 2);
                void Advance(int steps)
                {
                    for (var n = 0; n < steps; n++)
                        flood.Step();
                }

                Assert.That(flood.WaterImpact(hull, 10f), Is.EqualTo(7f).Within(0.01f));
                maps.SetTile(ground, grid, origin, new Tile(tiles["WGBeachSand"].TileId));
                Assert.That(flood.WaterImpact(hull, 10f), Is.EqualTo(10f));
                Advance(1);
                Assert.That(em.HasComponent<WGFloodComponent>(hull.Owner), Is.True, "One supported corner cannot beach a whole hull.");
                maps.SetTile(ground, grid, origin, sea);
                Advance(16);
                Assert.That(em.HasComponent<WGFloodComponent>(hull.Owner), Is.True);
                Assert.That(flood.Pump(hull.Owner, cabin, 10000), Is.Null);
                Assert.That(Xform(hull.Owner).MapUid, Is.EqualTo(ground));

                em.DeleteEntity(patch);
                Advance(6);
                patch = em.SpawnAttachedTo("WallReinforced", OnDeck(0, 2));
                Advance(1);
                Assert.That(flood.Pump(hull.Owner, cabin, 10000)?.Volume.Float(), Is.Positive);
                Advance(16);
                Assert.That(Xform(hull.Owner).MapUid, Is.EqualTo(ground));
                Assert.That(flood.Pump(hull.Owner, cabin, 10000), Is.Null);

                var diver = em.SpawnAttachedTo("MobHuman", maps.GridTileToLocal(below, bed, origin + cabin));
                em.DeleteEntity(patch);
                var spawned = new List<EntityUid>();
                void Spawned(Entity<MetaDataComponent> ent) => spawned.Add(ent.Owner);
                em.EntityInitialized += Spawned;
                try
                {
                    Advance(20);
                    Assert.That(Xform(hull.Owner).MapUid, Is.EqualTo(ground), "A diver blocks the descent.");
                    Assert.That(flood.Pump(hull.Owner, cabin, 1)?.Volume.Float(), Is.EqualTo(1f));
                    em.DeleteEntity(diver);
                    Advance(16);
                }
                finally
                {
                    em.EntityInitialized -= Spawned;
                }
                Assert.That(Xform(hull.Owner).MapUid, Is.EqualTo(below));
                Assert.That(spawned, Is.Empty);
                Assert.That(Xform(rider).GridUid, Is.EqualTo(hull.Owner));
                Assert.That(Xform(cargo).GridUid, Is.EqualTo(hull.Owner));
                Assert.That(Xform(rider).MapUid, Is.EqualTo(below));
                Assert.That(em.HasComponent<Content.Server._NF.Shuttles.Components.ForceAnchorComponent>(hull.Owner), Is.True);
                Assert.That(em.GetComponent<Robust.Shared.Physics.Components.PhysicsComponent>(hull.Owner).BodyType,
                    Is.EqualTo(Robust.Shared.Physics.BodyType.Static));
                Assert.That(server.System<Content.Server._CE.ZLevels.Core.CEZLevelsSystem>().WgIsFlyableGrid(hull.Owner), Is.False);

                // A wreck comes back up only once every sealed room is dry and the water over it is clear.
                Advance(16);
                Assert.That(Xform(hull.Owner).MapUid, Is.EqualTo(below), "A breached hull stays down.");
                var seal = em.SpawnAttachedTo("WallReinforced", OnDeck(0, 2));
                Advance(16);
                Assert.That(Xform(hull.Owner).MapUid, Is.EqualTo(below), "A sealed room still full of water keeps it down.");
                foreach (var (at, _) in deck)
                {
                    foreach (var anchored in maps.GetAnchoredEntities(ground, grid, origin + at).ToList())
                        em.DeleteEntity(anchored);
                }

                var overhead = maps.GridTileToLocal(ground, grid, origin + cabin);
                var swimmer = em.SpawnAttachedTo("MobHuman", overhead);
                var minds = server.System<Content.Server.Mind.MindSystem>();
                var mind = minds.CreateMind(null);
                minds.TransferTo(mind.Owner, swimmer, mind: mind.Comp);
                var sunk = em.GetComponent<WGSunkHullComponent>(hull.Owner);
                void PumpDry()
                {
                    Assert.That(flood.Pump(hull.Owner, cabin, 10000)?.Volume.Float(), Is.Positive);
                    Advance(16);
                    Assert.That(flood.Pump(hull.Owner, cabin, 10000), Is.Null);
                }

                PumpDry();
                Assert.That(Xform(hull.Owner).MapUid, Is.EqualTo(below), "A living player overhead keeps it down.");
                Assert.That(sunk.Told, Is.EqualTo("wg-hull-refloat-blocked"));

                // Flooded again and repaired, the next thing in the way is told again.
                em.DeleteEntity(seal);
                Advance(16);
                Assert.That(sunk.Told, Is.Null, "A wreck that took water again would not tell its crew of the next block.");
                em.SpawnAttachedTo("WallReinforced", OnDeck(0, 2));
                Advance(16);
                PumpDry();
                Assert.That(sunk.Told, Is.EqualTo("wg-hull-refloat-blocked"));

                // A step too busy to look for water starts the dry count over.
                var state = em.GetComponent<WGFloodComponent>(hull.Owner);
                sunk.DrySteps = 5;
                for (var n = 0; n < 2048; n++)
                    state.Pending.Enqueue(new Vector2i(1000 + n, 1000));
                Advance(1);
                Assert.That(state.Pending, Is.Not.Empty, "Precondition: the step was cut short.");
                Assert.That(sunk.DrySteps, Is.Zero, "Dry steps from before a skipped one still counted.");

                // An outrigger puts open water inside the hull's bounds, where neither a swimmer nor a raft is in its way.
                var outrigger = new List<(Vector2i, Tile)>();
                for (var x = 5; x < 8; x++)
                for (var y = 0; y < 5; y++)
                {
                    var at = new Vector2i(x, y);
                    maps.SetTile(ground, grid, origin + at, sea);
                    foreach (var anchored in maps.GetAnchoredEntities(ground, grid, origin + at).ToList())
                        em.DeleteEntity(anchored);
                    if (y == 0)
                        outrigger.Add((at, new Tile(tiles["FloorSteel"].TileId)));
                }
                maps.SetTiles(hull.Owner, hull.Comp, outrigger);
                var bystander = em.SpawnAttachedTo("MobHuman", maps.GridTileToLocal(ground, grid, origin + new Vector2i(6, 2)));
                var witness = minds.CreateMind(null);
                minds.TransferTo(witness.Owner, bystander, mind: witness.Comp);
                var raft = maps.CreateGridEntity(Xform(ground).MapID);
                server.System<SharedTransformSystem>().SetLocalPosition(raft.Owner, origin + new Vector2i(6, 4));
                maps.SetTile(raft.Owner, raft.Comp, Vector2i.Zero, new Tile(tiles["FloorSteel"].TileId));
                Advance(16);
                Assert.That(Xform(hull.Owner).MapUid, Is.EqualTo(below), "The living player overhead still keeps it down.");

                server.System<Content.Shared.Mobs.Systems.MobStateSystem>()
                    .ChangeMobState(swimmer, Content.Shared.Mobs.MobState.Dead);
                em.SpawnAttachedTo("MobCarp", overhead);
                Advance(16);
                Assert.That(Xform(hull.Owner).MapUid, Is.EqualTo(ground),
                    "A body and a fish overhead, or a player and a raft beside it, held the dry hull down.");
                em.DeleteEntity(raft.Owner);
                em.DeleteEntity(bystander);
                Assert.That(Xform(rider).MapUid, Is.EqualTo(ground));
                Assert.That(em.HasComponent<Content.Server._NF.Shuttles.Components.ForceAnchorComponent>(hull.Owner), Is.False);
                Assert.That(em.GetComponent<Robust.Shared.Physics.Components.PhysicsComponent>(hull.Owner).BodyType,
                    Is.EqualTo(Robust.Shared.Physics.BodyType.Dynamic));
                Assert.That(server.System<Content.Server._CE.ZLevels.Core.CEZLevelsSystem>().WgIsFlyableGrid(hull.Owner), Is.True);

                // A separate, pre-anchored base activates from map initialization without a ship landing.
                var station = maps.CreateGridEntity(Xform(below).MapID);
                server.System<SharedTransformSystem>().SetLocalPosition(station.Owner, origin + new Vector2i(12, 0));
                em.EnsureComponent<Content.Server._NF.Shuttles.Components.ForceAnchorComponent>(station.Owner);
                maps.SetTiles(station.Owner, station.Comp, deck);
                var bulkheads = new List<EntityUid>();
                foreach (var side in new[] { Vector2i.Left, Vector2i.Right, Vector2i.Up, Vector2i.Down })
                {
                    var cell = maps.GridTileToLocal(station.Owner, station.Comp, cabin + side);
                    bulkheads.Add(em.SpawnAttachedTo("WallReinforced", cell));
                }
                Advance(16);
                Assert.That(em.GetComponent<Robust.Shared.Physics.Components.PhysicsComponent>(station.Owner).BodyType,
                    Is.EqualTo(Robust.Shared.Physics.BodyType.Static));
                Assert.That(flood.Pump(station.Owner, Vector2i.Zero, 250)?.Volume.Float(), Is.EqualTo(250f));
                Assert.That(flood.Pump(station.Owner, cabin, 1000), Is.Null);
                em.DeleteEntity(bulkheads[0]);
                Advance(16);
                var pump = em.SpawnAttachedTo("WGBilgePump", maps.GridTileToLocal(station.Owner, station.Comp, cabin));
                var pumps = server.System<WGBilgePumpSystem>();
                var power = em.GetComponent<ApcPowerReceiverComponent>(pump);
                var deckWater = em.GetComponent<WGLiquidSurfaceComponent>(station.Owner).Columns;
                Assert.That(deckWater[cabin].Depth, Is.EqualTo(1f));
                em.SpawnAttachedTo("WallReinforced", maps.GridTileToLocal(station.Owner, station.Comp, cabin + Vector2i.Left));
                Advance(1);
                power.Powered = false;
                pumps.Step();
                Assert.That(deckWater[cabin].Depth, Is.EqualTo(1f));
                power.Powered = true;
                pumps.Step();
                Assert.That(deckWater[cabin].Depth, Is.EqualTo(0.5f));
                pumps.Step();
                Advance(8);
                Assert.That(deckWater.ContainsKey(cabin), Is.False);
                Assert.That(deckWater[Vector2i.Zero].Depth, Is.EqualTo(1f));
                Assert.That(Xform(station.Owner).MapUid, Is.EqualTo(below));
            });
        }
        finally
        {
            if (layers.Count > 0)
                await PlanetFixture.Teardown(pair, layers);
        }
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RoundTrip()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var biomes = server.System<BiomeSystem>();
        var levels = server.System<WGOceanSystem>();
        var maps = server.System<SharedMapSystem>();
        var layers = new List<EntityUid>();
        var diver = EntityUid.Invalid;
        var diveAt = Vector2i.Zero;
        var cargo = EntityUid.Invalid;
        var bag = EntityUid.Invalid;
        var below = EntityUid.Invalid;
        EntityUid lab = default, outer = default, inner = default;
        var bilge = new Vector2i(-2, 0);
        var chamber = new Vector2i(3, -4);
        var doors = server.System<SharedDoorSystem>();
        await PlanetFixture.EnableFeature(pair);
        try
        {
            await server.WaitAssertion(() =>
            {
                var proto = server.ResolveDependency<IPrototypeManager>().Index(Neris);
                var built = server.System<WGPlanetNetworkSystem>().BuildNetwork(proto, Vector2.Zero, "Neris", null);
                Assert.That(built, Is.Not.Null);
                var network = em.GetComponent<WGPlanetNetworkComponent>(built!.Value);
                layers.AddRange(network.Layers);
                Assert.That(network.LowerLayers.Count, Is.EqualTo(1));
                var ground = layers[0];
                below = network.LowerLayers[0];
                var atmos = server.System<Content.Server.Atmos.EntitySystems.AtmosphereSystem>();
                var seabed = atmos.GetTileMixture(null, below, Vector2i.Zero)!;
                Assert.That(seabed.Pressure, Is.InRange(175f, 185f));
                Assert.That(seabed.GetMoles(Gas.Oxygen), Is.Zero);
                var grid = em.GetComponent<MapGridComponent>(ground);
                var biome = em.GetComponent<BiomeComponent>(ground);
                biomes.WgLoadStairsLanding((ground, biome, grid), Vector2i.Zero);
                var water = server.System<WGLiquidSystem>();
                var lower = em.GetComponent<BiomeComponent>(below);
                var turf = server.System<TurfSystem>();
                // Repaint an existing tile before the corresponding seabed chunk streams in.
                var bedGrid = em.GetComponent<MapGridComponent>(below);
                var tiles = server.ResolveDependency<ITileDefinitionManager>();
                var brush = new Vector2i(1, 1);
                var aquatic = server.System<WGAquaticSystem>();
                var forage = server.System<WGForagingSystem>();
                Assert.That(forage.IsDryGround((ground, biome, grid), brush), Is.True);
                Assert.That(aquatic.Depth(ground, Vector2i.Zero), Is.Zero);
                maps.SetTile(ground, grid, brush, new Tile(tiles["WGSeaReef"].TileId, variant: 5));
                biomes.WgLoadSeabedTile((below, lower, bedGrid), brush);
                Tile Bottom() => maps.GetTileRef(below, bedGrid, brush).Tile;
                Assert.That(Bottom(), Is.EqualTo(new Tile(tiles["WGReefBed"].TileId, variant: 5)));
                Assert.That(forage.IsDryGround((ground, biome, grid), brush), Is.False);
                Assert.That(forage.IsDryGround((below, lower, bedGrid), brush), Is.False);
                maps.SetTile(ground, grid, brush, new Tile(tiles["WGSeaTrench"].TileId));
                Assert.That(Bottom().TypeId, Is.EqualTo(tiles["WGTrenchBed"].TileId));
                Assert.That(aquatic.Depth(below, brush), Is.EqualTo(8f));
                var sea = server.System<WGSeaSpillSystem>();
                Assert.That(sea.Absorb(maps.GetTileRef(below, bedGrid, brush), new Solution("Blood", 30)), Is.True);
                Assert.That(sea.At(below, brush)?.Volume.Float(), Is.EqualTo(30f));
                Assert.That(sea.Scent(below, brush), Is.Not.Null);
                Assert.That(sea.Scent(ground, brush), Is.Null);
                Assert.That(water.At(below, brush, Bottom()).Depth, Is.Zero);
                sea.Step();
                Assert.That(sea.At(below, brush)?.Volume.Float(), Is.EqualTo(20f));
                maps.SetTile(ground, grid, brush, new Tile(tiles["WGBeachSand"].TileId));
                Assert.That(Bottom().TypeId, Is.EqualTo(tiles["WGIslandBase"].TileId));
                Assert.That(forage.IsDryGround((below, lower, bedGrid), brush), Is.False);
                Assert.That(forage.IsDryGround((ground, biome, grid), brush), Is.True);
                Assert.That(sea.At(below, brush), Is.Null);
                maps.SetTile(below, bedGrid, brush, new Tile(tiles["FloorSteel"].TileId));
                maps.SetTile(ground, grid, brush, new Tile(tiles["WGSea"].TileId));
                Assert.That(Bottom().TypeId, Is.EqualTo(tiles["FloorSteel"].TileId));

                var inland = new Vector2i(3, 3);
                maps.SetTile(ground, grid, inland, new Tile(tiles["WGBasin"].TileId));
                server.System<WGBasinSystem>().TryPour(maps.GetTileRef(ground, grid, inland), new Solution("Water", 1000));
                Assert.That(forage.IsDryGround((ground, biome, grid), inland), Is.False);
                var bather = em.SpawnAttachedTo("MobHuman", maps.GridTileToLocal(ground, grid, inland));
                Assert.That(water.Contact(bather).Depth, Is.EqualTo(1f));
                Assert.That(levels.TryCross(bather, false), Is.False);
                em.DeleteEntity(bather);

                var radar = em.GetComponent<WGOrbitLayerComponent>(layers[^1]);
                biomes.TryGetBiomeTile(Vector2i.Zero, radar.RadarLayers, radar.RadarSeed,
                    (Entity<MapGridComponent>?) null, out var centre);
                Assert.That(turf.GetContentTileDefinition(centre!.Value).WGLiquidDepth, Is.Zero);
                // The shoreline meanders. Walk out from the landing pad to the last dry tile.
                foreach (var direction in new[] { Vector2i.Up, Vector2i.Right, Vector2i.Down, Vector2i.Left })
                {
                    var distance = 31;
                    var limit = direction == Vector2i.Up ? 65 : 45;
                    while (distance < limit && !biomes.WgIsWater((ground, biome), direction * distance))
                        distance++;
                    Assert.That(distance, Is.LessThan(limit));
                    biomes.TryGetBiomeTile(direction * (distance - 1), biome.Layers, biome.Seed,
                        (Entity<MapGridComponent>?) null, out var shore);
                    Assert.That(turf.GetContentTileDefinition(shore!.Value).ID, Is.EqualTo("WGBeachSand"));
                }
                var depths = new HashSet<float>();
                for (var x = -96; x <= 96; x += 2)
                for (var y = -96; y <= 96; y += 2)
                {
                    var at = new Vector2i(x, y);
                    biomes.TryGetBiomeTile(at, biome.Layers, biome.Seed, (Entity<MapGridComponent>?) null, out var surface);
                    biomes.TryGetBiomeTile(at, lower.Layers, lower.Seed, (Entity<MapGridComponent>?) null, out var bottom);
                    var depth = turf.GetContentTileDefinition(surface!.Value).WGLiquidDepth;
                    if (x * x + y * y <= 31 * 31)
                        Assert.That(depth, Is.Zero, $"Wet landing at {at}");
                    if (depth <= 0f)
                        continue;
                    depths.Add(depth);
                    Assert.That(turf.GetContentTileDefinition(bottom!.Value).WGBedDepth, Is.EqualTo(depth), $"Depth mismatch at {at}");
                    Assert.That(bottom.Value.Variant, Is.EqualTo(surface.Value.Variant));
                    if (depth > 1f && diveAt == Vector2i.Zero)
                        diveAt = at;
                }
                Assert.That(depths, Is.EquivalentTo(new[] { 0.25f, 0.85f, 3f, 8f }));
                Assert.That(biomes.WgIsWater((ground, biome), Vector2i.Zero), Is.False);
                biomes.WgLoadStairsLanding((ground, biome, grid), diveAt);
                Assert.That(biomes.WgIsWater((ground, biome), diveAt), Is.True);
                diver = em.SpawnAttachedTo("MobHuman", maps.GridTileToLocal(ground, grid, diveAt));
                var bridge = em.SpawnAttachedTo("Catwalk", maps.GridTileToLocal(ground, grid, diveAt));
                Assert.That(water.Contact(diver).Depth, Is.Zero);
                Assert.That(levels.TryCross(diver, false), Is.False);
                server.PlayerMan.SetAttachedEntity(pair.Player!, diver);
                levels.Update(0f);
                Assert.That(em.HasComponent<WGSwimmerActionComponent>(diver), Is.False);
                em.DeleteEntity(bridge);
                water.Refresh(diver);
                water.Update(0f);
                levels.Update(0f);
                var action = em.GetComponent<WGSwimmerActionComponent>(diver).Action!.Value;
                var swim = em.GetComponent<InstantActionComponent>(action);
                var actions = server.System<SharedActionsSystem>();
                var timing = server.ResolveDependency<IGameTiming>();
                Assert.That(swim.AttachedEntity, Is.EqualTo(diver));
                Assert.That(swim.Toggled, Is.False);
                var bottomGrid = em.GetComponent<MapGridComponent>(below);
                biomes.WgLoadStairsLanding((below, lower, bottomGrid), diveAt);
                var obstruction = em.SpawnAttachedTo("WallReinforced", maps.GridTileToLocal(below, bottomGrid, diveAt));
                Assert.That(levels.TryCross(diver, false), Is.False);
                em.DeleteEntity(obstruction);
                var stamina = em.GetComponent<StaminaComponent>(diver);
                stamina.StaminaDamage = 30f;
                stamina.NextUpdate = timing.CurTime;
                actions.PerformAction(diver, null, action, swim, swim.BaseEvent, timing.CurTime, false);
                Assert.That(swim.Toggled, Is.False);
            });
            await server.WaitRunTicks(pair.SecondsToTicks(1.9f));
            await server.WaitAssertion(() =>
            {
                var ground = layers[0];
                var grid = em.GetComponent<MapGridComponent>(ground);
                var action = em.GetComponent<WGSwimmerActionComponent>(diver).Action!.Value;
                var swim = em.GetComponent<InstantActionComponent>(action);
                var timing = server.ResolveDependency<IGameTiming>();
                var stamina = em.GetComponent<StaminaComponent>(diver);
                Assert.That(swim.Toggled, Is.True);
                Assert.That(stamina.NextUpdate, Is.GreaterThan(timing.CurTime));
                Assert.That(em.GetComponent<TransformComponent>(diver).MapUid, Is.EqualTo(below));
                var breath = new InhaleLocationEvent();
                em.EventBus.RaiseLocalEvent(diver, ref breath);
                Assert.That(breath.Gas?.GetMoles(Gas.WaterVapor), Is.Positive);
                Assert.That(breath.Gas?.GetMoles(Gas.Oxygen), Is.Zero);
                var supplied = new GasMixture(0.5f);
                var gear = new InhaleLocationEvent(supplied);
                em.EventBus.RaiseLocalEvent(diver, ref gear);
                Assert.That(gear.Gas, Is.SameAs(supplied));
                var obstruction = em.SpawnAttachedTo("WallReinforced", maps.GridTileToLocal(ground, grid, diveAt));
                Assert.That(levels.TryCross(diver, true), Is.False);
                var bed = em.GetComponent<MapGridComponent>(below);
                cargo = em.SpawnAttachedTo("CrateGenericSteel", maps.GridTileToLocal(below, bed, diveAt));
                Assert.That(levels.TryLift(diver), Is.False);
                Assert.That(levels.TryLift(cargo), Is.False);
                em.DeleteEntity(obstruction);
                var coords = maps.GridTileToLocal(below, bed, diveAt);
                server.System<SharedTransformSystem>().SetCoordinates(diver,
                    maps.GridTileToLocal(below, bed, diveAt + Vector2i.Right));
                bag = em.SpawnAttachedTo("WGLiftBag", coords);
                Assert.That(server.System<Content.Shared.Hands.EntitySystems.SharedHandsSystem>().TryPickupAnyHand(diver, bag), Is.True);
                var use = new Content.Shared.Interaction.AfterInteractEvent(diver, bag, cargo, coords, true);
                em.EventBus.RaiseLocalEvent(bag, use);
                Assert.That(use.Handled, Is.True);
                Assert.That(em.GetComponent<TransformComponent>(cargo).MapUid, Is.EqualTo(below));
            });
            await server.WaitRunTicks(pair.SecondsToTicks(2.3f));
            await server.WaitAssertion(() =>
            {
                var ground = layers[0];
                var bed = em.GetComponent<MapGridComponent>(below);
                var action = em.GetComponent<WGSwimmerActionComponent>(diver).Action!.Value;
                var swim = em.GetComponent<InstantActionComponent>(action);
                var timing = server.ResolveDependency<IGameTiming>();
                var actions = server.System<SharedActionsSystem>();
                Assert.That(em.EntityExists(bag), Is.False);
                Assert.That(em.GetComponent<TransformComponent>(cargo).MapUid, Is.EqualTo(ground));
                Assert.That(levels.TryLift(cargo), Is.False);
                Assert.That(em.HasComponent<WGBuoyantComponent>(cargo), Is.True);
                server.System<SharedTransformSystem>().SetCoordinates(diver, maps.GridTileToLocal(below, bed, diveAt));
                // The raised crate blocks this exact ascent tile until moved.
                em.DeleteEntity(cargo);
                cargo = em.SpawnAttachedTo("Crowbar", maps.GridTileToLocal(below, bed, diveAt));
                Assert.That(levels.TryLift(cargo), Is.True);
                actions.PerformAction(diver, null, action, swim, swim.BaseEvent, timing.CurTime, false);
                Assert.That(swim.Toggled, Is.True);
            });
            await server.WaitRunTicks(pair.SecondsToTicks(1.9f));
            await server.WaitAssertion(() =>
            {
                var ground = layers[0];
                var grid = em.GetComponent<MapGridComponent>(ground);
                var action = em.GetComponent<WGSwimmerActionComponent>(diver).Action!.Value;
                var swim = em.GetComponent<InstantActionComponent>(action);
                var water = server.System<WGLiquidSystem>();
                var biome = em.GetComponent<BiomeComponent>(ground);
                var tiles = server.ResolveDependency<ITileDefinitionManager>();
                Assert.That(swim.Toggled, Is.False);
                Assert.That(em.GetComponent<TransformComponent>(diver).MapUid, Is.EqualTo(ground));
                Assert.That(em.GetComponent<TransformComponent>(cargo).MapUid, Is.EqualTo(ground));
                em.DeleteEntity(cargo);
                var transform = server.System<SharedTransformSystem>();
                transform.SetCoordinates(diver, maps.GridTileToLocal(ground, grid, Vector2i.Zero));
                water.Refresh(diver);
                water.Update(0f);
                levels.Update(0f);
                Assert.That(swim.AttachedEntity, Is.Null);
                transform.SetCoordinates(diver, maps.GridTileToLocal(ground, grid, diveAt));
                water.Update(0f);
                levels.Update(0f);
                Assert.That(swim.AttachedEntity, Is.EqualTo(diver));
                Assert.That(em.GetComponent<WGSwimmerActionComponent>(diver).Action, Is.EqualTo(action));
                server.PlayerMan.SetAttachedEntity(pair.Player!, null);
                var bed = em.GetComponent<MapGridComponent>(below);
                var spot = Vector2i.Zero;
                var original = maps.GetTileRef(below, bed, spot).Tile;
                maps.SetTile(below, bed, spot, new Tile(tiles["WGReefBed"].TileId));
                Assert.That(levels.TryGather(diver, below, spot), Is.False);
                transform.SetCoordinates(diver, maps.GridTileToLocal(below, bed, spot));
                Assert.That(levels.TryGather(diver, below, spot), Is.True);
                Assert.That(levels.TryGather(diver, below, spot), Is.False);
                foreach (var layer in new[] { ground, below })
                    Assert.That(em.GetComponent<WGHarvestedBedComponent>(layer).Picked.Contains(spot), Is.True);
                maps.SetTile(below, bed, spot, original);
                em.DeleteEntity(diver);

                for (var x = -64; x <= 64; x += 8)
                for (var y = -64; y <= 64; y += 8)
                    biomes.WgLoadStairsLanding((ground, biome, grid), new Vector2i(x, y));
                biomes.WgLoadStairsLanding((ground, biome, grid), new Vector2i(-108, 68));
                levels.PlaceSites(ground, Vector2.Zero, 256);
                var sites = em.GetComponent<WGOceanLayerComponent>(ground).Sites;
                Assert.That(sites.Keys, Is.EquivalentTo(new[] { "shelter", "pontoon", "wreck", "relay", "habitat" }));
                var outpost = em.GetComponent<WGPlanetPoiComponent>(ground).Sites.Single();
                Assert.That(em.GetComponent<WGPoiSignalComponent>(outpost.Signal).Ground, Is.EqualTo(ground));
                Assert.That(outpost.Expeditions, Is.False);
                var relay = sites["relay"];
                foreach (var tile in maps.GetAllTiles(relay, em.GetComponent<MapGridComponent>(relay)))
                {
                    var point = tile.GridIndices + transform.GetWorldPosition(relay).Floored();
                    Assert.That(point.Y, Is.GreaterThan(32));
                    Assert.That(biomes.WgIsWater((ground, biome), point), Is.False, $"Wet outpost at {point}");
                }
                Assert.That(server.System<WGPlanetCommsSystem>().IsCommsUp(ground), Is.False);
                Assert.That(server.System<WGPlanetCommsSystem>().IsCommsUp(below), Is.False);
                var mast = em.AllEntities<WGMassTransceiverComponent>().Single(r => em.GetComponent<TransformComponent>(r).GridUid == relay);
                Assert.That(em.GetComponent<MetaDataComponent>(mast.Owner).EntityPrototype?.ID, Is.EqualTo("WGMassTransceiverBroken"));
                Assert.That(server.System<ConstructionSystem>().ChangeNode(mast.Owner, null, "working"), Is.True);
                var wreck = sites["wreck"];
                var pier = sites["pontoon"];
                Assert.That(em.GetComponent<TransformComponent>(wreck).MapUid, Is.EqualTo(below));
                Assert.That(em.GetComponent<TransformComponent>(pier).MapUid, Is.EqualTo(ground));
                Assert.That(transform.GetWorldPosition(wreck) - transform.GetWorldPosition(pier), Is.EqualTo(new Vector2(8, 0)));

                // Patch the wreck's port breach and pump out the cabin behind the closed hatch.
                var flood = server.System<WGFloodSystem>();
                var hull = em.GetComponent<MapGridComponent>(wreck);
                var compartment = new Vector2i(0, 1);
                var breach = new Vector2i(-1, 0);
                for (var n = 0; n < 16; n++)
                    flood.Step();
                Assert.That(flood.Pump(wreck, compartment, 250)?.Volume.Float(), Is.EqualTo(250f));
                maps.SetTile(wreck, hull, breach, new Tile(tiles["FloorSteel"].TileId));
                var patch = em.SpawnAttachedTo("WallReinforced", maps.GridTileToLocal(wreck, hull, breach));
                flood.Wake(wreck);
                flood.Step();
                Assert.That(flood.Pump(wreck, compartment, 10000)?.Volume.Float(), Is.Positive);
                Assert.That(flood.Pump(wreck, compartment, 1), Is.Null);
                var cabin = em.SpawnAttachedTo("MobHuman", maps.GridTileToLocal(wreck, hull, compartment));
                var dry = new InhaleLocationEvent();
                em.EventBus.RaiseLocalEvent(cabin, ref dry);
                Assert.That(dry.Gas?.GetMoles(Gas.WaterVapor) ?? 0, Is.Zero);
                em.DeleteEntity(cabin);
                em.DeleteEntity(patch);
                maps.SetTile(wreck, hull, breach, Tile.Empty);
                flood.Wake(wreck);
                for (var n = 0; n < 16; n++)
                    flood.Step();
                Assert.That(flood.Pump(wreck, compartment, 250)?.Volume.Float(), Is.EqualTo(250f));
            });
            await server.WaitRunTicks(pair.SecondsToTicks(5));
            await server.WaitAssertion(() =>
            {
                var ground = layers[0];
                var comms = server.System<WGPlanetCommsSystem>();
                var sites = em.GetComponent<WGOceanLayerComponent>(ground).Sites;
                var tower = em.EntityQueryEnumerator<WGMassTransceiverComponent, TransformComponent>();
                var live = false;
                while (tower.MoveNext(out var uid, out var radio, out var xf))
                {
                    if (xf.GridUid == sites["relay"] && xf.Anchored && comms.Carries((uid, radio)))
                        live = true;
                }
                Assert.That(live, Is.True, "The relay needs a powered transceiver on its own grid.");
                Assert.That(comms.IsCommsUp(ground), Is.True, "Neris relay needs a live power circuit.");
                Assert.That(comms.IsCommsUp(below), Is.True);
                var habitat = sites["habitat"];
                lab = habitat;
                var hull = em.GetComponent<MapGridComponent>(habitat);
                Assert.That(em.GetComponent<TransformComponent>(habitat).MapUid, Is.EqualTo(below));
                var pumps = em.EntityQueryEnumerator<WGBilgePumpComponent, ApcPowerReceiverComponent, TransformComponent>();
                var powered = false;
                while (pumps.MoveNext(out _, out _, out var power, out var pumpXf))
                {
                    if (pumpXf.GridUid == habitat && pumpXf.Anchored && power.Powered)
                        powered = true;
                }
                Assert.That(powered, Is.True, "The lab's pump needs a powered APC.");
                var flood = server.System<WGFloodSystem>();
                Assert.That(flood.Pump(habitat, bilge, 1), Is.Not.Null);
                var atmos = server.System<Content.Server.Atmos.EntitySystems.AtmosphereSystem>();
                var gas = atmos.GetTileMixture(habitat, below, bilge)!;
                var pressure = gas.Pressure;
                var oxygen = gas.GetMoles(Gas.Oxygen);
                TestContext.Out.WriteLine($"Flooded lab at five seconds: {pressure} kPa, {oxygen} mol oxygen, {gas.GetMoles(Gas.Nitrogen)} mol nitrogen.");
                em.SpawnAttachedTo("InflatableDoor", maps.GridTileToLocal(habitat, hull, new Vector2i(-2, -3)));
                flood.Wake(habitat);
                for (var i = 0; i < 100; i++)
                {
                    flood.Step();
                    server.System<WGBilgePumpSystem>().Step();
                }
                Assert.That(flood.Pump(habitat, bilge, 1), Is.Null);
                gas = atmos.GetTileMixture(habitat, below, bilge)!;
                Assert.That(gas.Pressure, Is.EqualTo(pressure));
                Assert.That(gas.GetMoles(Gas.Oxygen), Is.EqualTo(oxygen));

                EntityUid Gate(int y) => maps.GetAnchoredEntities(habitat, hull, new Vector2i(2, y))
                    .Single(uid => em.HasComponent<DoorComponent>(uid));
                outer = Gate(-6);
                inner = Gate(-3);
                foreach (var gate in new[] { outer, inner })
                {
                    Assert.That(em.GetComponent<DoorComponent>(gate).BumpOpen, Is.False);
                    Assert.That(em.GetComponent<ApcPowerReceiverComponent>(gate).Powered, Is.True);
                }
                Assert.That(doors.TryOpen(outer), Is.True);
                var dock = em.GetComponent<TransformComponent>(sites["pontoon"]).LocalPosition;
                var viewers = new[] { new EntityCoordinates(below, dock) };
                server.System<WGPlanetFaunaSystem>().RefreshPopulation(viewers);
                var wildlife = em.EntityQueryEnumerator<WGPlanetWildlifeComponent, TransformComponent>();
                var fish = 0;
                while (wildlife.MoveNext(out var animal, out var creature, out var location))
                {
                    if (creature.Ground == below && location.MapUid == below)
                    {
                        Assert.That(em.HasComponent<WGAquaticComponent>(animal), Is.True);
                        fish++;
                    }
                }
                Assert.That(fish, Is.InRange(1, 4), "A diver should activate a bounded underwater encounter.");
            });

            await server.WaitRunTicks(pair.SecondsToTicks(1.5f));
            await server.WaitAssertion(() =>
            {
                var flood = server.System<WGFloodSystem>();
                for (var i = 0; i < 16; i++)
                    flood.Step();
                Assert.That(flood.Pump(lab, chamber, 1), Is.Not.Null);
                Assert.That(flood.Pump(lab, bilge, 1), Is.Null, "The closed inner door keeps the lab dry.");
                Assert.That(doors.TryClose(outer), Is.True);
            });
            await server.WaitRunTicks(pair.SecondsToTicks(1.5f));
            await server.WaitAssertion(() =>
            {
                var flood = server.System<WGFloodSystem>();
                var pumps = server.System<WGBilgePumpSystem>();
                for (var i = 0; i < 16; i++)
                {
                    flood.Step();
                    pumps.Step();
                }
                Assert.That(flood.Pump(lab, chamber, 1), Is.Null);
                Assert.That(doors.TryOpen(inner), Is.True);
            });
            await server.WaitRunTicks(pair.SecondsToTicks(1.5f));
            await server.WaitAssertion(() =>
            {
                var flood = server.System<WGFloodSystem>();
                for (var i = 0; i < 16; i++)
                    flood.Step();
                Assert.That(flood.Pump(lab, bilge, 1), Is.Null);
            });
        }
        finally
        {
            if (layers.Count > 0)
                await PlanetFixture.Teardown(pair, layers);
        }
        await pair.CleanReturnAsync();
    }
}
