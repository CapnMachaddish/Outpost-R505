#nullable enable
using Content.Server._NF.Bank;
using Content.Server._NF.SectorServices;
using Content.Server._NF.Shipyard.Systems;
using Content.Server.Shuttles.Components;
using Content.Shared._NF.Bank.Components;
using Content.Shared._NF.Shipyard;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._NF.Shipyard.Events;
using Content.Shared._NF.Shipyard.Prototypes;
using Robust.Server.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Shipyard;

/// <summary>A renamed ship keeps the serial that tells it apart from others of the same name.</summary>
[TestFixture]
[TestOf(typeof(ShipyardSystem))]
public sealed class ShipSerialRenameTest
{
    private const string ConsoleProto = "ComputerShipyardScrap";

    /// <summary>A small ship with a two-part design code: "Tick SRP-MIL-" and three digits.</summary>
    private const string VesselProto = "Tick";
    private const string IdProto = "PassengerIDCard";
    private const string DeedCardProto = "ShuttleDeedIDCard";
    private const string NewName = "Orange Menace";

    /// <summary>The reported case: buy a ship at a console, then rename it there.</summary>
    [Test]
    public async Task ConsoleRenameKeepsLongSerial()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var session = server.PlayerMan.GetSessionById(pair.Client.Session!.UserId);
        var shipyard = entMan.System<ShipyardSystem>();

        var console = EntityUid.Invalid;
        var customer = EntityUid.Invalid;
        var idCard = EntityUid.Invalid;

        await server.WaitPost(() =>
        {
            (console, customer, idCard) = IronmanShipPurchaseTest.SpawnShipyard(entMan, map, session, ConsoleProto);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var price = server.ResolveDependency<IPrototypeManager>().Index<VesselPrototype>(VesselProto).Price;
            var bank = entMan.EnsureComponent<BankAccountComponent>(customer);
            if (bank.Balance < price)
                Assert.That(entMan.System<BankSystem>().TryBankDeposit(customer, price, tax: false), Is.True, "Could not fund the account.");

            Assert.That(entMan.System<UserInterfaceSystem>().TryOpenUi(console, ShipyardConsoleUiKey.Scrap, customer), Is.True,
                "The customer should be able to open the console.");

            shipyard.LastConsolePopup = null;
            entMan.EventBus.RaiseLocalEvent(console, new ShipyardConsolePurchaseMessage(VesselProto)
            {
                Actor = customer,
                UiKey = ShipyardConsoleUiKey.Scrap,
            });

            Assert.That(entMan.TryGetComponent<ShuttleDeedComponent>(idCard, out var deed), Is.True,
                $"The sale should have gone through, but the console said: {shipyard.LastConsolePopup}");
            var ship = deed!.ShuttleUid!.Value;
            var bought = entMan.GetComponent<MetaDataComponent>(ship).EntityName;
            Assert.That(bought, Does.Match("^Tick SRP-MIL-[0-9]{3}$"), "The ship should be sold with a long serial.");
            var serial = bought.Split(' ')[^1];

            entMan.EventBus.RaiseLocalEvent(console, new ShipyardConsoleRenameMessage(NewName)
            {
                Actor = customer,
                UiKey = ShipyardConsoleUiKey.Scrap,
            });

            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<MetaDataComponent>(ship).EntityName, Is.EqualTo($"{NewName} {serial}"),
                    "The renamed ship should keep its serial.");
                Assert.That(ShipyardSystem.GetFullName(deed), Is.EqualTo($"{NewName} {serial}"),
                    "The card's deed should show the serial.");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>What counts as a serial, and that a deed card issued aboard carries it too.</summary>
    [Test]
    public async Task RenameKeepsOnlySerials()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var shipyard = entMan.System<ShipyardSystem>();
        var metaData = entMan.System<MetaDataSystem>();

        await server.WaitAssertion(() =>
        {
            // A rename looks up the ship's shuttle record, which lives on the sector service host.
            entMan.EnsureComponent<StationSectorServiceHostComponent>(entMan.Spawn());
            shipyard.SetupShipyardIfNeeded();
            var ship = map.Grid.Owner;
            entMan.EnsureComponent<ShuttleComponent>(ship);

            foreach (var (name, expected) in new[]
                     {
                         ("Vrakritatat MIL-SRP-833", $"{NewName} MIL-SRP-833"),
                         ("Guppy CIV-012", $"{NewName} CIV-012"),
                         ("Old Rust-Bucket", NewName),
                     })
            {
                entMan.RemoveComponent<ShuttleDeedComponent>(ship);
                metaData.SetEntityName(ship, name);
                var card = entMan.SpawnAttachedTo(IdProto, map.GridCoords);
                Assert.That(shipyard.GrantDeed(ship, card, "Owner"), Is.True, $"{name} should take a deed.");
                Assert.That(ShipyardSystem.GetFullName(entMan.GetComponent<ShuttleDeedComponent>(card)), Is.EqualTo(name),
                    "The deed should show the ship's whole name.");

                var issued = entMan.SpawnAttachedTo(DeedCardProto, map.GridCoords);
                Assert.That(ShipyardSystem.GetFullName(entMan.GetComponent<ShuttleDeedComponent>(issued)), Is.EqualTo(name),
                    "A deed card issued aboard should show the ship's whole name.");

                Assert.That(shipyard.TryRenameVessel(ship, NewName), Is.True, $"{name} should be renamed.");
                Assert.That(entMan.GetComponent<MetaDataComponent>(ship).EntityName, Is.EqualTo(expected), $"{name} was renamed.");

                entMan.DeleteEntity(card);
                entMan.DeleteEntity(issued);
            }
        });

        await pair.CleanReturnAsync();
    }
}
