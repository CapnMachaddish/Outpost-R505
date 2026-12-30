#nullable enable
using Content.Server._NF.Bank;
using Content.Server._NF.SectorServices;
using Content.Server._NF.Shipyard.Systems;
using Content.Server.Preferences.Managers;
using Content.Server.Station.Systems;
using Content.Server.StationRecords;
using Content.Server.StationRecords.Systems;
using Content.Shared._NF.Bank.Components;
using Content.Shared._NF.Shipyard;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._NF.Shipyard.Events;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared._WG.ShipAccess;
using Content.Shared.Access.Systems;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Mind;
using Content.Shared.Players;
using Content.Shared.Preferences;
using Content.Shared.Station.Components;
using Content.Shared.StationRecords;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Serilog.Events;

namespace Content.IntegrationTests.Tests._WG.Shipyard;

/// <summary>
/// A ship bought with a card that has no crew record, such as an agent ID from the uplink, keys its doors to that
/// card: the purchase writes the card a record on the ship's station.
/// </summary>
[TestFixture]
[TestOf(typeof(ShipyardSystem))]
public sealed class AgentIdShipPurchaseTest
{
    private const string VesselProto = "Guppy";
    private const string AgentCard = "AgentIDCard";
    private const string Alias = "Ophelia Visaros";
    private const string VoucherProto = "ShipVoucherFrontierService";
    private const string VoucherVessel = "Spessbite";

    [Test]
    public async Task AgentIdBecomesOwnerKey()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var session = server.PlayerMan.GetSessionById(pair.Client.Session!.UserId);

        var console = EntityUid.Invalid;
        var customer = EntityUid.Invalid;
        var agentCard = EntityUid.Invalid;

        await server.WaitPost(() =>
        {
            (console, customer, var slotted) = IronmanShipPurchaseTest.SpawnShipyard(entMan, map, session);

            var slots = entMan.System<ItemSlotsSystem>();
            Assert.That(slots.TryEject(console, ShipyardConsoleComponent.TargetIdCardSlotId, null, out _), Is.True);
            entMan.DeleteEntity(slotted);

            agentCard = entMan.SpawnAttachedTo(AgentCard, new EntityCoordinates(map.Grid.Owner, 0.5f, 0.5f));
            Assert.That(entMan.System<SharedIdCardSystem>().TryChangeFullName(agentCard, Alias), Is.True);
            Assert.That(slots.TryInsert(console, ShipyardConsoleComponent.TargetIdCardSlotId, agentCard, null), Is.True);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<StationRecordKeyStorageComponent>(agentCard).Key, Is.Null,
                "A fresh agent ID should start without a crew record.");
            var profile = (HumanoidCharacterProfile) server.ResolveDependency<IServerPreferencesManager>()
                .GetPreferences(session.UserId).SelectedCharacter;
            Assert.That(profile.Name, Is.Not.EqualTo(Alias), "Precondition: the alias differs from the character's name.");

            var price = server.ResolveDependency<IPrototypeManager>().Index<VesselPrototype>(VesselProto).Price;
            var bank = entMan.EnsureComponent<BankAccountComponent>(customer);
            if (bank.Balance < price)
                Assert.That(entMan.System<BankSystem>().TryBankDeposit(customer, price, tax: false), Is.True, "Could not fund the account.");

            IronmanShipPurchaseTest.OpenListing(entMan, console, customer);
            IronmanShipPurchaseTest.Purchase(entMan, console, customer, Alias);

            Assert.That(entMan.TryGetComponent<ShuttleDeedComponent>(agentCard, out var deed), Is.True, "The sale should have gone through.");
            Assert.That(entMan.GetComponent<StationRecordKeyStorageComponent>(agentCard).Key, Is.Not.Null,
                "The agent ID should have been given a crew record.");
            Assert.That(entMan.System<WGShipAccessSystem>().TryGetKey(agentCard, out _), Is.True,
                "The agent ID's record should be one a door can be keyed to.");
            Assert.That(entMan.System<StationRecordsSystem>()
                    .TryGetRecord<GeneralStationRecord>(entMan.GetComponent<StationRecordKeyStorageComponent>(agentCard).Key!.Value, out var record),
                Is.True);
            Assert.That(record!.Name, Is.EqualTo(Alias), "The record should take the card's printed name, not the character's.");
            Assert.That(record.Fingerprint, Is.Null, "The record shouldn't tie the card to the buyer's fingerprints.");
            Assert.That(record.DNA, Is.Null, "The record shouldn't tie the card to the buyer's DNA.");
            Assert.That(deed!.ShuttleUid, Is.Not.Null);
        });

        // Owner keys are rechecked every two seconds.
        await pair.RunTicksSync(200);

        await server.WaitAssertion(() =>
        {
            var shipAccess = entMan.System<WGShipAccessSystem>();
            var grid = entMan.GetComponent<ShuttleDeedComponent>(agentCard).ShuttleUid!.Value;
            Assert.That(shipAccess.TryGetKey(agentCard, out var key), Is.True);
            Assert.That(entMan.GetComponent<WGShipAccessComponent>(grid).OwnerKeys, Does.Contain(key),
                "The agent ID should open the ship it bought.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// An agent ID that sells the ship it bought is back to holding no deed and no record key, and its next ship is
    /// filed under the card's name and opens for it.
    /// </summary>
    [Test]
    public async Task AgentIdSellsAndBuysAgain()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var protoMan = server.ResolveDependency<IPrototypeManager>();
        var session = server.PlayerMan.GetSessionById(pair.Client.Session!.UserId);
        var vessel = protoMan.Index<VesselPrototype>(VesselProto);

        var console = EntityUid.Invalid;
        var customer = EntityUid.Invalid;
        var card = EntityUid.Invalid;
        var firstShip = EntityUid.Invalid;

        void BuyAtConsole()
        {
            IronmanShipPurchaseTest.OpenListing(entMan, console, customer);
            IronmanShipPurchaseTest.Purchase(entMan, console, customer, Alias);
        }

        await server.WaitPost(() =>
        {
            // A sale needs the ship docked to the station, so the station is a hull with docking ports.
            var mapSys = entMan.System<SharedMapSystem>();
            Assert.That(entMan.System<MapLoaderSystem>().TryLoadGrid(map.MapId, vessel.ShuttlePath, out var dock), Is.True);
            var dockGrid = dock!.Value;

            var station = entMan.Spawn();
            entMan.EnsureComponent<StationDataComponent>(station);
            entMan.EnsureComponent<StationRecordsComponent>(station);
            entMan.EnsureComponent<StationSectorServiceHostComponent>(station);
            entMan.System<StationSystem>().AddGridToStation(station, dockGrid.Owner);

            mapSys.SetTile(dockGrid.Owner, dockGrid.Comp, new Vector2i(40, 40), map.Tile.Tile);
            mapSys.SetTile(dockGrid.Owner, dockGrid.Comp, new Vector2i(41, 40), map.Tile.Tile);
            console = entMan.SpawnAttachedTo("ComputerShipyard", new EntityCoordinates(dockGrid.Owner, 40.5f, 40.5f));

            var minds = entMan.System<SharedMindSystem>();
            minds.WipeMind(session.ContentData()?.Mind);
            customer = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(dockGrid.Owner, 41.5f, 40.5f));
            minds.TransferTo(minds.CreateMind(session.UserId).Owner, customer);

            card = entMan.SpawnAttachedTo(AgentCard, new EntityCoordinates(dockGrid.Owner, 40.5f, 40.5f));
            Assert.That(entMan.System<SharedIdCardSystem>().TryChangeFullName(card, Alias), Is.True);
            Assert.That(entMan.System<ItemSlotsSystem>().TryInsert(console, ShipyardConsoleComponent.TargetIdCardSlotId, card, null), Is.True);
        });
        await pair.RunTicksSync(5);

        // A ship bought in sight of the client reaches it already docked, and the engine's client joint system logs
        // an error while it links the dock joint from both sides, then links it. Only that message is accepted.
        static bool DockJointRace(string sawmill, LogEvent log)
            => sawmill == "system.joint" && log.RenderMessage().Contains("the joint already existed");

        pair.ClientLogHandler.JudgeLog += DockJointRace;
        try
        {
            await server.WaitAssertion(() =>
            {
                var bank = entMan.EnsureComponent<BankAccountComponent>(customer);
                if (bank.Balance < vessel.Price * 2)
                    Assert.That(entMan.System<BankSystem>().TryBankDeposit(customer, vessel.Price * 2, tax: false), Is.True);

                BuyAtConsole();
                Assert.That(entMan.TryGetComponent<ShuttleDeedComponent>(card, out var deed), Is.True,
                    $"The first purchase should go through; the console said: {entMan.System<ShipyardSystem>().LastConsolePopup}");
                firstShip = deed!.ShuttleUid!.Value;
            });
            // Lets the ship finish docking.
            await pair.RunTicksSync(200);

            await server.WaitAssertion(() =>
            {
                var shipyard = entMan.System<ShipyardSystem>();
                shipyard.LastConsolePopup = null;
                entMan.EventBus.RaiseLocalEvent(console, new ShipyardConsoleSellMessage
                {
                    Actor = customer,
                    UiKey = ShipyardConsoleUiKey.Shipyard,
                });

                Assert.That(entMan.HasComponent<ShuttleDeedComponent>(card), Is.False,
                    $"The sale should take the deed off the card; the console said: {shipyard.LastConsolePopup}");
            });
            // A sold hull is taken apart over many ticks.
            for (var i = 0; i < 60 && !entMan.Deleted(firstShip); i++)
                await pair.RunTicksSync(10);

            await server.WaitAssertion(() =>
            {
                Assert.That(entMan.Deleted(firstShip), Is.True, "The sold ship should be gone.");

                Assert.That(entMan.GetComponent<StationRecordKeyStorageComponent>(card).Key, Is.Null,
                    "Selling should clear the key the purchase gave the card, as it was before.");
                var records = entMan.System<StationRecordsSystem>();

                BuyAtConsole();
                Assert.That(entMan.TryGetComponent<ShuttleDeedComponent>(card, out var deed), Is.True,
                    $"The card should be able to buy another ship after selling; the console said: {entMan.System<ShipyardSystem>().LastConsolePopup}");
                Assert.That(deed!.ShuttleUid, Is.Not.EqualTo(firstShip));

                var newKey = entMan.GetComponent<StationRecordKeyStorageComponent>(card).Key;
                Assert.That(newKey, Is.Not.Null);
                Assert.That(records.TryGetRecord<GeneralStationRecord>(newKey!.Value, out var record), Is.True,
                    "The card's record should resolve after the second purchase.");
                Assert.That(record!.Name, Is.EqualTo(Alias), "The second ship's record should take the card's name, not the character's.");
            });

            // Owner keys are rechecked every two seconds; this also lets the second ship finish docking.
            await pair.RunTicksSync(200);
        }
        finally
        {
            pair.ClientLogHandler.JudgeLog -= DockJointRace;
        }

        await server.WaitAssertion(() =>
        {
            var shipAccess = entMan.System<WGShipAccessSystem>();
            var grid = entMan.GetComponent<ShuttleDeedComponent>(card).ShuttleUid!.Value;
            Assert.That(shipAccess.TryGetKey(card, out var key), Is.True);
            Assert.That(entMan.GetComponent<WGShipAccessComponent>(grid).OwnerKeys, Does.Contain(key),
                "The card should open the second ship it bought.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A voucher has no crew record either, but it is not an ID card: a purchase with it files no record for it, and
    /// Ship Access keys the ship to the buyer's own card instead.
    /// </summary>
    [Test]
    public async Task VoucherGetsNoRecord()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var session = server.PlayerMan.GetSessionById(pair.Client.Session!.UserId);

        var console = EntityUid.Invalid;
        var customer = EntityUid.Invalid;
        var voucher = EntityUid.Invalid;

        await server.WaitPost(() =>
        {
            (console, customer, var slotted) = IronmanShipPurchaseTest.SpawnShipyard(entMan, map, session);

            var slots = entMan.System<ItemSlotsSystem>();
            Assert.That(slots.TryEject(console, ShipyardConsoleComponent.TargetIdCardSlotId, null, out _), Is.True);
            entMan.DeleteEntity(slotted);

            voucher = entMan.SpawnAttachedTo(VoucherProto, map.GridCoords);
            Assert.That(slots.TryInsert(console, ShipyardConsoleComponent.TargetIdCardSlotId, voucher, null), Is.True);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<StationRecordKeyStorageComponent>(voucher).Key, Is.Null,
                "A fresh voucher should start without a crew record.");

            entMan.EnsureComponent<BankAccountComponent>(customer);
            var shipyard = entMan.System<ShipyardSystem>();
            shipyard.LastConsolePopup = null;
            IronmanShipPurchaseTest.OpenListing(entMan, console, customer);
            entMan.EventBus.RaiseLocalEvent(console, new ShipyardConsolePurchaseMessage(VoucherVessel)
            {
                Actor = customer,
                UiKey = ShipyardConsoleUiKey.Shipyard,
            });

            Assert.That(entMan.HasComponent<ShuttleDeedComponent>(voucher), Is.True,
                $"The voucher purchase should go through; the console said: {shipyard.LastConsolePopup}");
            Assert.That(entMan.GetComponent<StationRecordKeyStorageComponent>(voucher).Key, Is.Null,
                "A voucher purchase should file no record for the voucher.");
        });

        await pair.CleanReturnAsync();
    }
}
