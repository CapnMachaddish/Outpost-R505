using System.Numerics;
using Content.Server.Pinpointer;
using Content.Shared.Pinpointer;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._WG.Lathe;

/// <summary>A silo's machine list places a ship's machine by the ship, not by a station it is near (report 2318).</summary>
[TestFixture]
[TestOf(typeof(NavMapSystem))]
public sealed class MachinePlaceTest
{
    private const string Beacon = "DefaultStationBeaconBridge";
    private const string ShipName = "WG Test Tender";

    [Test]
    public async Task MachineIsPlacedByItsOwnGrid()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid machine = default, ship = default;

        await server.WaitPost(() =>
        {
            // The station beside the ship has the only beacon.
            em.SpawnAttachedTo(Beacon, map.GridCoords);

            var maps = server.System<SharedMapSystem>();
            var grid = maps.CreateGridEntity(map.MapId);
            ship = grid.Owner;
            maps.SetTile(ship, grid.Comp, Vector2i.Zero, map.Tile.Tile);
            server.System<SharedTransformSystem>().SetCoordinates(ship, new EntityCoordinates(map.MapUid, new Vector2(10f, 0f)));
            server.System<MetaDataSystem>().SetEntityName(ship, ShipName);
            machine = em.SpawnAttachedTo("Autolathe", new EntityCoordinates(ship, 0.5f, 0.5f));
        });
        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            var navMap = server.System<NavMapSystem>();
            Assert.That(navMap.WgMachinePlace(machine), Is.EqualTo(ShipName), "A ship with no beacon of its own should give its name.");

            var beacon = em.SpawnAttachedTo(Beacon, new EntityCoordinates(ship, 0.5f, 0.5f));
            Assert.That(navMap.WgMachinePlace(machine), Is.EqualTo(em.GetComponent<NavMapBeaconComponent>(beacon).Text),
                "A beacon on the ship should place its machines.");
        });

        await pair.CleanReturnAsync();
    }
}
