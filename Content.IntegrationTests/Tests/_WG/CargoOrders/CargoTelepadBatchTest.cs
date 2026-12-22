#nullable enable
using System.Linq;
using Content.Server.Cargo.Components;
using Content.Server.Cargo.Systems;
using Content.Server.DeviceLinking.Systems;
using Content.Server.Station.Systems;
using Content.Shared.Cargo;
using Content.Shared.Station.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.CargoOrders;

/// <summary>A telepad sends carried goods together, crated from five up, and large goods one at a time.</summary>
[TestFixture]
[TestOf(typeof(CargoSystem))]
public sealed class CargoTelepadBatchTest
{
    [TestCase("Crowbar", 3, 3, false, TestName = "SmallOrderComesLooseAtOnce")]
    [TestCase("Crowbar", 8, 8, true, TestName = "LargeOrderComesInACrate")]
    [TestCase("CrateGenericSteel", 6, 1, false, TestName = "LargeGoodsComeOneAtATime")]
    public async Task OneBeam(string product, int ordered, int expected, bool crated)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid station = default;

        await server.WaitPost(() =>
        {
            station = em.Spawn();
            em.EnsureComponent<StationDataComponent>(station);
            server.System<StationSystem>().AddGridToStation(station, map.Grid.Owner);
            var database = em.EnsureComponent<StationCargoOrderDatabaseComponent>(station);
            var console = em.SpawnAttachedTo("ComputerCargoOrders", map.GridCoords);
            var telepad = em.SpawnAttachedTo("CargoTelepad", map.GridCoords);
            server.System<DeviceLinkSystem>().LinkDefaults(null, console, telepad);
            database.Orders.Add(new CargoOrderData(1, product, product, 1, ordered, "Buyer", "Test", em.GetNetEntity(console)) { Approved = true });
        });

        // One beam at base parts, and not long enough for a second.
        await pair.RunSeconds(4.5f);

        await server.WaitAssertion(() =>
        {
            var orders = em.GetComponent<StationCargoOrderDatabaseComponent>(station).Orders;
            Assert.That(orders.Sum(order => order.OrderQuantity - order.NumDispatched), Is.EqualTo(ordered - expected), "The wrong number was left to send.");

            var arrived = 0;
            var packed = 0;
            var query = em.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out _, out var meta, out var xform))
            {
                if (meta.EntityPrototype?.ID != product || xform.MapID != map.MapId)
                    continue;

                arrived++;
                if (em.GetComponent<MetaDataComponent>(xform.ParentUid).EntityPrototype?.ID == CargoSystem.WgOrderCrate.Id)
                    packed++;
            }

            Assert.That(arrived, Is.EqualTo(expected), "The beam brought the wrong number.");
            Assert.That(packed, Is.EqualTo(crated ? expected : 0), "The goods were packed wrong.");
        });

        await pair.CleanReturnAsync();
    }
}
