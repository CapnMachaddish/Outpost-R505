#nullable enable
using Content.Server._WG.Drydock;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Drydock;

/// <summary>Repair vouchers and repair credit go in a wallet, and pay for a repair from there.</summary>
[TestFixture]
[TestOf(typeof(WGDrydockSystem))]
public sealed class WalletVoucherTest
{
    private const string Wallet = "ClothingWalletLeatherBrown";

    [TestCase(false)]
    [TestCase(true)]
    public async Task DrydockTakesVouchersFromAWallet(bool worn)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var drydock = em.System<WGDrydockSystem>();
            var storage = em.System<SharedStorageSystem>();
            var hands = em.System<SharedHandsSystem>();
            var ship = map.Grid.Owner;
            var mob = em.SpawnAttachedTo("MobHuman", map.GridCoords);

            var card = drydock.GiveCredit(mob, ship, 60000);
            Assert.That(hands.TryDrop(mob, card, checkActionBlocker: false), Is.True);
            Assert.That(drydock.CreditHeld(mob, ship), Is.Zero);

            var wallet = em.SpawnAttachedTo(Wallet, map.GridCoords);
            var voucher = em.SpawnAttachedTo("WGDrydockRepairVoucher", map.GridCoords);
            Assert.That(storage.Insert(wallet, voucher, out _, playSound: false), Is.True, "The voucher doesn't fit in a wallet.");
            Assert.That(storage.Insert(wallet, card, out _, playSound: false), Is.True, "The credit card doesn't fit in a wallet.");
            Assert.That(drydock.FindRepairVoucher(mob, ship), Is.Null, "A wallet on the floor paid.");

            Assert.That(worn
                ? em.System<InventorySystem>().TryEquip(mob, wallet, "wallet", silent: true, force: true)
                : hands.TryPickupAnyHand(mob, wallet, checkActionBlocker: false), Is.True);
            Assert.That(drydock.FindRepairVoucher(mob, ship), Is.EqualTo(voucher), "The drydock missed the voucher in the wallet.");
            Assert.That(drydock.CreditHeld(mob, ship), Is.EqualTo(60000), "The drydock missed the credit in the wallet.");
        });

        await pair.CleanReturnAsync();
    }
}
