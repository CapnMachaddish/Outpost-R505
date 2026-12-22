#nullable enable
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Drydock;
using Content.Server._Mono.ShipRepair;
using Content.Server._WG.Drydock;
using Content.Server._WG.ShipRepair;
using Content.Shared._Mono;
using Content.Shared._Mono.NoDeconstruct;
using Content.Shared._Mono.NoHack;
using Content.Shared._Mono.ShipRepair.Components;
using Content.Shared.Damage.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.ShipRepair;

/// <summary>On a station that can't be damaged, what is rebuilt from its blueprint is protected again, and nothing else is.</summary>
[TestFixture]
[TestOf(typeof(WGRebuildProtectionSystem))]
public sealed class RebuildProtectionTest
{
    private const string Wall = "WallSolid";
    private const string Cable = "CableHV";
    private const string Machine = "Thruster";
    private const string Door = "Airlock";
    private const string Console = "ComputerShuttle";

    private static readonly Vector2i WallTile = new(1, 1);
    private static readonly Vector2i CableTile = new(5, 1);
    private static readonly Vector2i MachineTile = new(1, 5);
    private static readonly Vector2i DoorTile = new(5, 5);
    private static readonly Vector2i AddedTile = new(3, 7);
    private static readonly Vector2i ConsoleTile = new(7, 3);

    [Test]
    public async Task RebuiltPartsAreProtectedAgain()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var maps = server.System<SharedMapSystem>();
        var repair = server.System<ShipRepairSystem>();
        var drydock = server.System<WGDrydockSystem>();

        EntityUid station = default, ship = default, user = default, tool = default;
        EntityUid wall = default, cable = default, machine = default, door = default, console = default;

        EntityUid At(EntityUid grid, Vector2i tile, string proto)
        {
            return maps.GetAnchoredEntities(grid, em.GetComponent<MapGridComponent>(grid), tile)
                .FirstOrDefault(uid => em.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID == proto);
        }

        await server.WaitPost(() =>
        {
            station = DrydockTest.CreateShip(pair, map.MapId, new Vector2(300f, 300f));
            DrydockTest.SetFloor(pair, station, 9);
            wall = DrydockTest.SpawnAnchored(pair, station, Wall, WallTile);
            cable = DrydockTest.SpawnAnchored(pair, station, Cable, CableTile);
            machine = DrydockTest.SpawnAnchored(pair, station, Machine, MachineTile);
            door = DrydockTest.SpawnAnchored(pair, station, Door, DoorTile);
            console = DrydockTest.SpawnAnchored(pair, station, Console, ConsoleTile);

            ship = DrydockTest.CreateShip(pair, map.MapId, new Vector2(400f, 300f));
            DrydockTest.SetFloor(pair, ship, 5);
            DrydockTest.SpawnAnchored(pair, ship, Wall, WallTile);
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            em.AddComponent<GridGodModeComponent>(station);
            em.AddComponent<GridRaiderComponent>(station);
            // The protection starts on map init, which a grid made in code doesn't get by itself.
            em.RunMapInit(station, em.GetComponent<MetaDataComponent>(station));
            repair.GenerateRepairData(station);
            repair.GenerateRepairData(ship);
            foreach (var original in new[] { wall, cable, machine, door })
            {
                Assert.That(em.HasComponent<GodmodeComponent>(original), $"{em.ToPrettyString(original)} should start out protected.");
                em.DeleteEntity(original);
            }

            Assert.That(em.HasComponent<GodmodeComponent>(console), Is.False, "A console an NPC can fly isn't protected.");
            em.DeleteEntity(console);
            em.DeleteEntity(At(ship, WallTile, Wall));

            var coords = new EntityCoordinates(station, new Vector2(3.5f, 3.5f));
            user = em.SpawnAttachedTo("MobHuman", coords);
            tool = em.SpawnAttachedTo("ShipRepairDevice", coords);
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(user, tool), Is.True);
            em.GetComponent<ShipRepairToolComponent>(tool).RepairTimeMultiplier = 0.03f;
        });
        await server.WaitRunTicks(1);

        // The wall and the cable by a repair device, the rest by a drydock.
        foreach (var tile in new[] { WallTile, CableTile })
        {
            await server.WaitPost(() => em.EventBus.RaiseLocalEvent(tool,
                new AfterInteractEvent(user, tool, null, new EntityCoordinates(station, new Vector2(tile.X + 0.5f, tile.Y + 0.5f)), true)));
            await server.WaitRunTicks(pair.SecondsToTicks(1f));
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(At(station, WallTile, Wall).IsValid(), "The repair device should rebuild the wall.");
            Assert.That(At(station, CableTile, Cable).IsValid(), "The repair device should rebuild the cable.");

            foreach (var grid in new[] { station, ship })
            {
                foreach (var item in drydock.BuildFreeRepairItems(grid).Where(item => item.Kind == WGDrydockWorkKind.Entity).ToList())
                {
                    drydock.ApplyItem(grid, item);
                }
            }

            foreach (var (tile, proto) in new[] { (WallTile, Wall), (CableTile, Cable), (MachineTile, Machine), (DoorTile, Door) })
            {
                var rebuilt = At(station, tile, proto);
                Assert.That(rebuilt.IsValid(), $"{proto} wasn't rebuilt.");
                Assert.That(em.HasComponent<GodmodeComponent>(rebuilt), $"The rebuilt {proto} can be damaged.");
            }

            var newConsole = At(station, ConsoleTile, Console);
            Assert.That(newConsole.IsValid(), "The console wasn't rebuilt.");
            Assert.That(em.HasComponent<GodmodeComponent>(newConsole), Is.False, "The rebuilt console is protected, unlike the original.");

            var newDoor = At(station, DoorTile, Door);
            Assert.That(em.HasComponent<NoHackComponent>(newDoor) && em.HasComponent<NoDeconstructComponent>(newDoor),
                "The rebuilt door can be hacked or taken apart.");

            var added = DrydockTest.SpawnAnchored(pair, station, Wall, AddedTile);
            Assert.That(em.HasComponent<GodmodeComponent>(added), Is.False, "A wall the station never had shouldn't be protected.");

            var shipWall = At(ship, WallTile, Wall);
            Assert.That(shipWall.IsValid(), "The ship's wall wasn't rebuilt.");
            Assert.That(em.HasComponent<GodmodeComponent>(shipWall), Is.False, "A ship's rebuilt wall shouldn't be protected.");
        });

        await pair.CleanReturnAsync();
    }
}
