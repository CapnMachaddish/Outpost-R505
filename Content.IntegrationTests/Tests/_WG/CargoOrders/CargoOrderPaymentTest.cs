#nullable enable
using Content.Server._NF.Bank;
using Content.Server._NF.SectorServices;
using Content.Server.Cargo.Components;
using Content.Server.Cargo.Systems;
using Content.Server.Station.Systems;
using Content.Shared._Mono.Traits.Physical;
using Content.Shared._NF.Bank.Components;
using Content.Shared.Cargo;
using Content.Shared.Cargo.Components;
using Content.Shared.Cargo.Events;
using Content.Shared.Mind;
using Content.Shared.Players;
using Content.Shared.Station.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.CargoOrders;

/// <summary>Only paid requests enter the cargo dispatch queue and generate sector tax.</summary>
[TestFixture]
[TestOf(typeof(CargoSystem))]
public sealed class CargoOrderPaymentTest
{
    /// <summary>A frozen account cannot buy plasma, and retrying a paid approval never charges twice.</summary>
    [Test]
    public async Task PlasmaOrderRequiresPayment()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var session = server.PlayerMan.GetSessionById(pair.Client.Session!.UserId);
        var buyer = EntityUid.Invalid;
        var station = EntityUid.Invalid;

        await server.WaitPost(() =>
        {
            station = em.Spawn();
            em.EnsureComponent<StationDataComponent>(station);
            em.EnsureComponent<StationSectorServiceHostComponent>(station);
            server.System<StationSystem>().AddGridToStation(station, map.Grid.Owner);

            var minds = server.System<SharedMindSystem>();
            minds.WipeMind(session.ContentData()?.Mind);
            buyer = em.SpawnAttachedTo("MobHuman", map.GridCoords);
            minds.TransferTo(minds.CreateMind(session.UserId).Owner, buyer);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var database = em.EnsureComponent<StationCargoOrderDatabaseComponent>(station);
            var console = em.SpawnAttachedTo("ComputerCargoOrders", map.GridCoords);
            var bank = server.System<BankSystem>();
            var account = em.EnsureComponent<BankAccountComponent>(buyer);
            em.EventBus.RaiseLocalEvent(console, new CargoConsoleAddOrderMessage("Buyer", "Fuel", "AtmosphericsPlasma", 1)
            {
                Actor = buyer,
                UiKey = CargoConsoleUiKey.Orders,
            });
            Assert.That(database.Orders, Has.Count.EqualTo(1));
            var order = database.Orders[0];
            Assert.That(order.Price, Is.Positive);
            if (account.Balance < order.Price)
                Assert.That(bank.TryBankDeposit(buyer, order.Price, tax: false), Is.True);

            var balance = account.Balance;
            Assert.That(balance, Is.GreaterThanOrEqualTo(order.Price));
            Assert.That(bank.TryGetBalance(SectorBankAccount.Frontier, out var sector), Is.True);
            var rate = em.GetComponent<CargoOrderConsoleComponent>(console).TaxAccounts[SectorBankAccount.Frontier];

            void Approve() => em.EventBus.RaiseLocalEvent(console, new CargoConsoleApproveOrderMessage(order.OrderId)
            {
                Actor = buyer,
                UiKey = CargoConsoleUiKey.Orders,
            });

            em.EnsureComponent<IronmanComponent>(buyer);
            Approve();
            Assert.That(order.Approved, Is.False);
            Assert.That(account.Balance, Is.EqualTo(balance));
            Assert.That(bank.TryGetBalance(SectorBankAccount.Frontier, out var afterRefusal), Is.True);
            Assert.That(afterRefusal, Is.EqualTo(sector));

            em.RemoveComponent<IronmanComponent>(buyer);
            Approve();
            Assert.That(order.Approved, Is.True);
            Approve();
            Assert.That(account.Balance, Is.EqualTo(balance - order.Price));
            Assert.That(bank.TryGetBalance(SectorBankAccount.Frontier, out var afterPayment), Is.True);
            Assert.That(afterPayment, Is.EqualTo(sector + (int) (order.Price * rate)));
        });

        await pair.CleanReturnAsync();
    }
}
