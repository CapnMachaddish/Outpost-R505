#nullable enable
using System.Linq;
using System.Numerics;
using Content.Client._WG.ShiftEnd;
using Content.IntegrationTests.Tests._WG.Cyborgs;
using Content.IntegrationTests.Tests._WG.Drydock;
using Content.IntegrationTests.Tests._WG.Shipyard;
using Content.Server._CorvaxNext.Silicons.Borgs;
using Content.Server._NF.Bank;
using Content.Server._NF.Shipyard.Systems;
using Content.Server._WG.ScratchTickets;
using Content.Server._WG.ShiftEnd;
using Content.Server._WG.StationRoles;
using Content.Server.RoundEnd;
using Content.Server.Shuttles.Systems;
using Content.Shared._CorvaxNext.Silicons.Borgs.Components;
using Content.Shared._NF.Bank.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared._WG.Companies;
using Content.Shared._WG.ScratchTickets;
using Content.Shared._WG.StationRoles;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Ghost;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mind;
using Content.Shared.Players;
using Content.Shared.Stacks;
using Robust.Client.UserInterface;
using Content.Shared.Shuttles.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.ShiftEnd;

/// <summary>
/// The shift-end call starts the countdown, settles wages and opens the panel; the panel banks cash and tickets; and the
/// main station's shipyard buys a ship that isn't docked, with its owner aboard.
/// </summary>
[TestFixture]
[TestOf(typeof(WGShiftEndSystem))]
public sealed class WGShiftEndTest
{
    private const int UnpaidSeconds = 450;

    [Test]
    public async Task CallOpensThePanelAndCancelRecalls()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            DummyTicker = false,
            Connected = true,
            Dirty = true,
        });
        var server = pair.Server;
        var entMan = server.EntMan;
        var shiftEnd = server.System<WGShiftEndSystem>();
        var roundEnd = server.System<RoundEndSystem>();
        var map = await pair.CreateTestMap();
        var payer = EntityUid.Invalid;
        var before = 0;

        await server.WaitPost(() =>
        {
            payer = DrydockTest.CreatePayer(pair, map.MapId);
            var session = server.PlayerMan.GetSessionById(pair.Client.Session!.UserId);
            var prefs = server.ResolveDependency<Content.Server.Preferences.Managers.IServerPreferencesManager>();
            server.System<WGStationSalarySystem>().AssignRole(payer, session, "SecurityGuard",
                prefs.GetPreferences(session.UserId).SelectedCharacterIndex);
#pragma warning disable RA0002
            entMan.GetComponent<WGStationRoleComponent>(payer).UnpaidSeconds = UnpaidSeconds;
#pragma warning restore RA0002
            before = entMan.GetComponent<BankAccountComponent>(payer).Balance;
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(roundEnd.IsRoundEndRequested(), Is.False, "A round-end countdown was already running.");
            // Duty is sampled a minute at a time, and a sample can land in the ticks above; the call settles what is
            // unpaid when it is made.
            var unpaid = entMan.GetComponent<WGStationRoleComponent>(payer).UnpaidSeconds;
            Assert.That(unpaid, Is.GreaterThanOrEqualTo(UnpaidSeconds));
            Assert.That(shiftEnd.Start(TimeSpan.FromMinutes(10), null), Is.Null);
            Assert.That(shiftEnd.Start(TimeSpan.FromMinutes(10), null), Is.Not.Null, "A second call should be refused.");

            var wage = server.ProtoMan.Index<WGStationSalaryPrototype>("SecurityGuard").Wage;
            using (Assert.EnterMultipleScope())
            {
                Assert.That(shiftEnd.Active);
                Assert.That(roundEnd.IsRoundEndRequested(), "The call didn't start the round-end countdown.");
                Assert.That(entMan.HasComponent<WGShiftEndActionsComponent>(payer), "The body got no action to reopen the panel.");
                Assert.That(entMan.GetComponent<WGStationRoleComponent>(payer).UnpaidSeconds, Is.Zero, "Duty time was left unpaid.");
                Assert.That(entMan.GetComponent<BankAccountComponent>(payer).Balance,
                    Is.EqualTo(before + (int) ((long) wage * unpaid / WGCompanyPolicy.PayrollHourSeconds)),
                    "The partial payday wasn't paid.");
            }
        });
        await pair.RunTicksSync(10);

        await pair.Client.WaitAssertion(() =>
        {
            var ui = pair.Client.ResolveDependency<IUserInterfaceManager>();
            Assert.That(ui.WindowRoot.Children.OfType<WGShiftEndWindow>().Any(), "The player's panel didn't open.");
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(shiftEnd.Cancel(null), Is.Null);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(shiftEnd.Active, Is.False);
                Assert.That(roundEnd.IsRoundEndRequested(), Is.False, "Calling it off left the countdown running.");
                Assert.That(entMan.HasComponent<WGShiftEndActionsComponent>(payer), Is.False, "The action outlived the call.");
            }
        });
        await pair.RunTicksSync(10);

        await pair.Client.WaitAssertion(() =>
        {
            var ui = pair.Client.ResolveDependency<IUserInterfaceManager>();
            Assert.That(ui.WindowRoot.Children.OfType<WGShiftEndWindow>().Any(), Is.False, "The panel stayed open after the call-off.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>An AI gets no panel, in its core or driving a cyborg. The cyborg's own player does.</summary>
    [Test]
    public async Task AiGetsNoPanel()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            DummyTicker = false,
            Connected = true,
            Dirty = true,
        });
        var server = pair.Server;
        var entMan = server.EntMan;
        var shiftEnd = server.System<WGShiftEndSystem>();
        var remotes = server.System<AiRemoteControlSystem>();
        var minds = server.System<SharedMindSystem>();
        var map = await pair.CreateTestMap();
        var session = server.PlayerMan.GetSessionById(pair.Client.Session!.UserId);
        EntityUid brain = default, borg = default, mind = default;

        await server.WaitPost(() =>
        {
            // Funds the character both bodies pay from.
            DrydockTest.CreatePayer(pair, map.MapId);
            server.System<SharedMapSystem>().SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(1, 0), map.Tile.Tile);
            brain = WGAiTestHelpers.SpawnAi(entMan, map.GridCoords);
            borg = entMan.SpawnAttachedTo("BorgChassisEngineer", new EntityCoordinates(map.Grid.Owner, new Vector2(1.5f, 0.5f)));
            entMan.EnsureComponent<AiRemoteControllerComponent>(borg);
            minds.WipeMind(session.ContentData()?.Mind);
            mind = minds.CreateMind(session.UserId).Owner;
            minds.TransferTo(mind, brain);
        });
        await pair.RunTicksSync(5);

        void AssertNoPanel(EntityUid body)
        {
            Assert.That(session.AttachedEntity, Is.EqualTo(body));
            var before = entMan.GetComponent<BankAccountComponent>(body).Balance;
            Assert.That(before, Is.GreaterThan(500), "Precondition: the AI has money.");
            shiftEnd.Offer(session);
            shiftEnd.Withdraw(session, 500);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(entMan.HasComponent<WGShiftEndActionsComponent>(body), Is.False, "An AI got the shift-end panel.");
                Assert.That(shiftEnd.BuildState(session).Bank, Is.Null, "The panel shows an AI its account.");
                Assert.That(entMan.GetComponent<BankAccountComponent>(body).Balance, Is.EqualTo(before), "An AI withdrew cash from the panel.");
            }
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(shiftEnd.Start(TimeSpan.FromMinutes(10), null), Is.Null);
            AssertNoPanel(brain);
            remotes.AiTakeControl(brain, borg);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            AssertNoPanel(borg);
            remotes.ReturnMindIntoAi(borg);
            minds.TransferTo(mind, borg);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(session.AttachedEntity, Is.EqualTo(borg));
            Assert.That(entMan.HasComponent<WGShiftEndActionsComponent>(borg), "A cyborg with its own player got no panel.");
            Assert.That(shiftEnd.BuildState(session).Bank, Is.Not.Null);

            // The AI goes out in the same cyborg after its player has left it.
            minds.TransferTo(mind, brain);
            remotes.AiTakeControl(brain, borg);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            AssertNoPanel(borg);
            Assert.That(shiftEnd.Cancel(null), Is.Null);
        });
        await pair.RunTicksSync(10);

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PanelBanksCashAndTickets()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            DummyTicker = false,
            Connected = true,
            Dirty = true,
        });
        var server = pair.Server;
        var entMan = server.EntMan;
        var shiftEnd = server.System<WGShiftEndSystem>();
        var hands = server.System<SharedHandsSystem>();
        var map = await pair.CreateTestMap();
        var payer = EntityUid.Invalid;
        var start = 0;

        await server.WaitPost(() =>
        {
            payer = DrydockTest.CreatePayer(pair, map.MapId);
            start = entMan.GetComponent<BankAccountComponent>(payer).Balance;
            Assert.That(shiftEnd.Start(TimeSpan.FromMinutes(10), null), Is.Null);
        });
        await pair.RunTicksSync(5);

        var session = server.PlayerMan.GetSessionById(pair.Client.Session!.UserId);
        int Balance() => entMan.GetComponent<BankAccountComponent>(payer).Balance;

        // Withdrawn credits land in hand.
        await server.WaitPost(() => shiftEnd.Withdraw(session, 500));
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            var held = hands.EnumerateHeld(payer).Where(item => entMan.HasComponent<StackComponent>(item)).ToList();
            using (Assert.EnterMultipleScope())
            {
                Assert.That(Balance(), Is.EqualTo(start - 500));
                Assert.That(held, Has.Count.EqualTo(1), "The withdrawn credits weren't handed over.");
                Assert.That(entMan.GetComponent<StackComponent>(held[0]).Count, Is.EqualTo(500));
            }
        });

        // Depositing takes what is carried, less the deposit ATM's taxes.
        await server.WaitPost(() => shiftEnd.Deposit(session));
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            var taxes = 0;
            if (server.ProtoMan.Index<EntityPrototype>("ComputerBankATM").TryComp<BankATMComponent>(out var atm, entMan.ComponentFactory))
            {
                foreach (var (_, coeff) in atm.TaxAccounts)
                    taxes += coeff > 0 ? (int) Math.Floor(500 * coeff) : 0;
            }

            using (Assert.EnterMultipleScope())
            {
                Assert.That(hands.EnumerateHeld(payer).Any(item => entMan.HasComponent<StackComponent>(item)), Is.False,
                    "The credits were left in hand.");
                // The bank's own deposit tax may send part of a large balance's deposit to savings.
                Assert.That(Balance(), Is.GreaterThan(start - 500).And.AtMost(start - taxes), "The deposit didn't reach the bank.");
            }
        });

        // A scratched winner in hand is cashed; a fresh one is left alone.
        var winner = EntityUid.Invalid;
        var fresh = EntityUid.Invalid;
        var beforeTickets = 0;
        await server.WaitPost(() =>
        {
            var tickets = server.System<WGScratchTicketSystem>();
            winner = entMan.SpawnAttachedTo("WGScratchTicket", entMan.GetComponent<TransformComponent>(payer).Coordinates);
            fresh = entMan.SpawnAttachedTo("WGScratchTicket", entMan.GetComponent<TransformComponent>(payer).Coordinates);
            var ticket = entMan.GetComponent<WGScratchTicketComponent>(winner);
            ticket.Prize = 1000;
            tickets.Reveal((winner, ticket), payer);
            entMan.GetComponent<WGScratchTicketComponent>(fresh).Prize = 1000;
            Assert.That(hands.TryPickupAnyHand(payer, winner, checkActionBlocker: false));
            Assert.That(hands.TryPickupAnyHand(payer, fresh, checkActionBlocker: false));
            beforeTickets = Balance();
            shiftEnd.CashTickets(session);
        });
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(entMan.Deleted(winner), "The winning ticket wasn't taken.");
                Assert.That(entMan.Deleted(fresh), Is.False, "An unscratched ticket was taken.");
                Assert.That(Balance(), Is.EqualTo(beforeTickets + 1000), "The prize didn't reach the bank.");
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The main station's shipyard is a console, or a dealer in its place as at Caelestinus Central.</summary>
    [TestCase(false)]
    [TestCase(true)]
    public async Task SellsAShipWhereverItIs(bool dealer)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var shipyard = server.System<ShipyardSystem>();
        var map = await pair.CreateTestMap();
        var session = server.PlayerMan.GetSessionById(pair.Client.Session!.UserId);

        var console = EntityUid.Invalid;
        var customer = EntityUid.Invalid;
        var idCard = EntityUid.Invalid;

        await server.WaitPost(() =>
        {
            (console, customer, idCard) = IronmanShipPurchaseTest.SpawnShipyard(entMan, map, session);

            // The shift-end shipyard is the main station's: the one hosting sector services. On a reused server another
            // station may have claimed that, so this one is marked as the host outright.
            var station = server.System<Content.Server.Station.Systems.StationSystem>().GetOwningStation(console)!.Value;
#pragma warning disable RA0002
            var host = entMan.GetComponent<Content.Server._NF.SectorServices.StationSectorServiceHostComponent>(station);
            if (!host.SectorUid.Valid)
                host.SectorUid = entMan.Spawn();
#pragma warning restore RA0002
            // Just the price, so the sale's deposit lands on a near-empty account the deposit tax leaves alone.
            var bank = entMan.EnsureComponent<BankAccountComponent>(customer);
            var price = server.ProtoMan.Index<VesselPrototype>("Guppy").Price;
            if (bank.Balance < price)
                Assert.That(server.System<BankSystem>().TryBankDeposit(customer, price - bank.Balance, tax: false));
        });
        await pair.RunTicksSync(5);

        await server.WaitPost(() =>
        {
            IronmanShipPurchaseTest.OpenListing(entMan, console, customer);
            IronmanShipPurchaseTest.Purchase(entMan, console, customer);
            Assert.That(entMan.HasComponent<ShuttleDeedComponent>(idCard), $"The purchase failed: {shipyard.LastConsolePopup}");

            // The card goes back in the customer's hand, as it would be carried.
            Assert.That(server.System<ItemSlotsSystem>().TryEject(console, ShipyardConsoleComponent.TargetIdCardSlotId, null, out _));
            Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(customer, idCard, checkActionBlocker: false));
        });

        var shuttle = EntityUid.Invalid;
        var brain = EntityUid.Invalid;
        var aiMind = EntityUid.Invalid;
        await server.WaitPost(() => Assert.That(shipyard.TryGetDeedShip(idCard, out shuttle)));

        // Let the delivery arrive, then cast it off from the station.
        await PoolManager.WaitUntil(server, () => !entMan.HasComponent<FTLComponent>(shuttle), maxTicks: 3000);
        await server.WaitPost(() =>
        {
            var docking = server.System<DockingSystem>();
            foreach (var dock in docking.GetDocks(shuttle))
                docking.Undock(dock);

            if (dealer)
            {
                entMan.DeleteEntity(console);
                entMan.SpawnAttachedTo("WGTraderShipyard", new EntityCoordinates(map.Grid.Owner, 0.5f, 0.5f));
            }

            // The owner stands aboard.
            entMan.System<SharedTransformSystem>().SetCoordinates(customer, new EntityCoordinates(shuttle, 0, 0));

            // So does an AI, in its core, on a tile far enough from the owner not to push them off the ship.
            var tile = server.System<SharedMapSystem>().GetAllTiles(shuttle, entMan.GetComponent<MapGridComponent>(shuttle))
                .First(candidate => candidate.GridIndices.LengthSquared > 9);
            brain = WGAiTestHelpers.SpawnAi(entMan, new EntityCoordinates(shuttle, tile.X + 0.5f, tile.Y + 0.5f));
            var minds = server.System<SharedMindSystem>();
            aiMind = minds.CreateMind(null, "Ship AI").Owner;
            minds.TransferTo(aiMind, brain);
        });
        await pair.RunTicksSync(5);

        var before = 0;
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<TransformComponent>(customer).GridUid, Is.EqualTo(shuttle), "The owner isn't aboard.");
            Assert.That(shipyard.TryShiftEndQuote(customer, out var quoted, out var quote, out _));
            Assert.That(quoted, Is.EqualTo(shuttle));
            Assert.That(quote, Is.Positive, "The ship was quoted at nothing.");

            before = entMan.GetComponent<BankAccountComponent>(customer).Balance;
            Assert.That(shipyard.TryShiftEndSell(customer, out var refusal), $"The sale was refused: {refusal}");

            // The AI has no body to leave at the station, so its player is a ghost there.
            Assert.That(server.System<SharedMindSystem>().TryGetMind(brain, out _, out _), Is.False, "The AI was left in its brain.");
            var body = entMan.GetComponent<MindComponent>(aiMind).CurrentEntity;
            Assert.That(entMan.HasComponent<GhostComponent>(body), Is.True, "The AI's player isn't a ghost.");
            Assert.That(entMan.GetComponent<TransformComponent>(body!.Value).GridUid, Is.EqualTo(map.Grid.Owner), "The ghost went with the ship.");
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(entMan.GetComponent<TransformComponent>(customer).GridUid, Is.EqualTo(map.Grid.Owner),
                    "The owner wasn't moved to the station.");
                Assert.That(entMan.HasComponent<ShuttleDeedComponent>(idCard), Is.False, "The deed outlived the sale.");
                Assert.That(server.System<SharedHandsSystem>().IsHolding(customer, idCard), "The card wasn't handed back.");
                Assert.That(entMan.GetComponent<BankAccountComponent>(customer).Balance, Is.GreaterThan(before), "The sale paid nothing.");
                Assert.That(entMan.Count<Content.Shared._WG.ShiftEnd.WGShiftEndShipyardComponent>(), Is.Zero,
                    "The hidden shipyard outlived the sale.");
            }
        });

        await pair.CleanReturnAsync();
    }
}
