#nullable enable
using System.IO;
using System.Numerics;
using Content.Server._WG.Contracts;
using Content.Server._WG.Drydock;
using Content.Shared._NF.Bank.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.Contracts;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mind;
using Robust.Shared.EntitySerialization;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.Drydock;

/// <summary>
/// Repair credit goes on one card per ship, is never taken for a voucher, is worth nothing once its card has lost its ship,
/// and is handed out once for a contract's pay.
/// </summary>
[TestFixture]
[TestOf(typeof(WGDrydockSystem))]
public sealed class RepairCreditTest
{
    [Test]
    public async Task CreditAddsUpOnOneCard()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var drydock = em.System<WGDrydockSystem>();
            var ship = map.Grid.Owner;
            var other = em.System<SharedMapSystem>().CreateGridEntity(map.MapId).Owner;
            var mob = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(ship, new Vector2(0.5f, 0.5f)));

            var card = drydock.GiveCredit(mob, ship, 60000);
            Assert.That(drydock.CreditHeld(mob, ship), Is.EqualTo(60000));
            Assert.That(drydock.CreditHeld(mob, other), Is.Zero, "Credit is good for one ship only.");
            Assert.That(drydock.FindRepairVoucher(mob, ship), Is.Null, "Credit was taken for a voucher for a whole repair.");
            Assert.That(drydock.HasVoucher(ship), Is.False, "Credit must not cost the ship a voucher for a whole repair.");

            Assert.That(drydock.GiveCredit(mob, ship, 15000), Is.EqualTo(card), "More credit goes on the same card.");
            Assert.That(drydock.CreditHeld(mob, ship), Is.EqualTo(75000));
            Assert.That(drydock.GiveCredit(mob, other, 1000), Is.Not.EqualTo(card), "Another ship's credit gets its own card.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A card saved and loaded apart from its ship, as storage between rounds does, repairs nothing.</summary>
    [Test]
    public async Task RestoredCardIsWorthNothing()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var drydock = em.System<WGDrydockSystem>();
            var loader = em.System<MapLoaderSystem>();
            var ship = map.Grid.Owner;
            var coords = new EntityCoordinates(ship, new Vector2(0.5f, 0.5f));
            var mob = em.SpawnAttachedTo("MobHuman", coords);
            var card = drydock.GiveCredit(mob, ship, 60000);

            using var writer = new StringWriter();
            var options = SerializationOptions.Default;
            options.MissingEntityBehaviour = MissingEntityBehaviour.Ignore;
            Assert.That(loader.TrySaveEntity(card, writer, options), Is.True);
            em.DeleteEntity(card);

            using var reader = new StringReader(writer.ToString());
            Assert.That(loader.TryLoadEntity(reader, "repair credit test", out var loaded,
                Content.Server._WG.SafetyDepositBox.SafetyDepositBoxSystem.StoredItemOptions), Is.True);
            em.System<SharedTransformSystem>().SetCoordinates(loaded!.Value.Owner, coords);
            Assert.That(em.System<SharedHandsSystem>().TryPickupAnyHand(mob, loaded.Value.Owner, checkActionBlocker: false), Is.True);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(em.GetComponent<WGRepairCreditComponent>(loaded.Value.Owner).Value, Is.EqualTo(60000), "The value was not saved.");
                Assert.That(drydock.CreditHeld(mob, ship), Is.Zero, "A card without its ship still paid for repairs.");
                Assert.That(drydock.FindRepairVoucher(mob, ship), Is.Null, "A restored card became a voucher for a whole repair.");
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A finished bounty's share is handed back once, for a fifth more in credit for the ship its owner is aboard.</summary>
    [Test]
    public async Task ShareIsSwappedOnce()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var contracts = em.System<WGContractSystem>();
            var drydock = em.System<WGDrydockSystem>();
            var minds = em.System<SharedMindSystem>();
            var ship = map.Grid.Owner;
            em.EnsureComponent<ShuttleDeedComponent>(ship);

            var mob = DrydockTest.CreatePayer(pair, map.MapId);
            em.System<SharedTransformSystem>().SetCoordinates(mob, new EntityCoordinates(ship, new Vector2(0.5f, 0.5f)));
            var user = pair.Client.Session!.UserId;
            minds.WipeMind(server.PlayerMan.GetSessionById(user));
            minds.TransferTo(minds.CreateMind(user, "Test Contractor").Owner, mob);
            var holder = contracts.HolderOf(mob)!.Value;

            var contract = new WGContract
            {
                Id = 90001,
                Prototype = "WGContractMarshalSkip",
                Status = WGContractStatus.Completed,
                User = holder.User,
                Character = holder.Character,
            };
            var balance = em.GetComponent<BankAccountComponent>(mob).Balance;

            Assert.That(contracts.TryTakeRepairs(mob, contract.Id), Is.Not.Null, "Pay that was never offered was swapped.");
            contracts.OfferRepairs(contract, holder, 10000);
            Assert.That(contracts.TryTakeRepairs(mob, contract.Id), Is.Null);
            Assert.That(drydock.CreditHeld(mob, ship), Is.EqualTo(12000));
            Assert.That(em.GetComponent<BankAccountComponent>(mob).Balance, Is.EqualTo(balance - 10000));

            Assert.That(contracts.TryTakeRepairs(mob, contract.Id), Is.Not.Null, "One share was swapped twice.");
            Assert.That(drydock.CreditHeld(mob, ship), Is.EqualTo(12000));
            Assert.That(em.GetComponent<BankAccountComponent>(mob).Balance, Is.EqualTo(balance - 10000));
        });

        await pair.CleanReturnAsync();
    }
}
