using System.Numerics;
using Content.Shared._WG.BodyRig;
using Content.Shared._WG.CharacterSize;
using Content.Shared._WG.RMCCore.Storage;
using Content.Shared._WG.Roofs;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.CharacterSize;

/// <summary>Indoor height costs follow actual roofs and hulls.</summary>
[TestFixture]
public sealed class IndoorHeightTest
{
    [Test]
    public async Task ShipRoomsExcludeExteriorDeckAndBreaches()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var entities = pair.Server.EntMan;
        await pair.Server.WaitAssertion(() =>
        {
            var grid = map.Grid;
            var maps = entities.System<SharedMapSystem>();
            var rooms = entities.System<WGEnclosureSystem>();
            entities.EnsureComponent<ImplicitRoofComponent>(grid);
            var centre = new Vector2i(1, 1);
            EntityUid wall = default;
            for (var x = 0; x < 4; x++)
            for (var y = 0; y < 3; y++)
            {
                var index = new Vector2i(x, y);
                maps.SetTile(grid, grid.Comp, index, map.Tile.Tile);
                if (index == centre || x == 3)
                    continue;

                var part = entities.SpawnEntity("WallSolid", maps.GridTileToLocal(grid, grid.Comp, index));
                if (x == 2 && y == 1)
                    wall = part;
            }

            Assert.That(rooms.Indoors(grid, centre), Is.True);
            Assert.That(rooms.Indoors(grid, new Vector2i(3, 1)), Is.False);
            entities.DeleteEntity(wall);
            Assert.That(rooms.Indoors(grid, centre), Is.False);
            var eva = entities.SpawnEntity("MobHuman", new MapCoordinates(new Vector2(30f, 20f), map.MapId));
            Assert.That(rooms.Indoors(eva), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RoofControlsHeightCosts()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var entities = pair.Server.EntMan;
        await pair.Server.WaitAssertion(() =>
        {
            var grid = map.Grid;
            var maps = entities.System<SharedMapSystem>();
            var roofs = entities.System<SharedRoofSystem>();
            var size = entities.System<SharedCharacterSizeSystem>();
            var shape = entities.System<BodyRigShapeSystem>();
            var tile = new Vector2i(0, 0);
            var coords = maps.GridTileToLocal(grid, grid.Comp, tile);
            entities.RemoveComponent<ImplicitRoofComponent>(grid);
            var roof = entities.EnsureComponent<RoofComponent>(grid);
            var tall = entities.SpawnAttachedTo("MobHuman", coords);
            var normal = entities.SpawnAttachedTo("MobHuman", coords);
            shape.SetSize((tall, entities.EnsureComponent<BodyRigShapeComponent>(tall)), new CharacterSizeMetrics(1, 1, 1, 2));
            var bed = entities.SpawnAttachedTo("Bed", coords);
            var locker = entities.SpawnAttachedTo("ClosetSteelBase", coords);

            bool TooTall()
            {
                var attempt = new RMCInsertIntoEntityStorageAttemptEvent(locker);
                entities.EventBus.RaiseLocalEvent(tall, ref attempt);
                return attempt.Cancelled;
            }

            Assert.That(size.RestFactor(tall, bed), Is.EqualTo(1f));
            Assert.That(shape.ShoveResistance(normal, tall), Is.Zero);
            Assert.That(TooTall(), Is.False);
            roofs.SetRoof((grid, grid.Comp, roof), tile, true);
            Assert.That(size.RestFactor(tall, bed), Is.EqualTo(0.7f).Within(0.001f));
            Assert.That(size.RestFactor(tall, entities.SpawnAttachedTo("WGOversizedBed", coords)), Is.EqualTo(1f));
            foreach (var id in new[] { "MedicalBed", "TgBedMedical", "TgBedMedicalEmergency", "NovaBedMedicalMedigun",
                         "ShiptestBedRoller", "ParaBedAmbTrolley", "YogBedSurgicalMat" })
                Assert.That(size.RestFactor(tall, entities.SpawnAttachedTo(id, coords)), Is.EqualTo(1f), id);
            Assert.That(size.RestFactor(tall, entities.SpawnAttachedTo("StasisBed", coords)), Is.EqualTo(1f));
            Assert.That(shape.ShoveResistance(normal, tall), Is.EqualTo(-0.08f).Within(0.001f));
            Assert.That(TooTall(), Is.True);
            Assert.That(size.IndoorPenalty(normal), Is.Zero);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TallBodiesPickUpIndoorsAtOnce()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var entities = pair.Server.EntMan;
        var grid = map.Grid;
        await pair.Server.WaitAssertion(() =>
        {
            entities.RemoveComponent<ImplicitRoofComponent>(grid);
            var roof = entities.EnsureComponent<RoofComponent>(grid);
            var tile = entities.System<SharedMapSystem>().TileIndicesFor(grid, grid.Comp, map.GridCoords);
            entities.System<SharedRoofSystem>().SetRoof((grid, grid.Comp, roof), tile, true);
            var user = entities.SpawnAttachedTo("MobHuman", map.GridCoords);
            entities.System<BodyRigShapeSystem>().SetSize((user, entities.EnsureComponent<BodyRigShapeComponent>(user)),
                new CharacterSizeMetrics(1, 1, 1, 2));
            var pen = entities.SpawnAttachedTo("Pen", map.GridCoords);
            var click = new InteractHandEvent(user, pen);
            entities.EventBus.RaiseLocalEvent(pen, click);
            Assert.That(click.Handled, Is.True);
            Assert.That(entities.System<SharedHandsSystem>().IsHolding(user, pen), Is.True);
        });
        await pair.CleanReturnAsync();
    }
}
