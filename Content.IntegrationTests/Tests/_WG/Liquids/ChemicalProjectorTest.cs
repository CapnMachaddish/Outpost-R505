#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.Server._WG.Liquids;
using Content.Server.Atmos.Components;
using Content.Server.Weapons.Ranged.Systems;
using Content.Shared._WG.Liquids;
using Content.Shared._WG.Vehicles.Hardpoint;
using Content.Shared._WG.Vehicles.Weapons;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Ranged;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Liquids;

/// <summary>Fire actual reservoir contents and check that each round releases its payload once.</summary>
[TestFixture]
public sealed class ChemicalProjectorTest
{
    private static EntityUid Round(IEntityManager em, EntityUid gun, EntityCoordinates point)
    {
        var take = new TakeAmmoEvent(1, new List<(EntityUid?, IShootable)>(), point, null, true);
        em.EventBus.RaiseLocalEvent(gun, take);
        Assert.That(take.Ammo, Has.Count.EqualTo(1));
        var shot = take.Ammo[0].Entity!.Value;
        Assert.That(em.HasComponent<SolutionContainerManagerComponent>(shot), Is.False);
        return shot;
    }

    [Test]
    public async Task FullTankAgainstUnprotectedHuman()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var point = (await pair.CreateTestMap()).GridCoords;
        var em = server.EntMan;
        var target = EntityUid.Invalid;
        var gun = EntityUid.Invalid;
        await server.WaitAssertion(() =>
        {
            target = em.SpawnAttachedTo("MobHuman", point);
            em.RemoveComponent<BarotraumaComponent>(target);
            gun = em.SpawnAttachedTo("WGChemicalProjectorMilitary", point.Offset(Vector2.UnitX * 4));
        });

        float Burn() => em.GetComponent<DamageableComponent>(target).Damage.DamageDict["Caustic"].Float();
        for (var i = 0; i < 20; i++)
        {
            await server.WaitAssertion(() =>
            {
                var shot = Round(em, gun, point);
                var hit = new ProjectileHitEvent(new DamageSpecifier(), target);
                em.EventBus.RaiseLocalEvent(shot, ref hit);
                if (i == 0)
                    Assert.That(em.GetComponent<WGAcidFilmComponent>(target).Remaining.Float(), Is.EqualTo(0.88f).Within(0.01));
            });
            await server.WaitRunTicks(pair.SecondsToTicks(1f / 3));
        }

        await server.WaitAssertion(() =>
        {
            TestContext.Out.WriteLine($"DOSE last {Burn()}");
            Assert.That(Burn(), Is.InRange(40f, 60f));
        });
        await server.WaitRunTicks(pair.SecondsToTicks(9f));
        await server.WaitAssertion(() =>
        {
            TestContext.Out.WriteLine($"DOSE end {Burn()}");
            Assert.That(Burn(), Is.InRange(40f, 75f));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DirectWaterJetScoursAWholeStain()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var point = (await pair.CreateTestMap()).GridCoords;
        var em = server.EntMan;
        await server.WaitAssertion(() =>
        {
            var target = em.SpawnAttachedTo("MobHuman", point);
            var gun = em.SpawnAttachedTo("WGChemicalProjector", point.Offset(Vector2.UnitX * 4));
            var coats = server.System<WGCoatingSystem>();
            coats.Stain(target, Color.Red, WGFinish.Blood, 1f);
            server.System<WGSplashSystem>().Contact(null, target, new Solution("Water", 3.5f));
            Assert.That(em.GetComponent<WGCoatingComponent>(target).Visible.Finish, Is.EqualTo(WGFinish.Blood));
            coats.Stain(target, Color.Red, WGFinish.Blood, 1f);
            var shot = Round(em, gun, point);
            var hit = new ProjectileHitEvent(new DamageSpecifier(), target);
            em.EventBus.RaiseLocalEvent(shot, ref hit);
            Assert.That(em.GetComponent<WGCoatingComponent>(target).Visible.Finish, Is.EqualTo(WGFinish.Water));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RefilledGunLandsMixtureAtAim()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var grid = (await pair.CreateTestMap()).Grid;
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var solutions = server.System<SharedSolutionContainerSystem>();
        var aim = new Vector2i(5, 0);
        var user = EntityUid.Invalid;
        var gun = EntityUid.Invalid;
        await server.WaitAssertion(() =>
        {
            var cells = new List<(Vector2i, Tile)>();
            for (var x = 0; x <= 8; x++)
            for (var y = -2; y <= 2; y++)
                cells.Add((new Vector2i(x, y), new Tile(tiles[x < 3 ? "FloorSteel" : "WGBasin"].TileId)));
            maps.SetTiles(grid, grid.Comp, cells);
            var point = maps.GridTileToLocal(grid, grid.Comp, Vector2i.Zero);
            user = em.SpawnAttachedTo("MobHuman", point);
            gun = em.SpawnAttachedTo("WGChemicalProjector", point);
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(user, gun));
            Assert.That(solutions.TryGetSolution(gun, "chamber", out var chamber, out var contents));
            Assert.That(contents!.GetTotalPrototypeQuantity("Water").Float(), Is.EqualTo(100f));
            solutions.SplitSolution(chamber!.Value, 100);
            solutions.TryAddSolution(chamber.Value, new Solution("Water", 6));
            solutions.TryAddSolution(chamber.Value, new Solution("Blood", 4));
        });
        // Selecting a gun starts its initial fire delay.
        await server.WaitRunTicks(pair.SecondsToTicks(0.6f));
        await server.WaitAssertion(() =>
        {
            Assert.That(solutions.TryGetSolution(gun, "chamber", out _, out var contents));
            server.System<GunSystem>().AttemptShoot(user, gun, em.GetComponent<GunComponent>(gun),
                maps.GridTileToLocal(grid, grid.Comp, aim));
            Assert.That(contents!.Volume.Float(), Is.EqualTo(5f));
        });
        await server.WaitRunTicks(pair.SecondsToTicks(0.9f));
        await server.WaitAssertion(() =>
        {
            var mix = server.System<WGBasinSystem>().Contents(grid, aim);
            Assert.That(mix, Is.Not.Null);
            Assert.That(mix!.Volume.Float(), Is.EqualTo(5f));
            Assert.That(mix.GetTotalPrototypeQuantity("Blood").Float(), Is.EqualTo(2f));
        });
        await pair.CleanReturnAsync();
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task WallInterceptsOnceAndProtectsFarSide(bool fireGun)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var grid = (await pair.CreateTestMap()).Grid;
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var cell = new Vector2i(3, 0);
        var user = EntityUid.Invalid;
        var wall = EntityUid.Invalid;
        var behind = EntityUid.Invalid;
        var gun = EntityUid.Invalid;
        await server.WaitAssertion(() =>
        {
            for (var i = 0; i <= 5; i++)
                maps.SetTile(grid, new Vector2i(i, 0), new Tile(tiles[i == cell.X || i == 0 ? "FloorSteel" : "WGBasin"].TileId));
            var pos = maps.GridTileToLocal(grid, grid.Comp, cell);
            wall = em.SpawnAttachedTo("WallSolid", pos);
            behind = em.SpawnAttachedTo("MobHuman", pos.Offset(Vector2.UnitX));
            var origin = maps.GridTileToLocal(grid, grid.Comp, Vector2i.Zero);
            gun = em.SpawnAttachedTo("WGChemicalProjectorMilitary", origin);
            user = em.SpawnAttachedTo("MobHuman", origin);
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(user, gun));
        });
        await server.WaitRunTicks(pair.SecondsToTicks(0.5f));
        await server.WaitAssertion(() =>
        {
            var pos = maps.GridTileToLocal(grid, grid.Comp, cell);
            if (fireGun)
            {
                server.System<GunSystem>().AttemptShoot(user, gun, em.GetComponent<GunComponent>(gun),
                    pos.Offset(Vector2.UnitX * 2));
                return;
            }

            var shot = Round(em, gun, pos.Offset(-Vector2.UnitX * 0.51f));
            var hit = new ProjectileHitEvent(new DamageSpecifier(), wall);
            em.EventBus.RaiseLocalEvent(shot, ref hit);
            var stop = new ProjectileFixedDistanceStopEvent();
            em.EventBus.RaiseLocalEvent(shot, ref stop);
        });
        await server.WaitRunTicks(pair.SecondsToTicks(0.6f));
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<WGAcidFilmComponent>(wall).Remaining.Float(), Is.EqualTo(3.5f));
            Assert.That(em.GetComponent<WGCoatingComponent>(wall).Visible.Face.X, Is.LessThan(-0.9f));
            Assert.That(em.HasComponent<WGAcidFilmComponent>(behind), Is.False);
            var mix = server.System<WGBasinSystem>().Contents(grid, Vector2i.Right);
            Assert.That(mix?.Volume.Float(), Is.EqualTo(1.5f));
            Assert.That(server.System<WGBasinSystem>().Contents(grid, cell + Vector2i.Right), Is.Null);
        });
        await pair.CleanReturnAsync();
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task OnlyAFullLandingDosePriesTheTile(bool bystander)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var grid = (await pair.CreateTestMap()).Grid;
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var solutions = server.System<SharedSolutionContainerSystem>();
        await server.WaitAssertion(() =>
        {
            var steel = tiles["FloorSteel"].TileId;
            for (var x = -1; x <= 1; x++)
            for (var y = -1; y <= 1; y++)
                maps.SetTile(grid, new Vector2i(x, y), new Tile(steel));
            var pos = maps.GridTileToLocal(grid, grid.Comp, Vector2i.Zero);
            var mob = bystander ? em.SpawnAttachedTo("MobHuman", pos.Offset(Vector2.UnitX)) : EntityUid.Invalid;
            var gun = em.SpawnAttachedTo("WGChemicalProjector", pos.Offset(Vector2.UnitX * 3));
            Assert.That(solutions.TryGetSolution(gun, "chamber", out var chamber, out _));
            solutions.SplitSolution(chamber!.Value, 100);
            solutions.TryAddSolution(chamber.Value, new Solution("FluorosulfuricAcid", 5));
            var shot = Round(em, gun, pos);
            var stop = new ProjectileFixedDistanceStopEvent();
            em.EventBus.RaiseLocalEvent(shot, ref stop);
            if (bystander)
                Assert.That(em.HasComponent<WGAcidFilmComponent>(mob));
            var pried = maps.GetTileRef(grid, grid.Comp, Vector2i.Zero).Tile.TypeId != steel;
            Assert.That(pried, Is.EqualTo(!bystander));
            Assert.That(maps.GetTileRef(grid, grid.Comp, Vector2i.Right).Tile.TypeId, Is.EqualTo(steel));
            Assert.That(maps.GetTileRef(grid, grid.Comp, Vector2i.Left).Tile.TypeId, Is.EqualTo(steel));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AcidOnTankUsesFrameIntegrityAndCanBeWashed()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var scene = await pair.CreateTestMap();
        var em = server.EntMan;
        var tank = EntityUid.Invalid;
        var integrity = 0f;
        await server.WaitAssertion(() =>
        {
            var point = scene.GridCoords;
            tank = em.SpawnAttachedTo("VehicleTank", point);
            var gun = em.SpawnAttachedTo("WGChemicalProjectorMilitary", point.Offset(Vector2.UnitX * 4));
            integrity = em.GetComponent<HardpointIntegrityComponent>(tank).Integrity;
            for (var i = 1; i <= 2; i++)
            {
                var shot = Round(em, gun, point.Offset(Vector2.UnitX));
                var hit = new ProjectileHitEvent(new DamageSpecifier(), tank);
                em.EventBus.RaiseLocalEvent(shot, ref hit);
                var stain = em.GetComponent<WGCoatingComponent>(tank).Visible;
                Assert.That(stain.Impacts?.A.X, Is.GreaterThan(0.7f));
                Assert.That(stain.Impacts?.A.Z, Is.EqualTo(i * 0.25f));
                Assert.That(em.GetComponent<WGAcidFilmComponent>(tank).Remaining.Float(), Is.EqualTo(3.5f * i));
            }
        });
        await server.WaitRunTicks(pair.SecondsToTicks(2.5f));
        await server.WaitAssertion(() =>
        {
            var current = em.GetComponent<HardpointIntegrityComponent>(tank).Integrity;
            Assert.That(current, Is.LessThan(integrity));
            integrity = current;
            server.System<WGCoatingSystem>().Wash(tank);
            Assert.That(em.HasComponent<WGAcidFilmComponent>(tank), Is.False);
        });
        await server.WaitRunTicks(pair.SecondsToTicks(2.5f));
        await server.WaitAssertion(() =>
            Assert.That(em.GetComponent<HardpointIntegrityComponent>(tank).Integrity, Is.EqualTo(integrity)));
        await pair.CleanReturnAsync();
    }
}
