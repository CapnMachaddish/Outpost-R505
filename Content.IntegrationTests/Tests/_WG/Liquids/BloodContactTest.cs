#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._WG.BloodTrail;
using Content.Server._WG.Liquids;
using Content.Server.Carrying;
using Content.Server.Decals;
using Content.Shared._Shitmed.Medical.Surgery;
using Content.Shared._Shitmed.Medical.Surgery.Steps;
using Content.Shared._Shitmed.Medical.Surgery.Steps.Parts;
using Content.Shared._WG.Liquids;
using Content.Shared._WG.WolfWeather;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Fluids;
using Content.Shared.Gravity;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Movement.Pulling.Events;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._WG.Liquids;

/// <summary>Blood changes surfaces without creating new reagent or refreshing old stains.</summary>
[TestFixture]
public sealed class BloodContactTest
{
    [Test]
    public async Task TracksFollowShoesAndWashOff()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var pos = (await pair.CreateTestMap()).GridCoords;
        var em = server.EntMan;
        await server.WaitAssertion(() =>
        {
            var a = em.SpawnAttachedTo("MobHuman", pos);
            var b = em.SpawnAttachedTo("MobHuman", pos);
            var boots = em.SpawnAttachedTo("ClothingShoesColorBlack", pos);
            var inv = server.System<InventorySystem>();
            var coats = server.System<WGCoatingSystem>();
            var prints = server.System<FootPrintsSystem>();
            prints.Stain(a, Color.Blue);
            Assert.That(inv.TryEquip(a, boots, "shoes", silent: true, force: true));
            var first = em.GetComponent<FootPrintsComponent>(a);
            Assert.That(first.PrintsColor.A, Is.Zero);
            Assert.That(coats.WetSoles(a, new Solution("SpaceGlue", 5), 5).Float(), Is.EqualTo(5f));
            Assert.That(coats.WetSoles(a, new Solution("Blood", 5), 5).Float(), Is.Zero);
            Assert.That(em.GetComponent<WGCoatingComponent>(boots).Visible.Finish, Is.EqualTo(WGFinish.Blood));
            Assert.That(em.GetComponent<WGCoatingComponent>(a).BootBlood.A, Is.GreaterThan(0.7f));
            prints.Stain(a, Color.Red.WithAlpha(0.6f), true);
            Assert.That(inv.TryUnequip(a, "shoes", silent: true, force: true));
            Assert.That(first.PrintsColor, Is.EqualTo(Color.Blue));
            Assert.That(em.HasComponent<WGCoatingComponent>(a), Is.False);
            Assert.That(inv.TryEquip(b, boots, "shoes", silent: true, force: true));
            var second = em.GetComponent<FootPrintsComponent>(b);
            Assert.That(second.PrintsColor, Is.EqualTo(Color.Red.WithAlpha(0.6f)));
            coats.Stain(b, Color.Blue, WGFinish.Oil, 0.4f);
            Assert.That(em.GetComponent<WGCoatingComponent>(b).BootBlood.A, Is.GreaterThan(0.7f));
            coats.Wash(boots);
            Assert.That(em.GetComponent<WGCoatingComponent>(b).BootBlood.A, Is.Zero);
            Assert.That(em.GetComponent<WGCoatingComponent>(b).Visible.Finish, Is.EqualTo(WGFinish.Oil));
            Assert.That(second.PrintsColor.A, Is.Zero);
            Assert.That(first.PrintsColor, Is.EqualTo(Color.Blue));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Shallows rinse soles even on a clean wearer. Swimming reaches dried gloves and held weapons.</summary>
    [TestCase("WGBasinDeep", "Water")]
    [TestCase("WGBasinDeep", "Blood")]
    [TestCase("WGSea", "Water")]
    [TestCase("WGChannelBed", "Water")]
    public async Task ImmersionWashesExposedSurfaces(string terrain, string reagent)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var grid = (await pair.CreateTestMap()).Grid;
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var em = server.EntMan;
        var coats = server.System<WGCoatingSystem>();
        EntityUid user = default, boots = default, gloves = default, knife = default, coat = default;
        void Lay(string id) => maps.SetTile(grid, Vector2i.Zero, new Tile(tiles[id].TileId));
        await server.WaitAssertion(() =>
        {
            Lay("FloorSteel");
            var gravity = em.EnsureComponent<GravityComponent>(grid);
            gravity.Enabled = gravity.Inherent = true;
            var pos = maps.GridTileToLocal(grid, grid.Comp, Vector2i.Zero);
            user = em.SpawnAttachedTo("MobHuman", pos);
            // Vacuum injuries can re-stain the swimmer during the wash.
            em.RemoveComponent<Content.Server.Atmos.Components.BarotraumaComponent>(user);
            var inventory = server.System<InventorySystem>();
            EntityUid Equip(string id, string slot)
            {
                var item = em.SpawnAttachedTo(id, pos);
                Assert.That(inventory.TryEquip(user, item, slot, silent: true, force: true));
                return item;
            }

            boots = Equip("ClothingShoesColorBlack", "shoes");
            gloves = Equip("ClothingHandsGlovesColorBlack", "gloves");
            coat = Equip("ClothingOuterCoatLab", "outerClothing");
            knife = em.SpawnAttachedTo("KitchenKnife", pos);
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(user, knife));
            coats.WetSoles(user, new Solution("Blood", 5), 5);
            server.System<FootPrintsSystem>().Stain(user, Color.Red, true);
            foreach (var item in new[] { gloves, knife })
            {
                coats.Stain(item, Color.Red, WGFinish.Blood, 1f);
                var stain = em.GetComponent<WGCoatingComponent>(item);
                stain.Visible = stain.Own = stain.Own with { WetUntil = TimeSpan.Zero };
            }
            Assert.That(em.GetComponent<WGCoatingComponent>(user).Visible.Coverage, Is.Zero);
            Assert.That(em.GetComponent<WGCoatingComponent>(user).BootBlood.A, Is.Positive);
        });
        await server.WaitRunTicks(pair.SecondsToTicks(2.2f));
        await server.WaitAssertion(() => Lay("WGSeaShallows"));
        await server.WaitRunTicks(pair.SecondsToTicks(2.2f));
        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<WGCoatingComponent>(boots), Is.False);
            Assert.That(em.HasComponent<WGSoleWetnessComponent>(boots), Is.False);
            Assert.That(em.GetComponent<FootPrintsComponent>(user).PrintsColor.A, Is.Zero);
            foreach (var item in new[] { gloves, knife })
                Assert.That(em.GetComponent<WGCoatingComponent>(item).Own.Coverage, Is.EqualTo(1f));
            coats.Stain(user, Color.Red, WGFinish.Blood, 1f);
            if (terrain == "WGChannelBed")
                em.EnsureComponent<WGSwimBelowComponent>(grid);
            Lay(terrain);
            // A one-metre basin can evaporate below swimming depth before the third wash in vacuum.
            if (terrain == "WGBasinDeep")
                Assert.That(server.System<WGBasinSystem>().TryPour(maps.GetTileRef(grid.Owner, grid.Comp, Vector2i.Zero),
                    new Solution(reagent, 1500)));
            if (terrain == "WGSea")
            {
                // The current turns as the swimmer drifts east. Keep the whole trajectory in water.
                var floor = new Tile(tiles[terrain].TileId);
                var sea = new List<(Vector2i, Tile)>();
                for (var x = 0; x <= 16; x++)
                for (var y = -1; y <= 10; y++)
                    sea.Add((new Vector2i(x, y), floor));
                maps.SetTiles(grid.Owner, grid.Comp, sea);
            }
        });
        await server.WaitRunTicks(pair.SecondsToTicks(6.5f));
        await server.WaitAssertion(() =>
        {
            var pos = em.GetComponent<TransformComponent>(user).LocalPosition;
            if (terrain is "WGSea" or "WGBasinDeep")
                Assert.That(server.System<WGLiquidSystem>().Contact(user).Depth, Is.AtLeast(WGSwimming.MinimumDepth), $"No longer swimming at {pos}");
            foreach (var item in new[] { user, coat, gloves, knife })
                Assert.That(em.HasComponent<WGCoatingComponent>(item), Is.EqualTo(reagent != "Water"), $"Stain on {item} at {pos}");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ScrubWallAndRinseEquipment()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var grid = (await pair.CreateTestMap()).Grid;
        var em = server.EntMan;
        await server.WaitAssertion(() =>
        {
            GroundCover.GroundCoverTest.LayOpenGround(pair, grid);
            var maps = server.System<SharedMapSystem>();
            var pos = maps.GridTileToLocal(grid, grid.Comp, Vector2i.Zero);
            var user = em.SpawnAttachedTo("MobHuman", pos);
            var rag = em.SpawnAttachedTo("RagItem", pos);
            var wall = em.SpawnAttachedTo("WallSolid", maps.GridTileToLocal(grid, grid.Comp, new Vector2i(1, 0)));
            var sink = em.SpawnAttachedTo("Sink", pos);
            var coats = server.System<WGCoatingSystem>();
            var interact = server.System<SharedInteractionSystem>();
            var solutions = server.System<SharedSolutionContainerSystem>();
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(user, rag));
            coats.Stain(wall, Color.Red, WGFinish.Blood, 0.3f);
            Assert.That(interact.InteractUsing(user, rag, wall, pos));
            Assert.That(em.HasComponent<WGCoatingComponent>(wall), Is.False);
            Assert.That(em.HasComponent<WGCoatingComponent>(rag));
            Assert.That(solutions.TryGetDrainableSolution(sink, out _, out var tank));
            var before = tank!.Volume;
            Assert.That(interact.InteractUsing(user, rag, sink, pos));
            Assert.That(tank.Volume, Is.EqualTo(before - 5));
            Assert.That(em.HasComponent<WGCoatingComponent>(rag), Is.False);

            var cell = new Vector2i(0, 1);
            maps.SetTile(grid, cell, new Tile(server.ResolveDependency<ITileDefinitionManager>()["WGBasin"].TileId));
            var tile = maps.GetTileRef(grid, grid.Comp, cell);
            var pool = server.System<WGBasinSystem>();
            var at = maps.GridTileToLocal(grid, grid.Comp, cell);
            Assert.That(pool.TryPour(tile, new Solution("Water", 50)));
            coats.Stain(rag, Color.Red, WGFinish.Blood, 0.5f);
            Assert.That(interact.RangedInteractDoBefore(user, rag, null, at, false), Is.False);
            Assert.That(interact.RangedInteractDoBefore(user, rag, null, at, true));
            Assert.That(em.HasComponent<WGCoatingComponent>(rag), Is.False);
            Assert.That(pool.Contents(grid, cell)!.Volume.Float(), Is.EqualTo(45f));
            Assert.That(pool.TryPour(tile, new Solution("Blood", 5)));
            coats.Stain(rag, Color.Red, WGFinish.Blood, 0.5f);
            Assert.That(interact.RangedInteractDoBefore(user, rag, null, at, true), Is.False);
            Assert.That(em.HasComponent<WGCoatingComponent>(rag));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HandlingCasualtiesTransfersOnlyWetBlood()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var pos = (await pair.CreateTestMap()).GridCoords;
        var em = server.EntMan;
        await server.WaitAssertion(() =>
        {
            var user = em.SpawnAttachedTo("MobHuman", pos);
            var patient = em.SpawnAttachedTo("MobHuman", pos);
            var gloves = em.SpawnAttachedTo("ClothingHandsGlovesColorBlack", pos);
            Assert.That(server.System<InventorySystem>().TryEquip(user, gloves, "gloves", silent: true, force: true));
            var coats = server.System<WGCoatingSystem>();
            coats.Stain(patient, Color.Green, WGFinish.Blood, 1f);
            var source = em.GetComponent<WGCoatingComponent>(patient);
            var now = server.ResolveDependency<IGameTiming>().CurTime;
            source.Own = source.Own with { WetUntil = now + TimeSpan.FromSeconds(12.5) };
            void Pull() => em.EventBus.RaiseLocalEvent(patient, new PullStartedMessage(user, patient));
            Pull();
            var smear = em.GetComponent<WGCoatingComponent>(gloves).Own;
            Assert.That(smear.Coverage, Is.EqualTo(0.06f).Within(0.001f));
            Assert.That(smear.Coverage + source.Own.Coverage, Is.EqualTo(1f).Within(0.001f));
            Assert.That(smear.WetUntil, Is.EqualTo(source.Own.WetUntil));
            coats.Wash(gloves);
            source.Own = source.Own with { WetUntil = now };
            Pull();
            Assert.That(em.HasComponent<WGCoatingComponent>(gloves), Is.False);

            var step = em.SpawnAttachedTo(null, pos);
            em.EnsureComponent<SurgeryStepComponent>(step);
            var part = em.SpawnAttachedTo(null, pos);
            em.EnsureComponent<IncisionOpenComponent>(part);
            var surgery = new SurgeryStepEvent(user, patient, part, new List<EntityUid>(), step);
            em.EventBus.RaiseLocalEvent(step, ref surgery);
            Assert.That(em.GetComponent<WGCoatingComponent>(gloves).Own.Finish, Is.EqualTo(WGFinish.Blood));
            coats.Stain(patient, Color.Green, WGFinish.Blood, 1f);
            server.System<SharedTransformSystem>().SetParent(patient, user);
            em.EnsureComponent<BeingCarriedComponent>(patient);
            Assert.That(em.GetComponent<WGCoatingComponent>(user).Own.Coverage, Is.EqualTo(0.25f).Within(0.001f));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DryFixtureRotationRetainsOlderBlood()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var coats = server.System<WGCoatingSystem>();
        var em = server.EntMan;
        await server.WaitAssertion(() =>
        {
            var xf = server.System<SharedTransformSystem>();
            var initial = coats.DryCount;
            var first = EntityUid.Invalid;
            for (var i = 0; i < 2049; i++)
            {
                var uid = em.SpawnAttachedTo(null, map.GridCoords);
                if (i == 0)
                    first = uid;
                em.EnsureComponent<Content.Shared.Item.ItemComponent>(uid);
                xf.AnchorEntity((uid, em.GetComponent<TransformComponent>(uid)));
                coats.Stain(uid, Color.Red, WGFinish.Blood, 0.3f);
                var coat = em.GetComponent<WGCoatingComponent>(uid);
                coat.Own = coat.Visible = coat.Own with { WetUntil = TimeSpan.Zero };
            }
            coats.UpdateExposed();
            Assert.That(coats.DryCount - initial, Is.EqualTo(2049));
            coats.Wash(first);
            Assert.That(coats.DryCount - initial, Is.EqualTo(2048));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RainWashesOnlyExposedBlood()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var decals = server.System<DecalSystem>();
        var blood = server.System<WGBloodDecalSystem>();
        var weather = server.System<SharedWolfWeatherSystem>();
        var bounds = new Box2(0, 0, 4, 4);
        var em = server.EntMan;
        EntityUid table = default;
        await server.WaitAssertion(() =>
        {
            GroundCover.GroundCoverTest.LayOpenGround(pair, map.Grid);
            foreach (var i in new[] { 1, 2, 3 })
            {
                var point = new Vector2(i, i);
                Assert.That(decals.TryAddDecal("FootprintDragging1", new EntityCoordinates(map.Grid, point),
                    out var id, Color.Red, cleanable: true));
                if (i != 3)
                    blood.Track(map.Grid, id, point + new Vector2(0.5f), Color.Red);
            }
            table = em.SpawnAttachedTo("Table", new EntityCoordinates(map.Grid, 4.5f, 4.5f));
            var coats = server.System<WGCoatingSystem>();
            coats.Stain(table, Color.Red, WGFinish.Blood, 0.3f);
            var coat = em.GetComponent<WGCoatingComponent>(table);
            coat.Own = coat.Visible = coat.Own with { WetUntil = TimeSpan.Zero };
        });
        await server.WaitRunTicks(pair.SecondsToTicks(4));
        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<WGCoatingComponent>(table));
            weather.SetWeather(map.MapUid, "WGRainHeavy", null, 0);
        });
        await server.WaitRunTicks(pair.SecondsToTicks(13));
        await server.WaitAssertion(() =>
        {
            var marks = decals.GetDecalsIntersecting(map.Grid, bounds);
            Assert.That(marks.Count(entry => entry.Decal.Color?.R < 1f), Is.EqualTo(2));
        });
        await server.WaitRunTicks(pair.SecondsToTicks(36));
        await server.WaitAssertion(() =>
        {
            var marks = decals.GetDecalsIntersecting(map.Grid, bounds);
            Assert.That(em.HasComponent<WGCoatingComponent>(table), Is.False);
            Assert.That(marks, Has.Count.EqualTo(2));
            Assert.That(marks.Any(entry => entry.Decal.Color == Color.Red));
            Assert.That(marks.Any(entry => entry.Decal.Coordinates == new Vector2(2, 2) &&
                entry.Decal.Color?.R is > 0.6f and < 0.7f && entry.Decal.Color?.A == 1f));
            weather.SetWeather(map.MapUid, null, null, 0);
        });
        await pair.CleanReturnAsync();
    }
}
