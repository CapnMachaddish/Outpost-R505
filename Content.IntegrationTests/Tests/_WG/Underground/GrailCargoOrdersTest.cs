#nullable enable
using System.Numerics;
using Content.Server._NF.Bank;
using Content.Server.Cargo.Components;
using Content.Server.Cargo.Systems;
using Content.Server.Station.Systems;
using Content.Shared._NF.Bank.Components;
using Content.Shared.Cargo;
using Content.Shared.Cargo.Components;
using Content.Shared.Cargo.Events;
using Content.Shared.Maps;
using Content.Shared.Mind;
using Content.Shared.Players;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Underground;

/// <summary>The Grail's order console sells to a visitor with no ID access, and its telepad brings the goods in (feedback 2473).</summary>
[TestFixture]
[TestOf(typeof(CargoSystem))]
public sealed class GrailCargoOrdersTest
{
    private static ProtoId<GameMapPrototype> GrailMap => "Underground";
    private static EntProtoId ConsoleProto => "WGComputerCargoOrdersHollow";
    private static EntProtoId ProductProto => "PlasmaCanister";

    [Test]
    public async Task TelepadBringsInWhatTheConsoleSells()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var session = server.PlayerMan.GetSessionById(pair.Client.Session!.UserId);
        EntityUid grid = default, station = default, console = default, telepad = default, buyer = default;

        await server.WaitAssertion(() =>
        {
            var gameMap = server.ProtoMan.Index(GrailMap);
            Assert.That(em.System<MapLoaderSystem>().TryLoadGrid(map.MapId, gameMap.MapPath, out var loaded, offset: new Vector2(500f, 500f)), Is.True);
            grid = loaded!.Value.Owner;
            station = em.System<StationSystem>().InitializeNewStation(gameMap.Stations["Underground"], [grid]);

            var consoles = em.EntityQueryEnumerator<CargoOrderConsoleComponent, TransformComponent>();
            while (consoles.MoveNext(out var uid, out _, out var xform))
            {
                if (xform.GridUid == grid)
                    console = uid;
            }

            var telepads = em.EntityQueryEnumerator<CargoTelepadComponent, TransformComponent>();
            while (telepads.MoveNext(out var uid, out _, out var xform))
            {
                if (xform.GridUid == grid)
                    telepad = uid;
            }

            Assert.That(console, Is.Not.EqualTo(EntityUid.Invalid), "The Grail has no order console.");
            Assert.That(telepad, Is.Not.EqualTo(EntityUid.Invalid), "The Grail has no telepad.");
            Assert.That(em.GetComponent<MetaDataComponent>(console).EntityPrototype?.ID, Is.EqualTo(ConsoleProto.Id));
            Assert.That(em.GetComponent<CargoOrderConsoleComponent>(console).TaxAccounts.Keys,
                Is.EquivalentTo(new[] { SectorBankAccount.BlackMarket }), "An outlaw station pays Central or the TSF.");

            var at = em.GetComponent<TransformComponent>(console).Coordinates;
            var minds = server.System<SharedMindSystem>();
            minds.WipeMind(session.ContentData()?.Mind);
            buyer = em.SpawnAttachedTo("MobHuman", at.Offset(new Vector2(1f, 0f)));
            minds.TransferTo(minds.CreateMind(session.UserId).Owner, buyer);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            var orders = em.GetComponent<StationCargoOrderDatabaseComponent>(station).Orders;
            em.EnsureComponent<BankAccountComponent>(buyer);
            em.EventBus.RaiseLocalEvent(console, new CargoConsoleAddOrderMessage("Buyer", "Fuel", "AtmosphericsPlasma", 1)
            {
                Actor = buyer,
                UiKey = CargoConsoleUiKey.Orders,
            });
            Assert.That(orders, Has.Count.EqualTo(1), "The console doesn't sell the public list.");
            Assert.That(server.System<BankSystem>().TryBankDeposit(buyer, orders[0].Price, tax: false), Is.True);
            em.EventBus.RaiseLocalEvent(console, new CargoConsoleApproveOrderMessage(orders[0].OrderId)
            {
                Actor = buyer,
                UiKey = CargoConsoleUiKey.Orders,
            });
            Assert.That(orders[0].Approved, Is.True, "A visitor with no ID access can't approve an order.");
        });

        // One turn of the telepad, and a little over.
        await pair.RunSeconds(13);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<StationCargoOrderDatabaseComponent>(station).Orders, Is.Empty, "The telepad never took the order.");

            var pad = em.GetComponent<TransformComponent>(telepad).LocalPosition;
            var arrived = false;
            var query = em.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out _, out var meta, out var xform))
            {
                arrived |= meta.EntityPrototype?.ID == ProductProto.Id && xform.GridUid == grid && (xform.LocalPosition - pad).Length() < 1.5f;
            }

            Assert.That(arrived, Is.True, "The goods didn't arrive on the telepad.");
        });

        await pair.CleanReturnAsync();
    }
}
