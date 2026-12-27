#nullable enable
using System.Numerics;
using Content.Shared.Doors.Components;
using Content.Shared.Emag.Components;
using Content.Shared.Emag.Systems;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Power;
using Content.Shared.Tiles;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Feedback;

/// <summary>Regression tests for the 2026-12-18 feedback: the demag on doors (#2286) and brass floors (#2418).</summary>
[TestFixture]
public sealed class WGFeedbackBatch1218Test
{
    private const string Door = "WGFeedback1218Door";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: WGFeedback1218Door
  components:
  - type: Door
  - type: Airlock
  - type: DoorBolt
  - type: ApcPowerReceiver
    needsPower: false
  - type: Physics
    bodyType: Static
  - type: Fixtures
    fixtures:
      fix1:
        shape:
          !type:PhysShapeAabb
            bounds: ""-0.49,-0.49,0.49,0.49""
        mask:
        - Impassable
";

    [Test]
    [TestOf(typeof(EmagSystem))]
    public async Task DemagUnboltsAndClosesABrokenIntoDoor()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var emags = server.System<EmagSystem>();
        var map = await pair.CreateTestMap();
        EntityUid door = default, user = default, breaker = default, demag = default;
        DoorComponent doorComp = default!;
        DoorBoltComponent bolts = default!;

        await server.WaitPost(() =>
        {
            door = entMan.SpawnAttachedTo(Door, map.GridCoords);
            doorComp = entMan.GetComponent<DoorComponent>(door);
            bolts = entMan.GetComponent<DoorBoltComponent>(door);
            var away = map.GridCoords.Offset(new Vector2(5f, 0f));
            user = entMan.SpawnAttachedTo("MobHuman", away);
            // Doors answer to the access breaker; the emag proper works on machines only.
            breaker = entMan.SpawnAttachedTo("AccessBreaker", away);
            demag = entMan.SpawnAttachedTo("Demag", away);
        });
        // The power net runs twice a second.
        await server.WaitRunTicks(60);

        await server.WaitAssertion(() =>
        {
            // The test map has no power grid; a powered-up event stands in for it.
            var powered = new PowerChangedEvent(true, 0f);
            entMan.EventBus.RaiseLocalEvent(door, ref powered);
            Assert.That(emags.TryUnemagEffect(demag, user, door), Is.False, "A door nobody broke into was demagged.");
            Assert.That(emags.TryEmagEffect(breaker, user, door), Is.True, "The access breaker didn't work on the door.");
            Assert.That(emags.TryUnemagEffect(demag, user, door), Is.False, "The demag worked before the breaker had finished.");
        });

        await PoolManager.WaitUntil(server, () => doorComp.State == DoorState.Open);
        Assert.That(bolts.BoltsDown, Is.True, "Precondition: an access breaker leaves the door open and bolted.");

        await server.WaitAssertion(() =>
        {
            Assert.That(emags.TryUnemagEffect(demag, user, door), Is.True, "The demag did nothing to a door that was broken into.");
            Assert.That(bolts.BoltsDown, Is.False, "The demag left the door bolted.");
            Assert.That(entMan.HasComponent<EmaggedComponent>(door), Is.False, "The door still counts as emagged.");
        });

        await PoolManager.WaitUntil(server, () => doorComp.State == DoorState.Closed);
        Assert.That(doorComp.State, Is.EqualTo(DoorState.Closed), "The demag didn't close the door.");

        // Broken into again, then put right by hand: the demag has nothing left to undo, and leaves the bolts down.
        var doors = server.System<Content.Server.Doors.Systems.DoorSystem>();
        await server.WaitAssertion(() =>
            Assert.That(emags.TryEmagEffect(breaker, user, door), Is.True, "The access breaker didn't work a second time."));
        await PoolManager.WaitUntil(server, () => doorComp.State == DoorState.Open);
        await server.WaitAssertion(() =>
        {
            doors.SetBoltsDown((door, bolts), false);
            Assert.That(doors.TryClose(door, doorComp), Is.True, "The unbolted door didn't close.");
        });
        await PoolManager.WaitUntil(server, () => doorComp.State == DoorState.Closed);
        await server.WaitAssertion(() =>
        {
            doors.SetBoltsDown((door, bolts), true);
            Assert.That(emags.TryUnemagEffect(demag, user, door), Is.False, "The demag worked on a door that had been put right.");
            Assert.That(bolts.BoltsDown, Is.True, "The demag dropped the crew's bolts.");
        });

        await server.WaitPost(() =>
        {
            foreach (var uid in new[] { door, user, breaker, demag })
                entMan.DeleteEntity(uid);
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>An airlock broken into while its ship was unlocked answers to the ship again once the ship is locked.</summary>
    [Test]
    public async Task LockingAShipTakesBackABrokenIntoDoor()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid door = default;

        await server.WaitPost(() =>
        {
            door = entMan.SpawnAttachedTo("AirlockShuttle", map.GridCoords);
            entMan.EnsureComponent<EmaggedComponent>(door).EmagType = EmagType.Access;
            var ship = map.Grid.Owner;
            entMan.System<Content.Server._WG.ShipAccess.WGShipAccessServerSystem>().SetLocked(
                (ship, entMan.EnsureComponent<Content.Shared._WG.ShipAccess.WGShipAccessComponent>(ship)), true);
        });
        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(Content.IntegrationTests.Tests._WG.ShipAccess.ShipAccessTest.ReaderLocked(entMan, door), Is.True, "The broken-into door still lets everyone in.");
            entMan.DeleteEntity(door);
        });
        await pair.CleanReturnAsync();
    }

    [TestOf(typeof(FloorTileSystem))]
    [TestCase("FloorTileItemBrassFilled", "Plating", "FloorBrassFilled")]
    [TestCase("FloorTileItemBrassReebe", "Plating", "FloorBrassReebe")]
    [TestCase("FloorTileItemBrassFilled", "PlatingBrass", "FloorBrassFilled")]
    [TestCase("FloorTileItemBrassFilled", "Lattice", "PlatingBrass")]
    public async Task BrassFloorGoesOn(string item, string under, string result)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var grid = map.Grid.Owner;
            maps.SetTile(grid, map.Grid.Comp, Vector2i.Zero, new Tile(tiles[under].TileId));
            var at = maps.GridTileToLocal(grid, map.Grid.Comp, Vector2i.Zero);
            var user = entMan.SpawnAttachedTo("MobHuman", at);
            var tile = entMan.SpawnAttachedTo(item, at);

            entMan.EventBus.RaiseLocalEvent(tile, new AfterInteractEvent(user, tile, null, at, true));

            var laid = maps.GetTileRef(grid, map.Grid.Comp, Vector2i.Zero).Tile.TypeId;
            Assert.That(((ContentTileDefinition) tiles[laid]).ID, Is.EqualTo(result), $"{item} on {under} laid the wrong tile.");

            entMan.DeleteEntity(user);
            if (!entMan.Deleted(tile))
                entMan.DeleteEntity(tile);
        });

        await pair.CleanReturnAsync();
    }
}
