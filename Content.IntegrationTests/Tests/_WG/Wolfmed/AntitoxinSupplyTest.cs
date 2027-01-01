#nullable enable
using System.Linq;
using Content.Server.Cargo.Systems;
using Content.Shared.Cargo.Prototypes;
using Content.Shared.VendingMachines;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Wolfmed;

/// <summary>Anyone can get dylovene: from a medical vendor, from the standard first aid kit and from cargo.</summary>
[TestFixture]
public sealed class AntitoxinSupplyTest : WolfmedGameTest
{
    private const string Canister = "PillCanisterDylovene";

    [TestCase("CiviMedVendInventory")]
    [TestCase("NanoMedPlusInventory")]
    [TestCase("NanoMedInventory")]
    public async Task VendorsStockItTest(string inventory)
    {
        await Server.WaitAssertion(() =>
            Assert.That(SProtoMan.Index<VendingMachineInventoryPrototype>(inventory).StartingInventory.Keys, Does.Contain(Canister)));
    }

    [Test]
    public async Task VendPriceTest()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var pricing = SEntMan.System<PricingSystem>();
            var cost = pricing.GetEstimatedVendPrice(SProtoMan.Index<EntityPrototype>(Canister));
            Assert.That(cost, Is.EqualTo(300));
            Assert.That(pricing.GetPrice(SEntMan.SpawnAttachedTo(Canister, map.GridCoords)), Is.LessThanOrEqualTo(cost), "it sells for more than it costs.");
        });
    }

    /// <summary>The kit has pills against poison, and as many of the others as before.</summary>
    [Test]
    public async Task FirstAidKitTest()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var kit = SEntMan.SpawnAttachedTo("MedkitFilled", map.GridCoords);
            Assert.That(Count(kit, "PillDylovene"), Is.EqualTo(3));
            Assert.That(Count(kit, "PillTricordrazine"), Is.EqualTo(5));
        });
    }

    [Test]
    public async Task CargoSellsTheToxinKitTest()
    {
        await Server.WaitAssertion(() =>
        {
            Assert.That(SProtoMan.TryIndex<CargoProductPrototype>("EmergencyToxinKit", out var product), Is.True, "cargo doesn't sell it.");
            Assert.That(product!.Product.Id, Is.EqualTo("CrateEmergencyToxinKit"));
        });
    }

    /// <summary>How many of a prototype are in something, in whatever is in it too.</summary>
    private int Count(EntityUid owner, string id)
    {
        if (!SEntMan.TryGetComponent<ContainerManagerComponent>(owner, out var manager))
            return 0;

        return SEntMan.System<SharedContainerSystem>().GetAllContainers(owner, manager)
            .SelectMany(container => container.ContainedEntities)
            .Sum(item => (SEntMan.GetComponent<MetaDataComponent>(item).EntityPrototype?.ID == id ? 1 : 0) + Count(item, id));
    }
}
