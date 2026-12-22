#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Content.Shared.Fluids;
using Content.Shared.Timing;
using Content.Shared._WG.Warmth;
using System.Numerics;
using Content.Client._WG.BodyRig;
using Content.Client._WG.Liquids;
using Content.Client.Interactable.Components;
using Content.Shared._Shitmed.Targeting;
using Moq;
using Robust.Client.Graphics;
using Content.IntegrationTests.Pair;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Fluids.Components;
using Content.Server.Fluids.EntitySystems;
using Content.Server._WG.BloodTrail;
using Content.Server._WG.Liquids;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Chemistry;
using Content.Shared.Damage;
using Content.Shared.Examine;
using Content.Shared.Gravity;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Events;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Movement.Components;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared._WG.Liquids;
using Content.Shared._WG.Wolfmed.Wounds;
using Content.Shared._WG.Xenonids.Projectile.Spit.Charge;
using Robust.Shared.Audio.Components;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Liquids;

/// <summary>Exercise the actual spray, impact and touch entry points.</summary>
[TestFixture]
public sealed class SplashTest
{
    [Test]
    public async Task AirlocksStopMistUntilOpened()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var grid = (await pair.CreateTestMap()).Grid;
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var solutions = server.System<SharedSolutionContainerSystem>();
        var doors = server.System<Content.Shared.Doors.Systems.SharedDoorSystem>();
        var targets = new List<EntityUid>();
        EntityCoordinates Pos(int x, int y) => maps.GridTileToLocal(grid, grid.Comp, new Vector2i(x, y));
        void Spray(int y, string reagent)
        {
            var user = em.SpawnAttachedTo("MobHuman", Pos(0, y));
            var item = em.SpawnAttachedTo("SprayBottleWater", Pos(0, y));
            Assert.That(solutions.TryGetSolution(item, "spray", out var sol, out var contents));
            solutions.SplitSolution(sol!.Value, contents!.Volume);
            solutions.TryAddSolution(sol.Value, new Solution(reagent, 10));
            server.System<SpraySystem>().Spray((item, em.GetComponent<SprayComponent>(item)), user,
                server.System<SharedTransformSystem>().ToMapCoordinates(Pos(3, y)));
            Assert.That(contents.Volume.Float(), Is.Zero);
        }

        await server.WaitAssertion(() =>
        {
            var steel = tiles["FloorSteel"].TileId;
            for (var x = 0; x <= 4; x++)
            for (var y = 0; y <= 7; y++)
                maps.SetTile(grid, new Vector2i(x, y), new Tile(steel));
            foreach (var id in new[] { "Airlock", "AirlockGlass" })
            {
                var y = targets.Count * 2;
                var door = em.SpawnAttachedTo(id, Pos(2, y));
                var target = em.SpawnAttachedTo("MobHuman", Pos(3, y));
                targets.Add(target);
                Spray(y, "Water");
                Assert.That(em.HasComponent<WGCoatingComponent>(target), Is.False);
                Assert.That(em.GetComponent<WGCoatingComponent>(door).Visible.Face.X, Is.LessThan(-0.9f));
                doors.StartOpening(door);
            }

            foreach (var (row, reagent) in new[] { (4, "FluorosulfuricAcid"), (6, "ChlorineTrifluoride") })
            {
                Spray(row, reagent);
                var stripped = Enumerable.Range(1, 3).Count(x =>
                    maps.GetTileRef(grid, grid.Comp, new Vector2i(x, row)).Tile.TypeId != steel);
                Assert.That(stripped, Is.EqualTo(1));
            }
        });
        await server.WaitRunTicks(pair.SecondsToTicks(1));
        await server.WaitAssertion(() =>
        {
            for (var i = 0; i < targets.Count; i++)
            {
                Spray(i * 2, "Water");
                Assert.That(em.HasComponent<WGCoatingComponent>(targets[i]));
            }
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Clyde inlines fragment() into main before writing COLOR to the framebuffer.</summary>
    [Test]
    public async Task CoatingCannotSkipSpriteOutput()
    {
        await using var pair = await PoolManager.GetServerClient();
        var resources = pair.Client.ResolveDependency<IResourceManager>();
        var source = resources.ContentFileReadAllText(new ResPath("/Textures/_WG/Liquids/Shaders/coating.swsl"));
        Assert.That(source, Does.Not.Match(@"\b(return\s*;|discard\s*;)"),
            "A bare return or discard in the coating pass can erase the entire sprite.");
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FluoroSprayBurnsOnlyWhileInContact()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var grid = (await pair.CreateTestMap()).Grid;
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var em = server.EntMan;
        var solutions = server.System<SharedSolutionContainerSystem>();
        var reactive = server.System<ReactiveSystem>();
        var inventory = server.System<InventorySystem>();
        EntityCoordinates Pos(int x) => maps.GridTileToLocal(grid, grid.Comp, new Vector2i(x, 0));
        float Burn(EntityUid mob) => em.GetComponent<DamageableComponent>(mob).Damage.DamageDict.GetValueOrDefault("Caustic").Float();
        EntityUid victim = default, rinsed = default, protectedMob = default, removed = default, coat = default;
        EntityUid stained = default;
        WGStain original = default;
        float hit = 0, afterRinse = 0, afterRemoval = 0;
        await server.WaitAssertion(() =>
        {
            for (var x = 0; x < 8; x++)
                maps.SetTile(grid, new Vector2i(x, 0), new Tile(tiles["FloorSteel"].TileId));
            EntityUid Subject(int x)
            {
                var mob = em.SpawnAttachedTo("MobHuman", Pos(x));
                em.RemoveComponent<BarotraumaComponent>(mob);
                return mob;
            }

            var user = Subject(0);
            victim = Subject(2);
            var bottle = em.SpawnAttachedTo("SprayBottle", Pos(0));
            Assert.That(solutions.TryGetSolution(bottle, "spray", out var sol, out _));
            solutions.TryAddSolution(sol!.Value, new Solution("FluorosulfuricAcid", 10));
            server.System<SpraySystem>().Spray((bottle, em.GetComponent<SprayComponent>(bottle)), user,
                server.System<SharedTransformSystem>().ToMapCoordinates(Pos(3)));
            hit = Burn(victim);
            Assert.That(hit, Is.Positive);
            Assert.That(em.GetComponent<WGAcidFilmComponent>(victim).Remaining.Float(), Is.EqualTo(5f));
            Assert.That(em.GetComponent<WGCoatingComponent>(victim).Visible.Finish, Is.EqualTo(WGFinish.Acid));
            var examine = new ExaminedEvent(new FormattedMessage(), victim, user, true, false);
            em.EventBus.RaiseLocalEvent(victim, examine);
            Assert.That(examine.GetTotalMessage().ToString(), Does.Contain("Acid is bubbling"));

            rinsed = Subject(4);
            removed = Subject(5);
            protectedMob = Subject(6);
            coat = em.SpawnAttachedTo("ClothingOuterCoatLab", Pos(5));
            var suit = em.SpawnAttachedTo("ClothingOuterEVASuitJanitor", Pos(6));
            Assert.That(inventory.TryEquip(removed, coat, "outerClothing", silent: true, force: true));
            Assert.That(inventory.TryEquip(protectedMob, suit, "outerClothing", silent: true, force: true));
            foreach (var target in new[] { rinsed, removed, protectedMob })
                reactive.DoEntityReaction(target, new Solution("FluorosulfuricAcid", 5), ReactionMethod.Touch);
            Assert.That(em.HasComponent<WGAcidFilmComponent>(coat));
            Assert.That(inventory.TryUnequip(removed, "outerClothing", silent: true, force: true));
            afterRemoval = Burn(removed);
            reactive.DoEntityReaction(rinsed, new Solution("Water", 10), ReactionMethod.Touch);
            Assert.That(em.HasComponent<WGAcidFilmComponent>(rinsed), Is.False);
            afterRinse = Burn(rinsed);

            stained = em.SpawnAttachedTo("ClothingOuterCoatLab", Pos(7));
            server.System<WGCoatingSystem>().Stain(stained, Color.Red, WGFinish.Blood, 0.6f);
            original = em.GetComponent<WGCoatingComponent>(stained).Visible;
            for (var i = 0; i < 3; i++)
                reactive.DoEntityReaction(stained, new Solution("SulfuricAcid", 10), ReactionMethod.Touch);
            Assert.That(em.GetComponent<WGAcidFilmComponent>(stained).Remaining.Float(), Is.EqualTo(20f));
            Assert.That(em.GetComponent<WGCoatingComponent>(stained).Visible.Finish, Is.EqualTo(WGFinish.Acid));
        });

        await pair.RunSeconds(3);
        float first = 0f;
        await server.WaitAssertion(() =>
        {
            first = Burn(victim);
            TestContext.Out.WriteLine($"Caustic damage on contact {hit}, after first pulse {first}");
            Assert.That(first, Is.GreaterThan(hit));
            Assert.That(em.GetComponent<WGAcidFilmComponent>(victim).Ticks, Is.EqualTo(3));
        });
        await pair.RunSeconds(6);
        float final = 0f;
        await server.WaitAssertion(() =>
        {
            final = Burn(victim);
            TestContext.Out.WriteLine($"Caustic damage after expiry {final}");
            Assert.That(final, Is.GreaterThan(first));
            Assert.That(final, Is.EqualTo(8f).Within(0.1f));
            Assert.That(em.HasComponent<WGAcidFilmComponent>(victim), Is.False);
            Assert.That(em.HasComponent<WGCoatingComponent>(victim), Is.False);
            Assert.That(em.HasComponent<WGAcidFilmComponent>(coat), Is.False);
            Assert.That(em.TryGetComponent<WGCoatingComponent>(coat, out var residue), Is.False, $"Remaining mark: {residue?.Visible}");
            Assert.That(Burn(removed), Is.LessThanOrEqualTo(afterRemoval));
            Assert.That(Burn(rinsed), Is.LessThanOrEqualTo(afterRinse));
            Assert.That(Burn(protectedMob), Is.Zero);
            Assert.That(em.GetComponent<WGCoatingComponent>(stained).Visible, Is.EqualTo(original));
        });
        await pair.RunSeconds(3);
        await server.WaitAssertion(() => Assert.That(Burn(victim), Is.LessThanOrEqualTo(final)));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ConcentratedAcidAndSusceptibleMaterials()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var grid = (await pair.CreateTestMap()).Grid;
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        EntityUid wall = default, reinforced = default, patient = default, weak = default;
        float Damage(EntityUid uid) => em.GetComponent<DamageableComponent>(uid).Damage.DamageDict
            .GetValueOrDefault(uid == patient || uid == weak ? "Caustic" : "Structural").Float();
        void Touch(EntityUid uid, string reagent, int units) =>
            server.System<ReactiveSystem>().DoEntityReaction(uid, new Solution(reagent, units), ReactionMethod.Touch);
        bool Burning()
        {
            foreach (var (part, _) in server.System<SharedBodySystem>().GetBodyChildren(patient))
            {
                if (em.HasComponent<WolfmedChemicalBurnComponent>(part))
                    return true;
            }
            return false;
        }
        await server.WaitAssertion(() =>
        {
            EntityUid Spawn(string id, int x)
            {
                var cell = new Vector2i(x, 0);
                maps.SetTile(grid, cell, new Tile(tiles["FloorSteel"].TileId));
                return em.SpawnAttachedTo(id, maps.GridTileToLocal(grid, grid.Comp, cell));
            }
            wall = Spawn("WallSolid", 0);
            reinforced = Spawn("WallReinforced", 1);
            patient = Spawn("MobHuman", 2);
            weak = Spawn("MobHuman", 3);
            em.RemoveComponent<BarotraumaComponent>(patient);
            em.RemoveComponent<BarotraumaComponent>(weak);
            foreach (var uid in new[] { wall, reinforced, patient })
                Touch(uid, "PolytrinicAcid", 5);
            Touch(weak, "SulfuricAcid", 5);
            Assert.That(Burning(), Is.False);
        });
        await pair.RunSeconds(9);
        await server.WaitAssertion(() =>
        {
            TestContext.Out.WriteLine($"Polytrinic {Damage(patient)}, sulfuric {Damage(weak)}, steel {Damage(wall)}");
            Assert.That(Damage(wall), Is.Positive);
            Assert.That(Damage(reinforced), Is.Zero);
            Assert.That(Damage(weak), Is.EqualTo(4).Within(0.15));
            Assert.That(Damage(patient), Is.EqualTo(14).Within(0.15));
            Assert.That(Burning(), Is.True);
            Touch(patient, "Water", 10);
            Assert.That(Burning(), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ResidueFollowsShoesAndWashesOff()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        var inventory = server.System<InventorySystem>();
        await server.WaitAssertion(() =>
        {
            var mob = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            var tool = em.SpawnAttachedTo("Crowbar", map.GridCoords);
            var coats = server.System<WGCoatingSystem>();
            coats.Stain(tool, Color.Red, WGFinish.Blood, 0.8f);
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(mob, tool));
            Assert.That(em.GetComponent<WGCoatingComponent>(tool).Own.Coverage, Is.EqualTo(0.6f).Within(0.001f));
            Assert.That(em.GetComponent<WGCoatingComponent>(mob).Own.Coverage, Is.EqualTo(0.2f).Within(0.001f));
            coats.Wash(mob);
            var shoe = em.SpawnAttachedTo("ClothingShoesColorBlack", map.GridCoords);
            void Touch(string reagent) => server.System<ReactiveSystem>().DoEntityReaction(mob,
                new Solution(reagent, 5), ReactionMethod.Touch);
            Assert.That(inventory.TryEquip(mob, shoe, "shoes", silent: true, force: true));
            var move = em.GetComponent<MovementSpeedModifierComponent>(mob);
            var friction = move.Friction;
            var speed = move.WalkSpeedModifier;
            Touch("SpaceLube");
            Assert.That(move.Friction, Is.LessThan(friction));
            Assert.That(em.HasComponent<WGFootingComponent>(shoe));
            Assert.That(inventory.TryUnequip(mob, "shoes", silent: true, force: true));
            Assert.That(move.Friction, Is.EqualTo(friction).Within(0.01));
            Assert.That(inventory.TryEquip(mob, shoe, "shoes", silent: true, force: true));
            Assert.That(move.Friction, Is.LessThan(friction));
            Touch("SpaceCleaner");
            Assert.That(move.Friction, Is.EqualTo(friction).Within(0.01));
            Touch("SpaceGlue");
            Assert.That(move.WalkSpeedModifier, Is.LessThan(speed));
            Touch("Water");
            Assert.That(move.WalkSpeedModifier, Is.EqualTo(speed).Within(0.01));
            Touch("Blood");
            Assert.That(em.GetComponent<FootPrintsComponent>(mob).PrintsColor.A, Is.Positive);
            Assert.That(em.GetComponent<WGCoatingComponent>(shoe).Visible.Finish, Is.EqualTo(WGFinish.Blood));
            Touch("SpaceCleaner");
            Assert.That(em.GetComponent<FootPrintsComponent>(mob).PrintsColor.A, Is.Zero);
            Touch("CapsaicinOil");
            Assert.That(em.HasComponent<WGStingingEyesComponent>(mob));
            Touch("Water");
            Assert.That(em.HasComponent<WGStingingEyesComponent>(mob), Is.False);
            var fire = em.GetComponent<FlammableComponent>(mob);
            var before = fire.FireStacks;
            Touch("Napalm");
            Assert.That(fire.FireStacks - before, Is.EqualTo(2).Within(0.01), "Native fuel must apply once.");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SpitAndIgnition()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        await server.WaitAssertion(() =>
        {
            var wall = em.SpawnAttachedTo("WallSolid", map.GridCoords);
            var shot = em.SpawnAttachedTo("XenoSpitProjectile", map.GridCoords);
            var hit = new ProjectileHitEvent(new DamageSpecifier(), wall);
            em.EventBus.RaiseLocalEvent(shot, ref hit);
            Assert.That(em.GetComponent<WGCoatingComponent>(wall).Visible.Finish, Is.EqualTo(WGFinish.Spatter));
            Assert.That(em.HasComponent<WGAcidFilmComponent>(wall), Is.False);
            var mob = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            em.EnsureComponent<UserAcidedComponent>(mob);
            server.System<WGCoatingSystem>().Wash(mob);
            Assert.That(em.GetComponent<WGCoatingComponent>(mob).Visible.Finish, Is.EqualTo(WGFinish.Acid));
            Assert.That(em.HasComponent<WGAcidFilmComponent>(mob), Is.False);
            em.RemoveComponent<UserAcidedComponent>(mob);
            Assert.That(em.HasComponent<WGCoatingComponent>(mob), Is.False);

            server.System<ReactiveSystem>().DoEntityReaction(wall, new Solution("Thermite", 5), ReactionMethod.Touch);
            var damage = server.System<DamageableSystem>();
            damage.TryChangeDamage(wall, new DamageSpecifier { DamageDict = { ["Heat"] = 5 } });
            Assert.That(em.GetComponent<DamageableComponent>(wall).TotalDamage.Float(), Is.GreaterThan(5f));
            Assert.That(em.HasComponent<WGCoatingComponent>(wall), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RotatedDeckSpillFollowsWorldVelocity()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var grid = (await pair.CreateTestMap()).Grid;
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        await server.WaitAssertion(() =>
        {
            maps.SetTile(grid, Vector2i.Zero, new Tile(tiles["FloorSteel"].TileId));
            foreach (var dir in new[] { Vector2i.Up, Vector2i.Right, Vector2i.Left, Vector2i.Down })
                maps.SetTile(grid, dir, new Tile(tiles["WGBasin"].TileId));
            server.System<SharedTransformSystem>().SetLocalRotation(grid.Owner, Angle.FromDegrees(90));
            var pos = maps.GridTileToLocal(grid, grid.Comp, Vector2i.Zero);
            var bucket = server.EntMan.SpawnAttachedTo("Bucket", pos);
            server.System<Robust.Shared.Physics.Systems.SharedPhysicsSystem>().SetLinearVelocity(bucket, Vector2.UnitY * 10);
            server.System<WGSplashSystem>().TryImpact(bucket, pos, new Solution("Blood", 16), null, false, out _, out _);
            var pools = server.System<WGBasinSystem>();
            Assert.That(pools.Contents(grid, Vector2i.Right)?.Volume.Float(), Is.GreaterThan(0f));
            Assert.That(pools.Contents(grid, Vector2i.Left), Is.Null);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SprayReachesTankTracksOnlyOnce()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var grid = (await pair.CreateTestMap()).Grid;
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var em = server.EntMan;
        await server.WaitAssertion(() =>
        {
            var cells = new List<(Vector2i, Tile)>();
            for (var y = -2; y <= 2; y++)
            for (var x = 0; x <= 6; x++)
                cells.Add((new Vector2i(x, y), new Tile(tiles["FloorSteel"].TileId)));
            maps.SetTiles(grid, grid.Comp, cells);
            var origin = maps.GridTileToLocal(grid, grid.Comp, Vector2i.Zero);
            var user = em.SpawnAttachedTo("MobHuman", origin);
            var tank = em.SpawnAttachedTo("VehicleTank", origin.Offset(new Vector2(4, 0)));
            var splash = server.System<WGSplashSystem>();
            splash.StainLine(grid, user, origin.Position, new Vector2(3.2f, 0), Color.Red, WGFinish.Blood, 0.3f, true);
            var mark = em.GetComponent<WGCoatingComponent>(tank).Visible;
            Assert.That(mark.Coverage, Is.EqualTo(0.3f).Within(0.001f));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ExtinguisherCoolsBurningGasOnSteel()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var scene = await pair.CreateTestMap(true, "FloorSteel");
        var grid = scene.Grid;
        var maps = server.System<SharedMapSystem>();
        var atmos = server.System<AtmosphereSystem>();
        var target = Vector2i.Zero;
        EntityCoordinates Pos(Vector2i at) => maps.GridTileToLocal(grid, grid.Comp, at);
        await server.WaitPost(() =>
        {
            for (var y = -2; y <= 2; y++)
            for (var x = -2; x <= 2; x++)
            {
                var cell = new Vector2i(x, y);
                maps.SetTile(grid, cell, scene.Tile.Tile);
                if (Math.Abs(x) == 2 || Math.Abs(y) == 2)
                    em.SpawnAttachedTo("WallSolid", Pos(cell));
            }
            em.EnsureComponent<GridAtmosphereComponent>(grid);
        });
        await server.WaitRunTicks(60);
        await server.WaitAssertion(() =>
        {
            var gas = atmos.GetTileMixture(grid.Owner, null, target, true)!;
            gas.AdjustMoles(Gas.Oxygen, 20f);
            gas.AdjustMoles(Gas.Plasma, 10f);
            gas.Temperature = 1000f;
            atmos.HotspotExpose(grid.Owner, target, 1200f, 50f);
            Assert.That(atmos.IsHotspotActive(grid, target), Is.True);

            var user = em.SpawnAttachedTo("MobHuman", Pos(Vector2i.Left));
            var item = em.SpawnAttachedTo("FireExtinguisher", Pos(Vector2i.Left));
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(user, item));
            server.System<ItemToggleSystem>().TryActivate(item, user);
            server.System<SpraySystem>().Spray((item, em.GetComponent<SprayComponent>(item)), user,
                server.System<SharedTransformSystem>().ToMapCoordinates(Pos(target)));
            Assert.That(atmos.IsHotspotActive(grid, target), Is.False);
            Assert.That(gas.Temperature, Is.LessThan(Atmospherics.PlasmaMinimumBurnTemperature));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Rising water puts out a tile fire, and none can be lit in it, with or without a catwalk.</summary>
    [Test]
    public async Task FloodwaterPutsOutTileFires()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var scene = await pair.CreateTestMap(true, "FloorSteel");
        var grid = scene.Grid;
        var maps = server.System<SharedMapSystem>();
        var liquids = server.System<WGLiquidSystem>();
        var flood = new WGLiquidColumn(0.5f, 0.5f, Color.Blue, false);

        await server.WaitAssertion(() =>
        {
            em.EnsureComponent<WGFloodComponent>(grid);
            for (var x = 0; x <= 1; x++)
            {
                var cell = new Vector2i(x, 0);
                maps.SetTile(grid, cell, scene.Tile.Tile);
                var at = maps.GridTileToLocal(grid, grid.Comp, cell);
                if (x == 1)
                    em.SpawnAttachedTo("Catwalk", at);

                var fire = em.GetComponent<FlammableComponent>(em.SpawnAttachedTo("ESTileFire", at));
                Assert.That(fire.OnFire, Is.True, "The fire didn't start on a dry deck.");

                liquids.SetColumn(grid, cell, flood);
                Assert.That(fire.OnFire, Is.False, "The fire burns on under the water.");

                var second = em.GetComponent<FlammableComponent>(em.SpawnAttachedTo("ESTileFire", at));
                Assert.That(second.OnFire, Is.False, "A fire was lit in standing water.");
            }
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SprayAndImpact()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var grid = (await pair.CreateTestMap()).Grid;
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var em = server.EntMan;
        var basins = server.System<WGBasinSystem>();
        var puddles = server.System<PuddleSystem>();
        var splash = server.System<WGSplashSystem>();
        var solutions = server.System<SharedSolutionContainerSystem>();
        var xf = server.System<SharedTransformSystem>();
        EntityCoordinates Pos(int x, int y) => maps.GridTileToLocal(grid, grid.Comp, new Vector2i(x, y));
        TileRef TileAt(int x, int y) => maps.GetTileRef(grid, grid.Comp, new Vector2i(x, y));
        await server.WaitAssertion(() =>
        {
            var cells = new List<(Vector2i, Tile)>();
            for (var y = -2; y <= 13; y++)
            for (var x = -7; x <= 6; x++)
                cells.Add((new Vector2i(x, y), new Tile(tiles[y >= 3 ? "WGBasin" : "FloorSteel"].TileId)));
            maps.SetTiles(grid.Owner, grid.Comp, cells);
            var grav = em.EnsureComponent<GravityComponent>(grid);
            grav.Enabled = grav.Inherent = true;

            void Fire(int row, string id)
            {
                var user = em.SpawnAttachedTo("MobHuman", Pos(0, row));
                var item = em.SpawnAttachedTo(id, Pos(0, row));
                Assert.That(solutions.TryGetSolution(item, "spray", out var sol, out var contents), Is.True);
                if (id == "FireExtinguisher")
                {
                    server.System<ItemToggleSystem>().TryActivate(item, user);
                    solutions.SplitSolution(sol!.Value, contents!.Volume - 10);
                }
                var before = contents!.Volume;
                var spawns = new List<EntityUid>();
                void Spawned(Entity<MetaDataComponent> obj) => spawns.Add(obj.Owner);
                em.EntityInitialized += Spawned;
                try
                {
                    server.System<SpraySystem>().Spray((item, em.GetComponent<SprayComponent>(item)), user,
                        xf.ToMapCoordinates(Pos(3, row)));
                }
                finally
                {
                    em.EntityInitialized -= Spawned;
                }
                TestContext.Out.WriteLine($"{id} row {row} used {(before - contents.Volume).Float()}u and spawned {spawns.Count} entities");
                Assert.That((before - contents.Volume).Float(), Is.EqualTo(10f));
                if (row != 1)
                {
                    Assert.That(spawns.Count, Is.LessThanOrEqualTo(1), "Only the sound may spawn here");
                    foreach (var spawned in spawns)
                        Assert.That(em.HasComponent<AudioComponent>(spawned), Is.True);
                }
            }

            var dropped = em.SpawnAttachedTo("Bucket", Pos(-5, 0));
            puddles.TrySplashSpillAt(dropped, Pos(-5, 0), new Solution("Water", 40), out var center, sound: false);
            Assert.That(puddles.CurrentVolume(center).Float(), Is.EqualTo(40f));
            for (var y = -1; y <= 1; y++)
            for (var x = -6; x <= -4; x++)
                Assert.That(puddles.TryGetPuddle(TileAt(x, y), out _), Is.EqualTo(x == -5 && y == 0));

            Fire(0, "SprayBottleWater");
            var film = 0f;
            for (var i = 1; i <= 3; i++)
                film += splash.FilmVolume(grid, new Vector2i(i, 0)).Float();
            Assert.That(film, Is.EqualTo(10f).Within(0.01f));

            var at = new Vector2i(3, 0);
            var prior = splash.FilmVolume(grid, at).Float();
            Assert.That(prior, Is.GreaterThan(0));
            puddles.TrySpillAt(TileAt(3, 0), new Solution("Water", 5), out var merged, false);
            Assert.That(puddles.CurrentVolume(merged).Float(), Is.EqualTo(prior + 5f).Within(0.01f));
            Assert.That(splash.FilmVolume(grid, at).Float(), Is.Zero);

            var wall = em.SpawnAttachedTo("WallSolid", Pos(2, 1));
            var protectedMob = em.SpawnAttachedTo("MobHuman", Pos(3, 1));
            Fire(1, "SprayBottleWater");
            Assert.That(em.HasComponent<WGCoatingComponent>(protectedMob), Is.False);
            Assert.That(puddles.TryGetPuddle(TileAt(1, 1), out var puddle), Is.True);
            Assert.That(puddles.CurrentVolume(puddle).Float(), Is.EqualTo(7.5f));
            var face = em.GetComponent<WGCoatingComponent>(wall).Visible;
            Assert.That(face.Face.X, Is.LessThan(-0.9f));
            Assert.That(face.Finish, Is.EqualTo(WGFinish.Water));

            puddles.TrySpillAt(TileAt(1, 5), new Solution("Water", 1), out _, false);
            Fire(5, "SprayBottleWater");
            Fire(8, "FireExtinguisher");
            Assert.That(basins.Contents(grid, new Vector2i(1, 5))?.Volume.Float(), Is.EqualTo(21f));

            var flames = new List<FlammableComponent>();
            for (var x = 0; x <= 3; x++)
            {
                var flame = em.SpawnAttachedTo("ESTileFire", Pos(x, -2));
                var burning = em.GetComponent<FlammableComponent>(flame);
                Assert.That(burning.OnFire, Is.True);
                flames.Add(burning);
            }
            var victim = em.SpawnAttachedTo("MobHuman", Pos(2, -2));
            var fire = em.GetComponent<FlammableComponent>(victim);
            server.System<FlammableSystem>().SetFireStacks(victim, 8, fire, ignite: true);
            Assert.That(fire.OnFire, Is.True);
            em.SpawnAttachedTo("Crowbar", Pos(1, -2));
            Fire(-2, "FireExtinguisher");
            Assert.That(flames.All(f => !f.OnFire), Is.True, "One burst must reach every flame along the spray.");
            Assert.That(fire.OnFire, Is.False, "Clutter should not absorb the jet's cooling effect.");

            var bucket = em.SpawnAttachedTo("Bucket", Pos(0, 11));
            var left = em.SpawnAttachedTo("MobHuman", Pos(-1, 11));
            var right = em.SpawnAttachedTo("MobHuman", Pos(1, 11));
            puddles.TrySplashSpillAt(bucket, Pos(0, 11), new Solution("Blood", 90), out _, sound: false);
            foreach (var target in new[] { left, right })
                Assert.That(em.GetComponent<WGCoatingComponent>(target).Visible.Coverage, Is.EqualTo(15f / 18f).Within(0.001f));
            Assert.That(basins.Contents(grid, new Vector2i(1, 5))?.Volume.Float(), Is.EqualTo(81f));

            var actor = em.SpawnAttachedTo("MobHuman", Pos(0, 11));
            Assert.That(solutions.TryGetDrainableSolution(bucket, out var drain, out _), Is.True);
            solutions.TryAddSolution(drain!.Value, new Solution("Blood", 30));
            var swing = new MeleeHitEvent(new List<EntityUid>(), actor, bucket, new DamageSpecifier(), Vector2.UnitX);
            em.EventBus.RaiseLocalEvent(bucket, swing);
            Assert.That(swing.Handled, Is.True);
            Assert.That(em.GetComponent<WGCoatingComponent>(right).Visible.Coverage, Is.EqualTo(1f));
            Assert.That(em.GetComponent<WGCoatingComponent>(left).Visible.Coverage, Is.LessThan(1f));
            Assert.That(basins.Contents(grid, new Vector2i(1, 5))?.Volume.Float(), Is.EqualTo(101f));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Clicking yourself with an absorbent cleans the garment and ends its replicated drip source.</summary>
    [Test]
    public async Task MopSelfStopsBloodDrips()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var grid = (await pair.CreateTestMap()).Grid;
        var em = server.EntMan;
        var solutions = server.System<SharedSolutionContainerSystem>();
        EntityUid user = default, mop = default, coat = default;
        var pos = server.System<SharedMapSystem>().GridTileToLocal(grid, grid.Comp, Vector2i.Zero);
        await server.WaitAssertion(() =>
        {
            user = em.SpawnAttachedTo("MobHuman", pos);
            server.PlayerMan.SetAttachedEntity(pair.Player!, user);
            coat = em.SpawnAttachedTo("ClothingOuterCoatLab", pos);
            mop = em.SpawnAttachedTo("MopItem", pos);
            Assert.That(server.System<InventorySystem>().TryEquip(user, coat, "outerClothing", silent: true, force: true));
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(user, mop));
            Assert.That(solutions.TryGetSolution(mop, AbsorbentComponent.SolutionName, out var sol));
            Assert.That(solutions.TryAddReagent(sol!.Value, "Water", 5));
            server.System<WGCoatingSystem>().Stain(user, Color.Red, WGFinish.Blood, 1f);
        });
        await pair.RunTicksSync(pair.SecondsToTicks(1));
        var viewer = client.EntMan.GetEntity(em.GetNetEntity(user));
        var overlay = client.ResolveDependency<IOverlayManager>().GetOverlay<WGSplashOverlay>();
        var visuals = client.System<WGCoatingVisualsSystem>();
        int Drops() => overlay.Drops.Count(drop => drop.Tint == Color.Red && drop.Grid == client.EntMan.GetEntity(em.GetNetEntity(grid.Owner)));
        await client.WaitAssertion(() =>
        {
            visuals.FrameUpdate(0f);
            Assert.That(Drops(), Is.Positive);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<SharedInteractionSystem>().InteractUsing(user, mop, user, pos));
            Assert.That(solutions.TryGetSolution(mop, AbsorbentComponent.SolutionName, out _, out var mix));
            Assert.That(mix!.Volume.Float(), Is.EqualTo(3f));
            Assert.That(em.HasComponent<WGCoatingComponent>(user), Is.False);
            Assert.That(em.HasComponent<WGCoatingComponent>(coat), Is.False);
        });
        await pair.RunTicksSync(pair.SecondsToTicks(1));
        var count = 0;
        await client.WaitAssertion(() =>
        {
            visuals.FrameUpdate(0f);
            Assert.That(client.EntMan.HasComponent<WGCoatingComponent>(viewer), Is.False);
            count = Drops();
        });
        await pair.RunTicksSync(pair.SecondsToTicks(1));
        await client.WaitAssertion(() =>
        {
            visuals.FrameUpdate(0f);
            Assert.That(Drops(), Is.LessThanOrEqualTo(count));
        });
        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, null));
        await pair.CleanReturnAsync();
    }

    /// <summary>Fresh blood transfers onto cloth. Dry stains require a wash and unrelated reagents stay in the tool.</summary>
    [TestCase("RagItem")]
    [TestCase("TowelColorWhite")]
    [TestCase("MopItem")]
    public async Task BlotAndScrubBlood(string id)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var grid = (await pair.CreateTestMap()).Grid;
        var em = server.EntMan;
        await server.WaitAssertion(() =>
        {
            var pos = server.System<SharedMapSystem>().GridTileToLocal(grid, grid.Comp, Vector2i.Zero);
            var user = em.SpawnAttachedTo("MobHuman", pos);
            var tool = em.SpawnAttachedTo(id, pos);
            var gloves = em.SpawnAttachedTo("ClothingHandsGlovesColorBlack", pos);
            var coats = server.System<WGCoatingSystem>();
            var solutions = server.System<SharedSolutionContainerSystem>();
            Assert.That(server.System<InventorySystem>().TryEquip(user, gloves, "gloves", silent: true, force: true));
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(user, tool));
            void Wipe() => Assert.That(server.System<SharedInteractionSystem>().InteractUsing(user, tool, user, pos));

            coats.Stain(gloves, Color.Green, WGFinish.Blood, 1f);
            Wipe();
            var mark = em.GetComponent<WGCoatingComponent>(gloves);
            Assert.That(mark.Own.Coverage, Is.EqualTo(0.65f).Within(0.001f));
            Assert.That(em.GetComponent<WGCoatingComponent>(tool).Own.Tint, Is.EqualTo(Color.Green));
            Wipe();
            Assert.That(mark.Own.Coverage, Is.EqualTo(0.65f).Within(0.001f), "Cooldown bypassed.");
            em.RemoveComponent<UseDelayComponent>(tool);
            mark.Own = mark.Own with { WetUntil = TimeSpan.Zero };
            Assert.That(solutions.TryGetSolution(tool, AbsorbentComponent.SolutionName, out var sol, out var mix));
            Assert.That(solutions.TryAddReagent(sol!.Value, "Blood", 3));
            Wipe();
            Assert.That(mark.Own.Coverage, Is.EqualTo(0.65f).Within(0.001f));
            Assert.That(solutions.TryAddReagent(sol.Value, "Water", 2));
            Wipe();
            Assert.That(em.HasComponent<WGCoatingComponent>(gloves), Is.False);
            Assert.That(mix!.GetTotalPrototypeQuantity("Blood").Float(), Is.EqualTo(3f));
            Assert.That(mix.Volume.Float(), Is.EqualTo(3f));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SoapWashesDriedBloodOnAnotherPerson()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var grid = (await pair.CreateTestMap()).Grid;
        var em = server.EntMan;
        await server.WaitAssertion(() =>
        {
            var pos = server.System<SharedMapSystem>().GridTileToLocal(grid, grid.Comp, Vector2i.Zero);
            var user = em.SpawnAttachedTo("MobHuman", pos);
            var target = em.SpawnAttachedTo("MobHuman", pos);
            var soap = em.SpawnAttachedTo("Soap", pos);
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(user, soap));
            server.System<WGCoatingSystem>().Stain(target, Color.Red, WGFinish.Blood, 0.3f);
            var stain = em.GetComponent<WGCoatingComponent>(target);
            stain.Own = stain.Own with { WetUntil = TimeSpan.Zero };
            Assert.That(server.System<SharedSolutionContainerSystem>().TryGetSolution(soap, "soap", out _, out var mix));
            var before = mix!.Volume;
            Assert.That(server.System<SharedInteractionSystem>().InteractUsing(user, soap, target, pos));
            Assert.That(em.HasComponent<WGCoatingComponent>(target), Is.False);
            Assert.That(mix.Volume, Is.EqualTo(before - 1));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public void DripsRequireSoakedAndWet()
    {
        var now = TimeSpan.FromSeconds(1);
        var stain = new WGStain(Color.Yellow, WGFinish.Oil, 0.65f, 1f, now);
        Assert.That(stain.Soaked(TimeSpan.Zero));
        Assert.That(stain.Soaked(now), Is.False);
        Assert.That((stain with { Coverage = 0.64f }).Soaked(TimeSpan.Zero), Is.False);
        Assert.That(new WGWarmthComponent { Wetness = 0.6f }.Soaked);
        Assert.That(new WGWarmthComponent { Wetness = 0.59f }.Soaked, Is.False);
    }

    private sealed class ItemView : BodyRigSpriteView
    {
        public void RenderIcon(IRenderHandle handle) => Draw(handle);
    }

    /// <summary>A bloody blade must draw itself and leave the struck character selectable.</summary>
    [Test]
    public async Task SwordIconAndHoverAfterHit()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var grid = (await pair.CreateTestMap()).Grid;
        var em = server.EntMan;
        EntityUid target = default, sword = default;
        await server.WaitAssertion(() =>
        {
            var pos = server.System<SharedMapSystem>().GridTileToLocal(grid, grid.Comp, Vector2i.Zero);
            var user = em.SpawnAttachedTo("MobHuman", pos);
            server.PlayerMan.SetAttachedEntity(pair.Player!, user);
            sword = em.SpawnAttachedTo("Katana", pos);
            target = em.SpawnAttachedTo("MobHuman", pos);
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(user, sword));
            server.System<DamageableSystem>().TryChangeDamage(target,
                new DamageSpecifier { DamageDict = { ["Slash"] = 40 } }, origin: user, tool: sword,
                targetPart: TargetBodyPart.Torso);
        });
        await pair.RunTicksSync(pair.SecondsToTicks(1));
        await client.WaitAssertion(() =>
        {
            var victim = client.EntMan.GetEntity(em.GetNetEntity(target));
            var blade = client.EntMan.GetEntity(em.GetNetEntity(sword));
            var visuals = client.System<WGCoatingVisualsSystem>();
            visuals.FrameUpdate(0f);
            var sprites = client.System<Robust.Client.GameObjects.SpriteSystem>();
            var outline = client.EntMan.GetComponent<InteractionOutlineComponent>(victim);
            Assert.That(sprites.TryGetPostShader(victim, "WGCoating", out var blood));
            outline.OnMouseEnter(victim, true, 1);
            Assert.That(sprites.GetPostShaders(victim)[1].Id, Is.EqualTo("interaction-outline"));
            outline.UpdateInRange(victim, false, 2);
            Assert.That(sprites.HasPostShader(victim, "interaction-outline"));
            outline.OnMouseLeave(victim);
            Assert.That(sprites.GetPostShaders(victim), Has.Count.EqualTo(1));
            Assert.That(sprites.GetPostShaders(victim)[0].Shader, Is.SameAs(blood.Shader));

            var handle = new Mock<IRenderHandle>();
            var world = new Mock<DrawingHandleWorld>(new object[] { null! });
            handle.SetupGet(h => h.DrawingHandleWorld).Returns(world.Object);
            world.Setup(h => h.GetShader()).Returns(blood.Shader);
            using var view = new ItemView();
            view.SetEntity(blade);
            view.RenderIcon(handle.Object);
            var draw = System.Linq.Enumerable.Single(handle.Invocations, i => i.Method.Name == nameof(IRenderHandle.DrawEntity));
            Assert.That(draw.Arguments[0], Is.EqualTo(blade));
            Assert.That(draw.Arguments[^1], Is.Null, "The hand icon must bypass pooled post-shader targets.");
            var icon = visuals.InventoryShader(blade);
            Assert.That(icon, Is.Not.Null.And.Not.SameAs(blood.Shader));
            world.Verify(h => h.UseShader(icon), Times.Once);
            world.Verify(h => h.UseShader(blood.Shader), Times.Once);
        });
        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, null));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CoatingAndWaterReplicateIndependently()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var grid = (await pair.CreateTestMap()).Grid;
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var coats = server.System<WGCoatingSystem>();
        EntityUid mob = default, coat = default;
        void Lay(string id) => maps.SetTile(grid, Vector2i.Zero, new Tile(tiles[id].TileId));
        await server.WaitPost(() =>
        {
            Lay("WGSeaShallows");
            mob = server.EntMan.SpawnAttachedTo("MobHuman", maps.GridTileToLocal(grid, grid.Comp, Vector2i.Zero));
            server.PlayerMan.SetAttachedEntity(pair.Player!, mob);
            coat = server.EntMan.SpawnAttachedTo("ClothingOuterCoatLab", server.EntMan.GetComponent<TransformComponent>(mob).Coordinates);
            Assert.That(server.System<InventorySystem>().TryEquip(mob, coat, "outerClothing", silent: true, force: true));
            coats.Stain(mob, Color.Red, WGFinish.Blood, 1f);
        });
        await pair.RunTicksSync(pair.SecondsToTicks(1));
        var viewer = client.EntMan.GetEntity(server.EntMan.GetNetEntity(mob));
        var garment = client.EntMan.GetEntity(server.EntMan.GetNetEntity(coat));
        void Check(bool wet, bool stained)
        {
            client.System<Content.Client._WG.Liquids.WGCoatingVisualsSystem>().FrameUpdate(0f);
            client.System<Content.Client._Mono.Tiles.TileEntityShaderSystem>().FrameUpdate(0f);
            var icon = client.System<Content.Client._WG.Liquids.WGCoatingVisualsSystem>().InventoryShader(garment);
            Assert.That(icon != null, Is.EqualTo(stained));
            var sprites = client.System<Robust.Client.GameObjects.SpriteSystem>();
            Assert.That(sprites.HasPostShader(viewer, "WGCoating"), Is.EqualTo(stained));
            Assert.That(sprites.HasPostShader(viewer, "TileEntityShader"), Is.EqualTo(wet));
        }
        await client.WaitAssertion(() => Check(true, true));
        await server.WaitPost(() => Lay("FloorSteel"));
        await pair.RunTicksSync(16);
        await client.WaitAssertion(() => Check(false, true));
        await server.WaitPost(() => coats.Wash(mob));
        await pair.RunTicksSync(16);
        await client.WaitAssertion(() => Check(false, false));

        // Dirty shoes alone should activate the wearer pass and leave the jacket clean.
        await server.WaitAssertion(() =>
        {
            var boots = server.EntMan.SpawnAttachedTo("ClothingShoesColorBlack", server.EntMan.GetComponent<TransformComponent>(mob).Coordinates);
            Assert.That(server.System<InventorySystem>().TryEquip(mob, boots, "shoes", silent: true, force: true));
            coats.WetSoles(mob, new Solution("Blood", 5), 5);
        });
        await pair.RunTicksSync(16);
        await client.WaitAssertion(() =>
        {
            var visuals = client.System<WGCoatingVisualsSystem>();
            visuals.FrameUpdate(0f);
            Assert.That(visuals.InventoryShader(garment), Is.Null);
            Assert.That(client.EntMan.GetComponent<WGCoatingComponent>(viewer).BootBlood.A, Is.Positive);
            Assert.That(client.System<Robust.Client.GameObjects.SpriteSystem>().HasPostShader(viewer, "WGCoating"));
        });
        await server.WaitPost(() => coats.WashSoles(mob, 1f));
        await pair.RunTicksSync(16);
        await client.WaitAssertion(() => Check(false, false));
        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, null));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SelfSprayAndExamine()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var grid = (await pair.CreateTestMap()).Grid;
        var pos = server.System<SharedMapSystem>().GridTileToLocal(grid, grid.Comp, Vector2i.Zero);
        var em = server.EntMan;
        var solutions = server.System<SharedSolutionContainerSystem>();
        EntityUid wearer = default, coat = default;
        string Examine(EntityUid target, bool close = true)
        {
            var ev = new ExaminedEvent(new FormattedMessage(), target, wearer, close, false);
            em.EventBus.RaiseLocalEvent(target, ev);
            return ev.GetTotalMessage().ToString();
        }

        await server.WaitAssertion(() =>
        {
            wearer = em.SpawnAttachedTo("MobHuman", pos);
            // Vacuum injuries can splash fresh blood onto the coat during the drying interval.
            em.RemoveComponent<BarotraumaComponent>(wearer);
            coat = em.SpawnAttachedTo("ClothingOuterCoatLab", pos);
            Assert.That(server.System<InventorySystem>().TryEquip(wearer, coat, "outerClothing", silent: true, force: true));
            var hands = server.System<SharedHandsSystem>();
            var cleaner = em.SpawnAttachedTo("SprayBottleSpaceCleaner", pos);
            Assert.That(hands.TryPickupAnyHand(wearer, cleaner));
            Assert.That(solutions.TryGetSolution(cleaner, "spray", out _, out var mix));
            var coats = server.System<WGCoatingSystem>();
            coats.Stain(wearer, Color.Red, WGFinish.Blood, 1f);
            Assert.That(Examine(wearer), Does.Contain("soaked in blood"));
            Assert.That(Examine(coat), Does.Contain("soaked in blood"));
            Assert.That(Examine(wearer, false), Does.Not.Contain("soaked in blood"));
            var click = new AfterInteractEvent(wearer, cleaner, wearer, pos.Offset(new Vector2(0.25f, 0f)), true);
            em.EventBus.RaiseLocalEvent(cleaner, click);
            Assert.That(click.Handled);
            Assert.That(mix!.Volume.Float(), Is.EqualTo(90f));
            Assert.That(em.HasComponent<WGCoatingComponent>(wearer), Is.False);
            Assert.That(em.HasComponent<WGCoatingComponent>(coat), Is.False);
            Assert.That(Examine(wearer), Does.Not.Contain("soaked in blood"));
            em.EventBus.RaiseLocalEvent(cleaner, new UseInHandEvent(wearer));
            Assert.That(mix.Volume.Float(), Is.EqualTo(90f), "Cooldown should prevent a second dose.");

            var bottle = em.SpawnAttachedTo("SprayBottleSpaceCleaner", pos);
            Assert.That(hands.TryPickupAnyHand(wearer, bottle));
            coats.Stain(wearer, Color.Red, WGFinish.Blood, 1f);
            em.EventBus.RaiseLocalEvent(bottle, new UseInHandEvent(wearer));
            Assert.That(em.HasComponent<WGCoatingComponent>(wearer), Is.False);
            var reactive = server.System<ReactiveSystem>();
            for (var i = 0; i < 3; i++)
                reactive.DoEntityReaction(wearer, new Solution("Ethanol", 10), ReactionMethod.Touch);
            Assert.That(em.GetComponent<WGCoatingComponent>(coat).Visible.Coverage, Is.LessThan(0.3f));
            Assert.That(Examine(wearer), Does.Contain("damp with alcohol"));
            Assert.That(Examine(coat), Does.Contain("damp with alcohol"));
        });
        await pair.RunSeconds(12);
        await server.WaitAssertion(() =>
        {
            if (em.TryGetComponent<WGCoatingComponent>(coat, out var residue))
                TestContext.Out.WriteLine($"Garment {residue.Visible} own {residue.Own}, at {server.Timing.CurTime}");
            Assert.That(em.HasComponent<WGCoatingComponent>(coat), Is.False);
            Assert.That(em.HasComponent<WGCoatingComponent>(wearer), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SplashWetnessAccumulatesAndOutlivesSurfaceSheen()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var pos = (await pair.CreateTestMap()).GridCoords;
        var em = server.EntMan;
        var user = EntityUid.Invalid;
        await server.WaitAssertion(() =>
        {
            user = em.SpawnAttachedTo("MobHuman", pos);
            em.RemoveComponent<BarotraumaComponent>(user);
            var splash = server.System<WGSplashSystem>();
            splash.Contact(null, user, new Solution("Water", 5));
            var body = em.GetComponent<WGWarmthComponent>(user);
            Assert.That(body.Wetness, Is.EqualTo(0.25f));
            splash.Contact(null, user, new Solution("Water", 20));
            Assert.That(body.Wetness, Is.EqualTo(1f));
        });
        await server.WaitRunTicks(pair.SecondsToTicks(12f));
        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<WGCoatingComponent>(user), Is.False);
            Assert.That(em.GetComponent<WGWarmthComponent>(user).Soaked);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StainFollowsGarment()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var grid = (await pair.CreateTestMap()).Grid;
        var pos = server.System<SharedMapSystem>().GridTileToLocal(grid, grid.Comp, Vector2i.Zero);
        var em = server.EntMan;
        var inventory = server.System<InventorySystem>();
        var reactive = server.System<ReactiveSystem>();
        await server.WaitAssertion(() =>
        {
            var first = em.SpawnAttachedTo("MobHuman", pos);
            var second = em.SpawnAttachedTo("MobHuman", pos);
            var coat = em.SpawnAttachedTo("ClothingOuterCoatLab", pos);
            Assert.That(inventory.TryEquip(first, coat, "outerClothing", silent: true, force: true), Is.True);
            reactive.DoEntityReaction(first, new Solution("Blood", 9), ReactionMethod.Touch);
            var stain = em.GetComponent<WGCoatingComponent>(coat).Visible;
            Assert.That(stain.Finish, Is.EqualTo(WGFinish.Blood));
            Assert.That(stain.Coverage, Is.EqualTo(0.5f));
            Assert.That(em.GetComponent<WGCoatingComponent>(first).Visible, Is.EqualTo(stain));
            Assert.That(inventory.TryUnequip(first, "outerClothing", silent: true, force: true), Is.True);
            Assert.That(em.HasComponent<WGCoatingComponent>(first), Is.False);
            Assert.That(inventory.TryEquip(second, coat, "outerClothing", silent: true, force: true), Is.True);
            Assert.That(em.GetComponent<WGCoatingComponent>(second).Visible, Is.EqualTo(stain));
            reactive.DoEntityReaction(second, new Solution("SpaceCleaner", 2), ReactionMethod.Touch);
            Assert.That(em.HasComponent<WGCoatingComponent>(second), Is.False);
            Assert.That(em.HasComponent<WGCoatingComponent>(coat), Is.False);

            var mech = em.SpawnAttachedTo("MechGygax", pos);
            reactive.DoEntityReaction(mech, new Solution("SulfuricAcid", 12), ReactionMethod.Touch);
            Assert.That(em.GetComponent<WGCoatingComponent>(mech).Visible.Finish, Is.EqualTo(WGFinish.Acid));
            reactive.DoEntityReaction(mech, new Solution("Water", 10), ReactionMethod.Touch);
            Assert.That(em.GetComponent<WGCoatingComponent>(mech).Visible.Finish, Is.EqualTo(WGFinish.Water));
        });
        await pair.CleanReturnAsync();
    }
}
