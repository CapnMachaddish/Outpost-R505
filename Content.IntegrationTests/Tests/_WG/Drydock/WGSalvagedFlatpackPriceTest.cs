using Content.Server._WG.Drydock;
using Content.Server._WG.ShipCommand;
using Content.Server.Cargo.Systems;
using Content.Server.Construction;
using Content.Shared._WG.Drydock;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Drydock;

/// <summary>A gun unpacked from a drydock's salvaged flatpack resells for no more than the flatpack would have.</summary>
[TestFixture]
[TestOf(typeof(WGDrydockSystem))]
public sealed class WGSalvagedFlatpackPriceTest
{
    private const string Turret = "WeaponTurretPinhole";

    [Test]
    public async Task UnpackedSalvageKeepsFlatpackPrice()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var pricing = server.System<PricingSystem>();

            var pack = entMan.SpawnAttachedTo("WGSalvagedFlatpack", map.GridCoords);
            server.System<FlatpackSystem>().SetupSalvagedFlatpack(pack, Turret, "salvaged pinhole", "salvaged pinhole");
            var packPrice = pricing.GetPrice(pack);
            var listPrice = pricing.GetEstimatedPrice(server.ProtoMan.Index<EntityPrototype>(Turret));
            Assert.That(packPrice, Is.GreaterThan(0).And.LessThan(listPrice),
                "A salvaged flatpack should sell for a share of its gun's price.");

            var turret = entMan.SpawnAttachedTo(Turret, map.GridCoords);
            var unpacked = new WGFlatpackUnpackedEvent(turret);
            entMan.EventBus.RaiseLocalEvent(pack, ref unpacked);

            Assert.That(entMan.HasComponent<WGBargainComponent>(turret), Is.True,
                "An unpacked salvaged gun should carry the salvage discount.");
            Assert.That(pricing.GetPrice(turret), Is.GreaterThan(0).And.LessThanOrEqualTo(packPrice + 0.01),
                "An unpacked salvaged gun should resell for no more than its flatpack.");
            Assert.That(pricing.GetUndiscountedPrice(turret), Is.GreaterThan(packPrice),
                "Repairs and value caps should still go by the gun's full price.");
        });

        await pair.CleanReturnAsync();
    }
}
