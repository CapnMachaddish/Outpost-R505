#nullable enable
using System;
using Content.IntegrationTests.Tests._WG.Shipyard;
using Content.Server._NF.Bank;
using Content.Server._NF.Shipyard.Components;
using Content.Server._NF.Shipyard.Systems;
using Content.Server._WG.Contracts;
using Content.Server._WG.Shipyard;
using Content.Server._WG.Traders;
using Content.Shared._Mono.Ships.Components;
using Content.Shared._NF.Bank.Components;
using Content.Shared._NF.Shipyard;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._NF.Shipyard.Events;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared._WG.Contracts;
using Content.Shared._WG.Traders;
using Content.Shared.Containers.ItemSlots;
using Robust.Server.GameObjects;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.UnitTesting;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._WG.Underground;

/// <summary>Exercise the actual console and resale handlers even if the client ignores a locked listing.</summary>
[TestFixture]
public sealed class GrailShipPurchaseTest
{
    [Test]
    public async Task StandingCheckedBeforePayment()
    {
        const string hull = "WGExcelsior";
        const string fixer = "WGContractorHollow";
        const ShipyardConsoleUiKey key = ShipyardConsoleUiKey.Syndicate;
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        var session = server.PlayerMan.GetSessionById(pair.Client.Session!.UserId);
        var contracts = em.System<WGContractSystem>();
        var market = em.System<UsedShipMarketSystem>();
        var yard = em.System<ShipyardSystem>();
        EntityUid console = default, buyer = default, card = default;
        WGContractHolder holder = default;
        UsedShipListing? listing = null;

        await server.WaitAssertion(() =>
        {
            (console, buyer, card) = IronmanShipPurchaseTest.SpawnShipyard(em, map, session, "ComputerShipyardSyndicate", "Buyer");
            holder = contracts.HolderOf(buyer)!.Value;
            contracts.EnsureLoaded(holder);
            var vessel = server.ProtoMan.Index<VesselPrototype>(hull);
            Assert.That(em.System<MapLoaderSystem>().TryLoadGrid(map.MapId, vessel.ShuttlePath, out var grid), Is.True);
            var ship = grid!.Value.Owner;
            em.EnsureComponent<VesselComponent>(ship).VesselId = hull;
            Assert.That(market.TryCapture(ship, console, vessel.Price, 0f, TimeSpan.Zero, out listing), Is.True);
        });
        await PoolManager.WaitUntil(server, () => contracts.StandingLoaded(holder) && listing!.Ready);
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            contracts.GrantStanding(holder, fixer, 249 - contracts.Standing(holder, fixer));
            var reason = contracts.HullLocked(buyer, hull);
            Assert.That(reason, Is.Not.Null);
            var bank = em.EnsureComponent<BankAccountComponent>(buyer);
            Assert.That(em.System<BankSystem>().TryBankDeposit(buyer, 500000, tax: false), Is.True);
            var before = bank.Balance;
            Assert.That(em.System<UserInterfaceSystem>().TryOpenUi(console, key, buyer), Is.True);

            void Refused(EntityUid payment)
            {
                Assert.That(yard.GetAvailableShuttles(console, targetId: payment).available, Does.Contain(hull));
                yard.LastConsolePopup = null;
                em.EventBus.RaiseLocalEvent(console, new ShipyardConsolePurchaseMessage(hull) { Actor = buyer, UiKey = key });
                Assert.That(yard.LastConsolePopup, Is.EqualTo(reason));
                Assert.That(em.HasComponent<ShuttleDeedComponent>(payment), Is.False);
                Assert.That(bank.Balance, Is.EqualTo(before));
            }

            Refused(card);
            var slots = em.System<ItemSlotsSystem>();
            Assert.That(slots.TryEject(console, ShipyardConsoleComponent.TargetIdCardSlotId, null, out _), Is.True);
            var ticket = em.SpawnAttachedTo("ShipVoucherFrontierService", map.GridCoords);
            var voucher = em.GetComponent<ShipyardVoucherComponent>(ticket);
            voucher.Vessels.Add(hull);
            var remaining = voucher.RedemptionsLeft;
            Assert.That(slots.TryInsert(console, ShipyardConsoleComponent.TargetIdCardSlotId, ticket, null), Is.True);
            Refused(ticket);
            Assert.That(voucher.RedemptionsLeft, Is.EqualTo(remaining));

            var dealer = em.SpawnAttachedTo("WGTraderUsedShips", map.GridCoords);
            var trader = em.GetComponent<TraderComponent>(dealer);
            em.System<IdCardOwnerSystem>().Stamp(card, buyer);
            trader.Held.Add(card);
            trader.Customer = buyer;
            Assert.That(listing!.DesignId?.Id, Is.EqualTo(hull));
            em.EventBus.RaiseLocalEvent(dealer, new TraderUsedShipBuyMessage(listing.Id)
            {
                Actor = buyer,
                UiKey = TraderUiKey.UsedShips,
            });
            Assert.That(trader.CurrentLine, Is.EqualTo(reason));
            Assert.That(market.GetAvailable(), Does.Contain(listing));
            Assert.That(em.HasComponent<ShuttleDeedComponent>(card), Is.False);
            Assert.That(bank.Balance, Is.EqualTo(before));
        });
        await PoolManager.WaitUntil(server, () => contracts.SavesComplete);
        await pair.CleanReturnAsync();
    }
}
