#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._WG.UserInterface.Controls;
using Content.IntegrationTests.Pair;
using Content.IntegrationTests.Tests._WG.CargoLoad;
using Content.Server._NF.SectorServices;
using Content.Server._NF.Shipyard.Systems;
using Content.Server._WG.Companies;
using Content.Server._WG.Cyborgs;
using Content.Server._WG.ShiftEnd;
using Content.Server._WG.ShipAi;
using Content.Server._WG.Traders;
using Content.Server.EUI;
using Content.Server.GameTicking;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Server.Station.Systems;
using Content.Shared._CorvaxNext.Silicons.Borgs;
using Content.Shared._CorvaxNext.Silicons.Borgs.Components;
using Content.Shared._Mono.CCVar;
using Content.Shared._NF.Bank.Components;
using Content.Shared._NF.Shipyard;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._WG.ShipAccess;
using Content.Shared._WG.ShipAi;
using Content.Shared._WG.Traders;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Ghost;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Players;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Radio.Components;
using Content.Shared.Station.Components;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using WGAiSellUpWindow = Content.Client._WG.ShipAi.WGAiSellUpWindow;

namespace Content.IntegrationTests.Tests._WG.RoundSetup;

public sealed partial class WGRoundSetupLobbyTest
{
    /// <summary>
    /// Selling up is refused away from a shipyard and with someone aboard, which leaves the ship, the card and the money as
    /// they were. Alone at a shipyard the AI is paid once, and the ship, the core, the card and the AI are gone.
    /// </summary>
    [Test]
    public async Task AiSellsItsShipFromTheHelm()
    {
        await WithAiCrew(async (pair, crew) =>
        {
            var server = pair.Server;
            var em = server.EntMan;
            var sales = server.System<WGAiSellUpSystem>();
            var deeds = server.System<WGAiDeedSystem>();
            EntityUid ai = default, core = default, ship = default, helm = default, card = default, stowaway = default;
            var before = 0;

            await server.WaitAssertion(() =>
            {
                (ai, core, ship) = AiOf(pair);
                helm = HelmOf(em, ship);
                before = AiBalanceOf(pair);
                Assert.That(deeds.TryGetStored(core, out card), Is.True);
                Assert.That(sales.TrySell(ai, helm, out var refusal), Is.False, "A ship out in space was sold.");
                Assert.That(refusal, Is.Not.Null.And.Not.Empty);
            });

            var console = await DockAtShipyard(pair, ship);
            await server.WaitAssertion(() =>
            {
                stowaway = em.SpawnAttachedTo("MobHuman", em.GetComponent<TransformComponent>(helm).Coordinates);
                var minds = server.System<SharedMindSystem>();
                minds.TransferTo(minds.CreateMind(null, "Stowaway").Owner, stowaway);

                Assert.That(sales.TryGetOffer(ai, helm, out var offer, out var refusal), Is.True, refusal);
                Assert.That(offer!.Shipyard, Is.EqualTo(console));
                Assert.That(offer.Price, Is.GreaterThan(0));
                Assert.That(sales.TrySell(ai, helm, out refusal), Is.False, "A ship was sold with someone aboard.");
                Assert.That(refusal, Does.Contain(em.GetComponent<MetaDataComponent>(stowaway).EntityName), "The shipyard's own reason should come back.");

                // The window gets one attempt every two seconds, and shows the last answer until then.
                Assert.That(sales.Attempt(pair.Player!, ai, helm), Is.False);
                var answer = sales.GetAnswer(pair.Player!, ai, helm);
                Assert.That(answer.Refusal, Is.EqualTo(refusal));
                Assert.That(sales.Attempt(pair.Player!, ai, helm), Is.Null, "A second attempt right after the first should be ignored.");
                Assert.That(sales.GetAnswer(pair.Player!, ai, helm), Is.SameAs(answer), "The window should keep the last answer.");

                Assert.That(AiBalanceOf(pair), Is.EqualTo(before), "A refused sale paid out.");
                Assert.That(deeds.TryGetStored(core, out var kept) && kept == card, Is.True, "The card should be back in the core.");
                Assert.That(pair.Player!.AttachedEntity, Is.EqualTo(ai));
                Assert.That(server.System<WGShipAccessSystem>().IsOwner(ai, ship), Is.True, "The AI should still own the ship.");
                em.DeleteEntity(stowaway);
            });

            var after = 0;
            await server.WaitAssertion(() =>
            {
                Assert.That(sales.TrySell(ai, helm, out var refusal), Is.True, refusal);
                after = AiBalanceOf(pair);
                Assert.That(after, Is.GreaterThan(before), "The AI wasn't paid.");
                Assert.That(em.HasComponent<GhostComponent>(pair.Player!.AttachedEntity), Is.True, "The sale should end the AI's round.");
                Assert.That(em.EntityExists(card), Is.False, "The deed outlived the ship it was for.");
                Assert.That(sales.TrySell(ai, helm, out _), Is.False, "The ship was sold twice.");
                Assert.That(AiBalanceOf(pair), Is.EqualTo(after), "The ship was paid for twice.");
            });

            // A sold hull is taken apart over many ticks.
            await PoolManager.WaitUntil(server, () => !em.EntityExists(ship), maxTicks: 3000, tickStep: 10);
            await server.WaitAssertion(() =>
            {
                Assert.That(em.EntityExists(ship) || em.EntityExists(core) || em.EntityExists(ai), Is.False, "Something of the sold ship was left behind.");
                Assert.That(em.Count<WGAiDeedCardComponent>(), Is.Zero);
            });
        });
    }

    /// <summary>
    /// At a station with a used ship salesman and no console, the helm sells to him at the
    /// price a person at his counter gets. He turns the AI away as he would a person: once it has hurt him, or when he is
    /// dead. A new ship dealer buys nothing.
    /// </summary>
    [Test]
    public async Task AiSellsItsShipToTheSalesman()
    {
        await WithAiCrew(async (pair, crew) =>
        {
            var server = pair.Server;
            var em = server.EntMan;
            var loc = server.ResolveDependency<ILocalizationManager>();
            var sales = server.System<WGAiSellUpSystem>();
            var shipyard = server.System<ShipyardSystem>();
            EntityUid ai = default, ship = default, helm = default;
            await server.WaitAssertion(() =>
            {
                (ai, _, ship) = AiOf(pair);
                helm = HelmOf(em, ship);
            });
            var console = await DockAtShipyard(pair, ship);

            await server.WaitAssertion(() =>
            {
                var counter = em.GetComponent<TransformComponent>(console).Coordinates;
                em.DeleteEntity(console);
                em.SpawnAttachedTo("WGTraderShipyard", counter);
                Assert.That(sales.TryGetOffer(ai, helm, out _, out var refusal), Is.False, "A dealer who buys no ships made an offer.");
                Assert.That(refusal, Is.EqualTo(loc.GetString("wg-ship-ai-sell-no-shipyard")));

                var dead = em.SpawnAttachedTo("WGTraderUsedShips", new EntityCoordinates(counter.EntityId, 6.5f, 2.5f));
                em.GetComponent<TraderComponent>(dead).Killable = true;
                server.System<MobStateSystem>().ChangeMobState(dead, MobState.Dead);
                Assert.That(sales.TryGetOffer(ai, helm, out _, out _), Is.False, "A dead salesman made an offer.");
                em.DeleteEntity(dead);

                var salesman = em.SpawnAttachedTo("WGTraderUsedShips", new EntityCoordinates(counter.EntityId, 6.5f, 2.5f));
                var flee = em.EnsureComponent<TraderFleeComponent>(salesman);
                flee.Attackers.Add(ai);
                Assert.That(sales.TryGetOffer(ai, helm, out _, out refusal), Is.False, "The salesman deals with an AI that hurt him.");
                Assert.That(refusal, Is.EqualTo(loc.GetString("trader-wont-trade")));
                flee.Attackers.Clear();

                // What he quotes over the counter.
                Assert.That(shipyard.TryHostConsole(salesman, em.GetComponent<TraderUsedShipsComponent>(salesman).Console, out _), Is.True);
                var quote = shipyard.GetShipResaleValue(salesman, ship);
                shipyard.ClearHostedConsole(salesman);

                Assert.That(sales.TryGetOffer(ai, helm, out var offer, out refusal), Is.True, refusal);
                Assert.That(offer!.Shipyard, Is.EqualTo(salesman));
                Assert.That(offer.Price, Is.EqualTo(quote).And.GreaterThan(0), "The AI is offered another price than a person.");

                var before = AiBalanceOf(pair);
                Assert.That(sales.TrySell(ai, helm, out refusal), Is.True, refusal);
                Assert.That(AiBalanceOf(pair), Is.GreaterThan(before), "The AI wasn't paid.");
                Assert.That(em.HasComponent<GhostComponent>(pair.Player!.AttachedEntity), Is.True, "The sale should end the AI's round.");
            });
        });
    }

    /// <summary>
    /// The helm offers nothing where every shipyard would refuse something aboard, for a company's hangar ship or while the
    /// bank takes no deposits, and says why. A window opened before the ship docked finds the offer by itself.
    /// </summary>
    [Test]
    public async Task HelmOffersNoSaleAShipyardWouldRefuse()
    {
        await WithAiCrew(async (pair, crew) =>
        {
            var server = pair.Server;
            var em = server.EntMan;
            var loc = server.ResolveDependency<ILocalizationManager>();
            var sales = server.System<WGAiSellUpSystem>();
            EntityUid ai = default, ship = default, helm = default;
            WGAiSellUpEui window = null!;
            Button SellButton() => pair.Client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Children.OfType<WGAiSellUpWindow>().Single()
                .Contents.Children.Single().Children.OfType<WGWarnButton>().Single();

            await server.WaitAssertion(() =>
            {
                (ai, _, ship) = AiOf(pair);
                helm = HelmOf(em, ship);
                window = new WGAiSellUpEui(ai, helm, sales);
                server.ResolveDependency<EuiManager>().OpenEui(window, pair.Player!);
            });
            await pair.RunTicksSync(10);
            await pair.Client.WaitAssertion(() => Assert.That(SellButton().Disabled, Is.True, "Precondition: out in space there is no offer."));
            await DockAtShipyard(pair, ship);
            // An answer stands for two seconds.
            await pair.RunTicksSync(150);
            await pair.Client.WaitAssertion(() => Assert.That(SellButton().Disabled, Is.False, "The open window never asked again."));

            await server.WaitAssertion(() =>
            {
                window.Close();
                var cargo = em.SpawnAttachedTo("Crowbar", em.GetComponent<TransformComponent>(helm).Coordinates);
                var condition = em.EnsureComponent<ShipyardSellConditionComponent>(cargo);
                condition.BlockSale = true;
                condition.Reason = "shipyard-console-dangerous-materials";
                Assert.That(sales.TryGetOffer(ai, helm, out _, out var refusal), Is.False, "A shipyard that would refuse the cargo made an offer.");
                Assert.That(refusal, Is.EqualTo(loc.GetString("shipyard-console-dangerous-materials")));

                condition.AllowedShipyardTypes.Add(ShipyardConsoleUiKey.Shipyard);
                Assert.That(sales.TryGetOffer(ai, helm, out _, out refusal), Is.True, refusal);

                em.EnsureComponent<WGCompanyHangarShipComponent>(ship);
                Assert.That(sales.TryGetOffer(ai, helm, out _, out refusal), Is.False, "A company's hangar ship got an offer.");
                Assert.That(refusal, Is.EqualTo(loc.GetString("wg-ship-ai-sell-company")));
                em.RemoveComponent<WGCompanyHangarShipComponent>(ship);

                server.CfgMan.SetCVar(MonoCVars.DepositEnabled, false);
                try
                {
                    var before = AiBalanceOf(pair);
                    var unpaid = loc.GetString("wg-ship-ai-sell-no-deposits");
                    Assert.That(sales.TrySell(ai, helm, out refusal), Is.False, "The helm sold a ship nobody would be paid for.");
                    Assert.That(refusal, Is.EqualTo(unpaid));
                    Assert.That(sales.TryShiftEndSell(ai, ai, out refusal), Is.False, "The panel sold a ship nobody would be paid for.");
                    Assert.That(refusal, Is.EqualTo(unpaid));
                    Assert.That(AiBalanceOf(pair), Is.EqualTo(before));
                    Assert.That(server.System<WGShipAccessSystem>().IsOwner(ai, ship), Is.True, "The AI should keep its ship.");
                }
                finally
                {
                    server.CfgMan.SetCVar(MonoCVars.DepositEnabled, true);
                }

                em.RemoveComponent<BankAccountComponent>(ai);
                var unknown = loc.GetString("wg-ship-ai-sell-no-account");
                Assert.That(sales.TrySell(ai, helm, out refusal), Is.False, "The helm sold the ship of an AI without an account.");
                Assert.That(refusal, Is.EqualTo(unknown));
                Assert.That(sales.TryShiftEndSell(ai, ai, out refusal), Is.False, "The panel sold the ship of an AI without an account.");
                Assert.That(refusal, Is.EqualTo(unknown));
                Assert.That(server.System<WGShipAccessSystem>().IsOwner(ai, ship), Is.True, "The AI should keep its ship.");
            });
        });
    }

    /// <summary>
    /// At the end of the shift the AI sells its ship from the panel, undocked and with its crew aboard: the crew is moved to
    /// the station, the AI is paid once and its round ends. Neither the helm nor another copy of the deed sells it again.
    /// </summary>
    /// <param name="dealer">Whether the main station's shipyard is a dealer, as at Caelestinus Central.</param>
    [TestCase(false)]
    [TestCase(true)]
    public async Task AiSellsItsShipAtTheShiftEnd(bool dealer)
    {
        await WithAiCrew(async (pair, crew) =>
        {
            var server = pair.Server;
            var em = server.EntMan;
            var loc = server.ResolveDependency<ILocalizationManager>();
            var shipyard = server.System<ShipyardSystem>();
            var sales = server.System<WGAiSellUpSystem>();
            var (deck, console) = await BuildShipyard(pair);

            await server.WaitAssertion(() =>
            {
                MakeMainStation(em, deck);
                if (dealer)
                {
                    em.DeleteEntity(console);
                    em.SpawnAttachedTo("WGTraderShipyard", new EntityCoordinates(deck, 2.5f, 2.5f));
                }

                var (ai, core, ship) = AiOf(pair);
                var helm = HelmOf(em, ship);
                Assert.That(server.System<WGAiDeedSystem>().TryGetStored(core, out var card), Is.True);
                var station = em.GetComponent<TransformComponent>(shipyard.FindShiftEndShipyard()!.Value).GridUid;

                var mate = em.SpawnAttachedTo("MobHuman", em.GetComponent<TransformComponent>(helm).Coordinates);
                var minds = server.System<SharedMindSystem>();
                minds.TransferTo(minds.CreateMind(null, "Mate").Owner, mate);

                // Someone with a deed of their own to the same ship.
                var holder = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(deck, 4.5f, 4.5f));
                var copy = em.SpawnAttachedTo("PassengerIDCard", new EntityCoordinates(deck, 4.5f, 4.5f));
                Assert.That(shipyard.GrantDeed(ship, copy, "Holder"), Is.True);
                Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(holder, copy, checkActionBlocker: false), Is.True);

                var panel = server.System<WGShiftEndSystem>().BuildState(pair.Player!);
                Assert.That(panel.ShipOnly, Is.True, "An AI should only sell its ship from the panel.");
                Assert.That(panel.ShipName, Is.Not.Null);
                Assert.That(panel.ShipQuote, Is.GreaterThan(0));
                Assert.That(panel.Bank, Is.Null);

                var before = AiBalanceOf(pair);
                Assert.That(shipyard.TryShiftEndSell(ai, out var refusal), Is.True, refusal);
                var after = AiBalanceOf(pair);
                Assert.That(after, Is.GreaterThan(before), "The AI wasn't paid.");
                Assert.That(em.HasComponent<GhostComponent>(pair.Player!.AttachedEntity), Is.True, "The sale should end the AI's round.");
                Assert.That(em.GetComponent<TransformComponent>(mate).GridUid, Is.EqualTo(station), "The crew wasn't moved to the station.");
                Assert.That(em.EntityExists(card), Is.False, "The deed outlived the ship it was for.");

                // The hull is still there for some ticks.
                Assert.That(em.EntityExists(ship), Is.True, "Precondition: the hull waits to be taken apart.");
                Assert.That(sales.TrySell(ai, helm, out _), Is.False, "The helm sold a ship the panel had sold.");
                Assert.That(shipyard.TryShiftEndSell(holder, out refusal), Is.False, "A second deed sold the ship again.");
                Assert.That(refusal, Is.EqualTo(loc.GetString("shipyard-console-no-deed")));
                Assert.That(AiBalanceOf(pair), Is.EqualTo(after), "The ship was paid for twice.");
            });
        });
    }

    /// <summary>
    /// An AI out in its cyborg when someone else with a deed sells its ship stays in it as a plain cyborg, with its own radio
    /// and no way back. A shift-end sale moves the cyborg off the ship first; a console sells only once it has left.
    /// </summary>
    [TestCase(true)]
    [TestCase(false)]
    public async Task AiInItsCyborgOutlivesTheSaleOfItsShip(bool shiftEnd)
    {
        await WithAiCrew(async (pair, crew) =>
        {
            var server = pair.Server;
            var em = server.EntMan;
            var shipyard = server.System<ShipyardSystem>();
            var minds = server.System<SharedMindSystem>();
            EntityUid ai = default, core = default, ship = default, cyborg = default, mind = default;
            EntityUid? station = null;
            HashSet<string> transmit = new(), receive = new();
            await server.WaitAssertion(() => { (ai, core, ship) = AiOf(pair); });

            EntityUid deck, console;
            if (shiftEnd)
                (deck, console) = await BuildShipyard(pair);
            else
            {
                console = await DockAtShipyard(pair, ship);
                deck = em.GetComponent<TransformComponent>(console).GridUid!.Value;
            }

            HashSet<string> Transmits() => em.GetComponent<IntrinsicRadioTransmitterComponent>(cyborg).Channels.Select(channel => channel.Id).ToHashSet();
            HashSet<string> Receives() => em.GetComponent<ActiveRadioComponent>(cyborg).Channels.Select(channel => channel.Id).ToHashSet();

            void AssertPlainCyborg()
            {
                Assert.That(pair.Player!.AttachedEntity, Is.EqualTo(cyborg), "The player isn't in the cyborg any more.");
                Assert.That(minds.TryGetMind(cyborg, out var held, out _) && held == mind, Is.True, "The player's mind left the cyborg.");
                Assert.That(em.EntityExists(ai), Is.False, "The brain nobody can play again is still there.");

                var remote = em.GetComponent<AiRemoteControllerComponent>(cyborg);
                Assert.That(remote.AiHolder, Is.Null, "The cyborg is still held by the sold AI.");
                Assert.That(remote.LinkedMind, Is.Null);
                Assert.That(remote.BackToAiActionEntity, Is.Null, "The cyborg kept its way back to the core.");
                Assert.That(em.HasComponent<WGAiRemoteLinkComponent>(cyborg), Is.False, "The cyborg is still linked to the sold AI.");
                Assert.That(Transmits(), Is.EquivalentTo(transmit), "The cyborg doesn't talk on its own channels.");
                Assert.That(Receives(), Is.EquivalentTo(receive), "The cyborg doesn't hear its own channels.");
                Assert.That(em.GetComponent<TransformComponent>(cyborg).GridUid, Is.EqualTo(station), "The cyborg isn't on the station.");
            }

            await server.WaitAssertion(() =>
            {
                cyborg = CyborgOf(em, ship);
                transmit = Transmits();
                receive = Receives();
                Assert.That(transmit, Is.Not.Empty, "Precondition: the cyborg has a radio of its own.");
                SendToCyborg(pair, ai, ship);
                Assert.That(minds.TryGetMind(cyborg, out mind, out _), Is.True);

                var holder = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(deck, 4.5f, 4.5f));
                em.EnsureComponent<BankAccountComponent>(holder);
                var copy = em.SpawnAttachedTo("PassengerIDCard", new EntityCoordinates(deck, 4.5f, 4.5f));
                Assert.That(shipyard.GrantDeed(ship, copy, "Holder"), Is.True);

                string? refusal;
                if (shiftEnd)
                {
                    MakeMainStation(em, deck);
                    station = em.GetComponent<TransformComponent>(shipyard.FindShiftEndShipyard()!.Value).GridUid;
                    Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(holder, copy, checkActionBlocker: false), Is.True);
                    Assert.That(shipyard.TryShiftEndSell(holder, out refusal), Is.True, refusal);
                }
                else
                {
                    station = deck;
                    Assert.That(server.System<ItemSlotsSystem>().TryInsert(console, ShipyardConsoleComponent.TargetIdCardSlotId, copy, null), Is.True);
                    Assert.That(shipyard.TryHostedSell(console, holder, ShipyardConsoleUiKey.Shipyard, copy, out _), Is.False,
                        "A console sold the ship with the AI's cyborg aboard.");
                    server.System<SharedTransformSystem>().SetCoordinates(cyborg, new EntityCoordinates(deck, 8.5f, 8.5f));
                    Assert.That(shipyard.TryHostedSell(console, holder, ShipyardConsoleUiKey.Shipyard, copy, out refusal), Is.True, refusal);
                }

                AssertPlainCyborg();
            });

            // The core goes with the hull, which is taken apart over many ticks.
            await PoolManager.WaitUntil(server, () => !em.EntityExists(ship), maxTicks: 3000, tickStep: 10);
            await server.WaitAssertion(() =>
            {
                Assert.That(em.EntityExists(ship) || em.EntityExists(core), Is.False, "Precondition: the core is gone.");
                AssertPlainCyborg();
                em.EventBus.RaiseLocalEvent(cyborg, new ReturnMindIntoAiEvent());
                AssertPlainCyborg();
            });
        });
    }

    /// <summary>Another player's AI in the core owns and runs the ship by its card, but only the buyer's AI can sell it.</summary>
    [Test]
    public async Task OnlyTheBuyersAiSellsTheShip()
    {
        await WithAiCrew(async (pair, crew) =>
        {
            var server = pair.Server;
            var em = server.EntMan;
            var minds = server.System<SharedMindSystem>();
            var sales = server.System<WGAiSellUpSystem>();
            var buyer = pair.Player!.Name;
            EntityUid ai = default, ship = default, helm = default;
            await server.WaitAssertion(() =>
            {
                (ai, _, ship) = AiOf(pair);
                helm = HelmOf(em, ship);
            });
            await DockAtShipyard(pair, ship);
            await server.WaitAssertion(() =>
            {
                Assert.That(sales.TryGetOffer(ai, helm, out _, out var refusal), Is.True, refusal);
                minds.WipeMind(pair.Player!.ContentData()?.Mind);
            });
            await pair.RunTicksSync(5);

            await Reconnect(pair, "WGOtherAi");
            try
            {
                await server.WaitAssertion(() =>
                {
                    minds.TransferTo(minds.CreateMind(pair.Player!.UserId).Owner, ai);
                    Assert.That(pair.Player!.AttachedEntity, Is.EqualTo(ai), "Precondition: the other player is in the core.");
                    Assert.That(server.System<WGShipAccessSystem>().IsOwner(ai, ship), Is.True, "Whoever sits in the core has its card.");
                    Assert.That(sales.TrySell(ai, helm, out var refusal), Is.False, "Another player's AI sold the ship.");
                    Assert.That(refusal, Is.EqualTo(server.ResolveDependency<ILocalizationManager>().GetString("wg-ship-ai-sell-not-buyer")));
                    Assert.That(em.EntityExists(ship), Is.True);
                });
            }
            finally
            {
                await server.WaitPost(() => minds.WipeMind(pair.Player?.ContentData()?.Mind));
                await pair.RunTicksSync(5);
                await Reconnect(pair, buyer);
            }
        });
    }

    /// <summary>Has the shift-end sale take a test station for the main one, which hosts the sector's services.</summary>
    private static void MakeMainStation(IEntityManager em, EntityUid deck)
    {
        var station = em.System<StationSystem>().GetOwningStation(deck)!.Value;
        var host = em.EnsureComponent<StationSectorServiceHostComponent>(station);
#pragma warning disable RA0002
        if (!host.SectorUid.Valid)
            host.SectorUid = em.Spawn();
#pragma warning restore RA0002
    }

    /// <summary>Docks the ship to a small test station with a shipyard console.</summary>
    private static async Task<EntityUid> DockAtShipyard(TestPair pair, EntityUid ship)
    {
        var (deck, console) = await BuildShipyard(pair);
        var server = pair.Server;
        await server.WaitAssertion(() =>
            Assert.That(server.System<ShuttleSystem>().TryFTLDock(ship, server.EntMan.GetComponent<ShuttleComponent>(ship), deck), Is.True,
                "The ship couldn't dock at the test station."));
        return console;
    }

    /// <summary>Builds a small station with a powered shipyard console in open space.</summary>
    private static async Task<(EntityUid Deck, EntityUid Console)> BuildShipyard(TestPair pair)
    {
        var server = pair.Server;
        var em = server.EntMan;
        var power = server.System<SharedPowerReceiverSystem>();
        EntityUid console = default, grid = default;
        await server.WaitAssertion(() =>
        {
            var maps = server.System<SharedMapSystem>();
            var plating = server.ResolveDependency<ITileDefinitionManager>()["Plating"];
            var deck = maps.CreateGridEntity(server.System<GameTicker>().DefaultMap);
            grid = deck.Owner;
            var tiles = new List<(Vector2i, Tile)>();
            for (var x = 0; x < 12; x++)
            for (var y = 0; y < 12; y++)
                tiles.Add((new Vector2i(x, y), new Tile(plating.TileId)));
            maps.SetTiles(deck.Owner, deck.Comp, tiles);
            server.System<SharedTransformSystem>().SetWorldPosition(deck.Owner, new Vector2(12000f, 12000f));

            var station = em.Spawn(null, MapCoordinates.Nullspace);
            em.EnsureComponent<StationDataComponent>(station);
            server.System<StationSystem>().AddGridToStation(station, deck.Owner);
            CargoDeck.AddPort(em, deck.Owner, new Vector2(5.5f, 11.5f), 180f);
            console = em.SpawnAttachedTo("ComputerShipyard", new EntityCoordinates(deck.Owner, 2.5f, 2.5f));
            power.SetNeedsPower(console, false);
        });

        // Power is worked out every half second.
        await PoolManager.WaitUntil(server, () => power.IsPowered(console), maxTicks: 300);
        return (grid, console);
    }
}
