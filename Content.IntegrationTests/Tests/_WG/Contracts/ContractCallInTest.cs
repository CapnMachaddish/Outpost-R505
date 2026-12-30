#nullable enable
using System;
using System.Linq;
using System.Numerics;
using Content.Server._WG.Contracts;
using Content.Server._WG.ShipCommand;
using Content.Server._WG.TradeGoods.Systems;
using Content.Server.VendingMachines;
using Content.Shared._WG.Contracts;
using Content.Shared._WG.ShipCommand;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mind;
using Content.Shared.Stacks;
using Content.Shared.Store;
using Content.Shared.VendingMachines;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Spawners;

namespace Content.IntegrationTests.Tests._WG.Contracts;

/// <summary>Call-ins, shop chits, the short-handed contractor, rank-locked stock, the hidden markets and per-customer vending prices.</summary>
[TestFixture]
[TestOf(typeof(WGContractSystem))]
public sealed class ContractCallInTest
{
    private const string Run = "WGTestCallInRun";
    private const string Contractor = "WGContractorSevastopol";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: wgContract
  id: {Run}
  contractor: {Contractor}
  category: Delivery
  tier: 1
  title: wg-contract-cael-errand-spares
  briefing: wg-contract-cael-errand-spares-brief
  reward: 1000, 1000
  minutes: 40
  weight: 0
  objective: !type:WGContractCourier
    package: WGContractParcel
    from: Board
    to: Contractor

- type: wgContractCallIn
  id: WGTestCallInGive
  contractor: {Contractor}
  name: wg-contract-callin-chit
  description: wg-contract-callin-chit-desc
  standing: 100
  from: 250
  perShift: 2
  effect: !type:WGContractCallInGive
    items:
    - id: WGContractChitSevastopol
    - id: AnomalyScanner
      loanMinutes: 1

- type: wgContractCallIn
  id: WGTestCallInRaise
  contractor: {Contractor}
  name: wg-contract-callin-danger-money
  description: wg-contract-callin-danger-money-desc
  favours: 1
  effect: !type:WGContractCallInRaise {{}}

- type: wgContractCallIn
  id: WGTestCallInPod
  contractor: {Contractor}
  name: wg-contract-callin-pod
  description: wg-contract-callin-pod-desc
  favours: 1
  effect: !type:WGContractCallInDropPod
    items:
    - id: BoxMRE

- type: wgContractCallIn
  id: WGTestCallInLook
  contractor: {Contractor}
  name: wg-contract-callin-hidden-market
  description: wg-contract-callin-hidden-market-desc
  effect: !type:WGContractCallInHiddenMarket {{}}

- type: wgContractCallIn
  id: WGTestCallInExchange
  contractor: {Contractor}
  name: wg-contract-callin-exchange-tsf
  description: wg-contract-callin-exchange-tsf-desc
  perShift: 5
  effect: !type:WGContractCallInExchange
    from: [ Doubloon ]
    to: FederationMilitaryCredit1

- type: wgContractCallIn
  id: WGTestCallInLoyalty
  contractor: {Contractor}
  name: wg-contract-callin-loyalty-card
  description: wg-contract-callin-loyalty-card-desc
  effect: !type:WGContractCallInGive
    items:
    - id: WGContractLoyaltyCard
      name: wg-contract-callin-item-loyalty-card
      bind: true

- type: wgContractCallIn
  id: WGTestCallInBuy
  contractor: {Contractor}
  name: wg-contract-callin-medkit-buy
  description: wg-contract-callin-medkit-buy-desc
  thalers: 1000
  effect: !type:WGContractCallInGive
    items:
    - id: MedkitFilled

- type: wgContractCallIn
  id: WGTestCallInEscort
  contractor: {Contractor}
  name: wg-contract-callin-escort
  description: wg-contract-callin-escort-desc
  effect: !type:WGContractCallInEscort
    encounter: WGFavourEscortTsf

- type: wgContractCallIn
  id: WGTestCallInWarrants
  contractor: {Contractor}
  name: wg-contract-callin-warrants
  description: wg-contract-callin-warrants-desc
  effect: !type:WGContractCallInWarrants {{}}

- type: wgContractCallIn
  id: WGTestCallInLicence
  contractor: {Contractor}
  name: wg-contract-callin-licence
  description: wg-contract-callin-licence-desc
  effect: !type:WGContractCallInImportLicence {{}}

- type: wgContract
  id: WGTestCallInPests
  contractor: {Contractor}
  category: Errand
  tier: 1
  title: wg-contract-cael-pests
  briefing: wg-contract-cael-pests-brief
  reward: 1000, 1000
  minutes: 20
  weight: 0
  objective: !type:WGContractPests
    mobs: [ MobMouse ]
    count: 3, 3
    minDistance: 1

- type: wgContractCallIn
  id: WGTestCallInPay
  contractor: {Contractor}
  name: wg-contract-callin-advance
  description: wg-contract-callin-advance-desc
  standing: 100
  effect: !type:WGContractCallInPay
    amount: 5000

- type: wgContractCallIn
  id: WGTestCallInLoaner
  contractor: {Contractor}
  name: wg-contract-callin-loaner
  description: wg-contract-callin-loaner-desc
  effect: !type:WGContractCallInLoaner
    vessel: Guppy
    minutes: 90
";

    /// <summary>Report 3121: the loaner arrived as "grid (on loan)", and its borrower took another ship for it.</summary>
    [Test]
    public async Task ALoanerIsNamedForItsHull()
    {
        // Dirty: the test builds a station the next test should not inherit.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var contracts = entMan.System<WGContractSystem>();

        EntityUid mob = default;
        await server.WaitAssertion(() =>
        {
            var central = ContractFlowTest.Station(server, map, Vector2.Zero, "Frontier");
            mob = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(ContractFlowTest.Largest(server, central), 2.5f, 2.5f));
            var minds = entMan.System<SharedMindSystem>();
            minds.TransferTo(minds.CreateMind(pair.Player!.UserId, "Test Borrower").Owner, mob);
            _ = contracts.LoadStanding(contracts.HolderOf(mob)!.Value);
        });
        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            Assert.That(contracts.TryCallIn(mob, "WGTestCallInLoaner"), Is.Null);
            var loaners = entMan.EntityQueryEnumerator<WGContractLoanerComponent, MetaDataComponent>();
            Assert.That(loaners.MoveNext(out var loaner, out _, out var meta), Is.True, "Precondition: a loaner arrived.");
            Assert.That(meta!.EntityName, Does.Contain("Guppy"), "The loaner doesn't say which ship it is.");
            entMan.DeleteEntity(loaner);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CallInsCostAndDeliver()
    {
        // Dirty: the test builds stations the next test should not inherit.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var contracts = entMan.System<WGContractSystem>();
        var hands = entMan.System<SharedHandsSystem>();

        EntityUid board = default, mob = default;
        WGContractHolder holder = default;
        await server.WaitAssertion(() =>
        {
            var central = ContractFlowTest.Station(server, map, Vector2.Zero, "Frontier");
            ContractFlowTest.Station(server, map, new Vector2(4000f, 0f), "Sevastopol");
            board = entMan.SpawnAttachedTo("WGContractBoard", new EntityCoordinates(ContractFlowTest.Largest(server, central), 4.5f, 4.5f));
            mob = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(ContractFlowTest.Largest(server, central), 2.5f, 2.5f));
            var minds = entMan.System<SharedMindSystem>();
            var mind = minds.CreateMind(pair.Player!.UserId, "Test Caller");
            minds.TransferTo(mind.Owner, mob);
            holder = contracts.HolderOf(mob)!.Value;
            _ = contracts.LoadStanding(holder);
        });
        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            Assert.That(contracts.TryCallIn(mob, "WGTestCallInGive"), Does.Contain("Junior Contractor"), "A call-in opened before its rank.");

            // 600 reaches Junior, which also leaves a favour owed.
            contracts.GrantStanding(holder, Contractor, 600);
            Assert.That(contracts.Favours(holder, Contractor), Is.EqualTo(1));
            Assert.That(contracts.TryCallIn(mob, "WGTestCallInGive"), Is.Null);
            Assert.That(contracts.Standing(holder, Contractor), Is.EqualTo(500), "The call-in did not cost its standing.");
            var held = hands.EnumerateHeld(mob).ToList();
            Assert.That(held.Any(e => entMan.HasComponent<WGContractChitComponent>(e)), Is.True, "The chit was not handed over.");
            var loan = held.Single(e => entMan.GetComponent<MetaDataComponent>(e).EntityPrototype?.ID == "AnomalyScanner");
            Assert.That(entMan.HasComponent<WGContractLoanComponent>(loan) && entMan.HasComponent<TimedDespawnComponent>(loan), Is.True, "A loan was given to keep.");
            Assert.That(entMan.System<Content.Server.Cargo.Systems.PricingSystem>().GetPrice(loan), Is.Zero, "A favour's gear resold for something.");

            var card = contracts.State(mob).CallIns.Single(c => c.Id == "WGTestCallInGive");
            Assert.That(card.Used, Is.EqualTo(1));
            Assert.That(card.Locked, Is.Null);
            Assert.That(contracts.TryCallIn(mob, "WGTestCallInGive"), Is.Null);
            Assert.That(contracts.TryCallIn(mob, "WGTestCallInGive"), Does.Contain("Already used"), "A call-in was asked for past its limit.");

            // Standing is never spent below neutral, and nothing is paid for a call-in that fails.
            Assert.That(contracts.Standing(holder, Contractor), Is.EqualTo(400));
            Assert.That(contracts.TryCallIn(mob, "WGTestCallInPay"), Does.Contain("no account"));
            Assert.That(contracts.Standing(holder, Contractor), Is.EqualTo(400), "A failed advance still cost standing.");
            Assert.That(contracts.TryCallIn(mob, "WGTestCallInPod"), Does.Contain("only land on a world"));
            Assert.That(contracts.Favours(holder, Contractor), Is.EqualTo(1), "A supply drop that couldn't land still cost a favour.");

            // Danger money needs a live job of theirs and raises it once.
            Assert.That(contracts.TryCallIn(mob, "WGTestCallInRaise"), Does.Contain("no live contract"));
            var run = contracts.PostOffer(Run)!;
            Assert.That(contracts.ForceAccept(mob, run.Id, board), Is.True);
            Assert.That(contracts.TryCallIn(mob, "WGTestCallInRaise"), Is.Null);
            Assert.That(run.PayFactor, Is.EqualTo(1f + new WGContractCallInRaise().Share).Within(0.001f));
            Assert.That(contracts.Favours(holder, Contractor), Is.Zero);

            // Members-only contractors' call-ins are not shown to outsiders, and are refused them.
            Assert.That(contracts.State(mob).CallIns.Any(c => c.Contractor == "WGContractorTSFRequisitions"), Is.False);
            Assert.That(contracts.TryCallIn(mob, "WGCallInTsfScrip"), Does.Contain("own people"));

            // Scrip stock waits for its rank.
            var condition = new WGContractRankCondition { Contractor = Contractor, From = 1750 };
            var args = new ListingConditionArgs(mob, null, null!, entMan);
            Assert.That(condition.Condition(args), Is.False, "Stock was open below its rank.");
            contracts.GrantStanding(holder, Contractor, 2000);
            Assert.That(condition.Condition(args), Is.True, "Stock stayed shut at its rank.");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ChitsAndShortHands()
    {
        // Dirty: the test builds stations the next test should not inherit.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var contracts = entMan.System<WGContractSystem>();
        var services = entMan.System<WGShipServiceSystem>();
        var hands = entMan.System<SharedHandsSystem>();
        var xforms = entMan.System<SharedTransformSystem>();

        EntityUid sevastopol = default, board = default, vendor = default, mob = default, chit = default;
        WGContractHolder holder = default;
        WGContract run = default!;
        await server.WaitAssertion(() =>
        {
            var central = ContractFlowTest.Station(server, map, Vector2.Zero, "Frontier");
            sevastopol = ContractFlowTest.Station(server, map, new Vector2(4000f, 0f), "Sevastopol");
            board = entMan.SpawnAttachedTo("WGContractBoard", new EntityCoordinates(ContractFlowTest.Largest(server, central), 4.5f, 4.5f));
            // Not a second board: offers are posted from whichever station's board is found first.
            vendor = entMan.SpawnAttachedTo("VendingMachineCuddlyCritterVend", new EntityCoordinates(ContractFlowTest.Largest(server, sevastopol), 4.5f, 4.5f));
            mob = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(ContractFlowTest.Largest(server, sevastopol), 2.5f, 2.5f));
            var minds = entMan.System<SharedMindSystem>();
            var mind = minds.CreateMind(pair.Player!.UserId, "Test Shopper");
            minds.TransferTo(mind.Owner, mob);
            holder = contracts.HolderOf(mob)!.Value;
            // No random sale day or short-handed station here to move the prices tested.
            contracts.SetSaleDay("WGContractorAnomalousLab");
            contracts.SetShortHanded("WGContractorAnomalousLab");

            // A chit in hand takes a fifth off, up to its cap, and is spent once paid.
            chit = entMan.SpawnAttachedTo("WGContractChitSevastopol", entMan.GetComponent<TransformComponent>(mob).Coordinates);
            Assert.That(hands.TryPickupAnyHand(mob, chit), Is.True);
            Assert.That(services.Quote(vendor, mob, WGShipServiceKind.Vending, 1000, out var rule), Is.EqualTo(800), "A chit took nothing off.");
            Assert.That(rule, Is.EqualTo("Shop chit"));
            Assert.That(services.Quote(vendor, mob, WGShipServiceKind.Vending, 80000), Is.EqualTo(72500), "A chit took more than its cap.");
            Assert.That(services.Quote(vendor, mob, WGShipServiceKind.Drydock, 1000), Is.EqualTo(1000), "A chit worked on a service its station doesn't price.");
            services.Record(vendor, mob, WGShipServiceKind.Vending, "test", 1000, 800, rule);
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(chit), Is.True, "A chit was not spent.");
            Assert.That(services.Quote(vendor, mob, WGShipServiceKind.Vending, 1000), Is.EqualTo(1000));

            // The contractor short of hands thanks only those who finish a job for it.
            contracts.SetShortHanded(Contractor);
            Assert.That(contracts.State(mob).ShortHanded, Is.Not.Null);
            run = contracts.PostOffer(Run)!;
            Assert.That(contracts.State(mob).Offers.Single(o => o.Id == run.Id).ShortHanded, Is.True);
            Assert.That(contracts.ForceAccept(mob, run.Id, board), Is.True);
            foreach (var parcel in run.Items)
            {
                entMan.System<SharedContainerSystem>().TryRemoveFromContainer(parcel);
                xforms.SetCoordinates(parcel, new EntityCoordinates(ContractFlowTest.Largest(server, sevastopol), 1.5f, 1.5f));
            }
        });
        await pair.RunTicksSync(90);

        await server.WaitAssertion(() =>
        {
            Assert.That(run.Status, Is.EqualTo(WGContractStatus.Completed));
            Assert.That(services.Quote(vendor, mob, WGShipServiceKind.Vending, 1000, out var rule),
                Is.EqualTo(1000 - (int) Math.Round(1000 * server.ProtoMan.Index<WGContractStandingPrototype>("WGContractStanding").ShortHandedDiscount)),
                "Working for the contractor short of hands earned nothing.");
            Assert.That(rule, Does.Contain("Thanks from"));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HiddenMarketsAndVendorPrices()
    {
        // Dirty: the test builds a station the next test should not inherit.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var contracts = entMan.System<WGContractSystem>();
        var marketApp = entMan.System<WGMarketCartridgeSystem>();
        var terms = entMan.System<WGVendorTermsSystem>();
        var vending = entMan.System<VendingMachineSystem>();

        await server.WaitAssertion(() =>
        {
            var sevastopol = ContractFlowTest.Station(server, map, new Vector2(4000f, 0f), "Sevastopol");
            var grid = ContractFlowTest.Largest(server, sevastopol);
            var vendor = entMan.SpawnAttachedTo("VendingMachineCuddlyCritterVend", new EntityCoordinates(grid, 4.5f, 4.5f));
            var mob = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, 2.5f, 2.5f));
            var minds = entMan.System<SharedMindSystem>();
            var mind = minds.CreateMind(pair.Player!.UserId, "Test Fence");
            minds.TransferTo(mind.Owner, mob);
            var holder = contracts.HolderOf(mob)!.Value;
            // No random sale day or short-handed station here to move the prices tested.
            contracts.SetSaleDay("WGContractorAnomalousLab");
            contracts.SetShortHanded("WGContractorAnomalousLab");

            // A favour opens the hidden markets to someone outside the underground companies, once.
            Assert.That(marketApp.SeesUnderground(mob), Is.False);
            Assert.That(contracts.TryCallIn(mob, "WGTestCallInLook"), Is.Null);
            Assert.That(marketApp.SeesUnderground(mob), Is.True, "The favour did not open the hidden markets.");
            Assert.That(contracts.State(mob).CallIns.Single(c => c.Id == "WGTestCallInLook").Locked, Does.Contain("already see"));

            // The menu is told nothing for a newcomer, a Contractor's rate on every item, and a refusal for the hostile.
            var machine = entMan.GetComponent<VendingMachineComponent>(vendor);
            var stock = vending.GetAllInventory(vendor, machine);
            Assert.That(stock, Is.Not.Empty);
            var plain = terms.Terms((vendor, machine), mob);
            Assert.That(plain.Prices, Is.Empty, "A newcomer was shown prices other than the list.");
            Assert.That(plain.Notice, Is.Null);

            contracts.GrantStanding(holder, Contractor, 800);
            var rated = terms.Terms((vendor, machine), mob);
            Assert.That(rated.Notice, Does.Contain("Contractor rate"));
            Assert.That(rated.Prices, Is.Not.Empty, "A Contractor's rate was not shown.");
            var rate = 1f - server.ProtoMan.Index<WGContractStandingPrototype>("WGContractStanding").Ranks.Single(r => r.From == 750).Discount;
            foreach (var (id, price) in rated.Prices)
            {
                var list = vending.WgListPrice(vendor, server.ProtoMan.Index<Robust.Shared.Prototypes.EntityPrototype>(id), machine);
                Assert.That(price, Is.EqualTo((int) MathF.Round(list * rate)), $"{id} was shown at the wrong price.");
            }

            contracts.GrantStanding(holder, Contractor, -1400);
            var refused = terms.Terms((vendor, machine), mob);
            Assert.That(refused.Notice, Does.Contain("won't serve you"), "The menu did not say the machine refuses the hostile.");
            Assert.That(refused.Prices, Is.Empty);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CounterNotesCardsAndExtras()
    {
        // Dirty: the test builds stations the next test should not inherit.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var contracts = entMan.System<WGContractSystem>();
        var services = entMan.System<WGShipServiceSystem>();
        var hands = entMan.System<SharedHandsSystem>();

        EntityUid central = default, sevastopol = default, board = default, vendor = default, mob = default, loose = default;
        WGContractHolder holder = default;
        WGContract pests = default!;
        await server.WaitAssertion(() =>
        {
            central = ContractFlowTest.Station(server, map, Vector2.Zero, "Frontier");
            sevastopol = ContractFlowTest.Station(server, map, new Vector2(4000f, 0f), "Sevastopol");
            board = entMan.SpawnAttachedTo("WGContractBoard", new EntityCoordinates(ContractFlowTest.Largest(server, central), 0.5f, 0.5f));
            vendor = entMan.SpawnAttachedTo("WGContractBoard", new EntityCoordinates(ContractFlowTest.Largest(server, sevastopol), 4.5f, 4.5f));
            mob = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(ContractFlowTest.Largest(server, central), 2.5f, 2.5f));
            var minds = entMan.System<SharedMindSystem>();
            var mind = minds.CreateMind(pair.Player!.UserId, "Test Regular Customer");
            minds.TransferTo(mind.Owner, mob);
            holder = contracts.HolderOf(mob)!.Value;
            // No random sale day or short-handed station here to move the prices tested.
            contracts.SetSaleDay("WGContractorAnomalousLab");
            contracts.SetShortHanded("WGContractorAnomalousLab");
            var grid = entMan.System<SharedMapSystem>().CreateGridEntity(map.MapId);
            entMan.System<SharedMapSystem>().SetTile(grid.Owner, grid.Comp, Robust.Shared.Maths.Vector2i.Zero, map.Tile.Tile);
            entMan.System<SharedTransformSystem>().SetLocalPosition(grid.Owner, new Vector2(-4000f, 0f));
            loose = entMan.SpawnAttachedTo("WGContractBoard", new EntityCoordinates(grid.Owner, 0.5f, 0.5f));

            // Scrip changes hands at the exchange: five of one for three of another.
            var chits = entMan.SpawnAttachedTo("Doubloon1", entMan.GetComponent<TransformComponent>(mob).Coordinates);
            entMan.System<Content.Server.Stack.StackSystem>().SetCount(chits, 6);
            Assert.That(hands.TryPickupAnyHand(mob, chits), Is.True);
            Assert.That(contracts.TryCallIn(mob, "WGTestCallInExchange"), Is.Null);
            Assert.That(entMan.GetComponent<StackComponent>(chits).Count, Is.EqualTo(1), "The exchange did not take five.");
            Assert.That(hands.EnumerateHeld(mob).Any(e => entMan.TryGetComponent<StackComponent>(e, out var stack)
                && stack.StackTypeId == "FederationMilitaryCredit" && stack.Count == 3), Is.True, "The exchange did not give three.");
            Assert.That(contracts.TryCallIn(mob, "WGTestCallInExchange"), Does.Contain("Hold at least"), "The exchange took too few.");
            entMan.DeleteEntity(chits);
            foreach (var held in hands.EnumerateHeld(mob).ToList())
                entMan.DeleteEntity(held);

            // A Partner's loyalty card: a tenth off at the station every time, kept, and for its holder alone.
            Assert.That(contracts.TryCallIn(mob, "WGTestCallInLoyalty"), Is.Null);
            var card = hands.EnumerateHeld(mob).Single(e => entMan.HasComponent<WGContractChitComponent>(e));
            Assert.That(entMan.GetComponent<WGContractChitComponent>(card).Holder, Is.EqualTo(holder), "The card was not bound to its holder.");
            Assert.That(entMan.GetComponent<MetaDataComponent>(card).EntityName, Does.Contain("loyalty card"));
            Assert.That(services.Quote(vendor, mob, WGShipServiceKind.Vending, 1000), Is.EqualTo(900), "The card took nothing off.");
            services.Record(vendor, mob, WGShipServiceKind.Vending, "test", 1000, 900, "card");
            var stranger = new WGContractHolder(new Robust.Shared.Network.NetUserId(Guid.NewGuid()), "Someone Else");
            entMan.GetComponent<WGContractChitComponent>(card).Holder = stranger;
            Assert.That(services.Quote(vendor, mob, WGShipServiceKind.Vending, 1000), Is.EqualTo(1000), "A card worked for someone it isn't made out to.");
            entMan.GetComponent<WGContractChitComponent>(card).Holder = holder;

            // On a sale day the card goes on top, which beats the fifth off of a chit held beside it.
            contracts.SetSaleDay(Contractor);
            var saleDiscount = server.ProtoMan.Index<WGContractStandingPrototype>("WGContractStanding").SaleDiscount;
            var spare = entMan.SpawnAttachedTo("WGContractChitSevastopol", entMan.GetComponent<TransformComponent>(mob).Coordinates);
            Assert.That(hands.TryPickupAnyHand(mob, spare), Is.True);
            Assert.That(services.Quote(vendor, mob, WGShipServiceKind.Vending, 1000), Is.EqualTo((int) Math.Round(900 * (1 - saleDiscount))),
                "A chit held beside a loyalty card raised the price.");
            entMan.DeleteEntity(spare);

            // A drydock note covers drydock work anywhere, free up to its cap.
            var note = entMan.SpawnAttachedTo("WGContractNoteDrydock", entMan.GetComponent<TransformComponent>(mob).Coordinates);
            entMan.DeleteEntity(card);
            Assert.That(hands.TryPickupAnyHand(mob, note), Is.True);
            Assert.That(services.Quote(loose, mob, WGShipServiceKind.Drydock, 3000), Is.Zero, "The note did not cover the work.");
            Assert.That(services.Quote(loose, mob, WGShipServiceKind.Drydock, 20000), Is.EqualTo(5000), "The note covered more than its cap.");
            services.Record(loose, mob, WGShipServiceKind.Drydock, "test", 3000, 0, "note");

            // A sale day takes its share off one station's vending machines, for everyone.
            contracts.SetSaleDay(Contractor);
            Assert.That(contracts.State(mob).SaleDay, Is.Not.Null);
            Assert.That(services.Quote(vendor, mob, WGShipServiceKind.Vending, 1000),
                Is.EqualTo(1000 - (int) Math.Round(1000 * server.ProtoMan.Index<WGContractStandingPrototype>("WGContractStanding").SaleDiscount)),
                "The sale day took nothing off.");
            Assert.That(services.Quote(vendor, mob, WGShipServiceKind.Counter, 1000), Is.EqualTo(1000), "The sale day reached the counters.");

            // A hull a contractor lists waits for standing with it. No shipped contractor lists one, so the test adds it.
            var yard = server.ProtoMan.Index<WGContractorPrototype>("WGContractorTSFRequisitions");
            yard.Hulls["WGTestHull"] = 1750;
            try
            {
                Assert.That(contracts.HullLocked(mob, "WGTestHull"), Does.Contain("Experienced"));
                Assert.That(contracts.HullLocked(mob, "SomeOrdinaryHull"), Is.Null);
                contracts.GrantStanding(holder, "WGContractorTSFRequisitions", 1750);
                Assert.That(contracts.HullLocked(mob, "WGTestHull"), Is.Null, "A hull stayed shut at its rank.");
            }
            finally
            {
                yard.Hulls.Remove("WGTestHull");
            }

            // What can't be done costs nothing and says why.
            Assert.That(contracts.TryCallIn(mob, "WGTestCallInBuy"), Does.Contain("account"));
            Assert.That(contracts.TryCallIn(mob, "WGTestCallInEscort"), Does.Contain("open space"));
            Assert.That(contracts.TryCallIn(mob, "WGTestCallInWarrants"), Does.Contain("world"));
            Assert.That(contracts.TryCallIn(mob, "WGTestCallInLicence"), Is.Null);
            Assert.That(entMan.HasComponent<Content.Server._WG.TradeGoods.Components.WGTradeBuyerCapBonusComponent>(mob), Is.True);

            // A recall beacon brings its holder to the contractor's station.
            var beacon = entMan.SpawnAttachedTo("WGContractRecallBeacon", entMan.GetComponent<TransformComponent>(mob).Coordinates);
            Assert.That(hands.TryPickupAnyHand(mob, beacon), Is.True);
            var recall = entMan.GetComponent<WGContractRecallBeaconComponent>(beacon);
            recall.Contractor = Contractor;
            recall.ArmedBy = mob;
            recall.ArmedUntil = server.ResolveDependency<Robust.Shared.Timing.IGameTiming>().CurTime;

            pests = contracts.PostOffer("WGTestCallInPests")!;
            Assert.That(contracts.ForceAccept(mob, pests.Id, board), Is.True, "The vermin found no room.");
            Assert.That(pests.Spawned.Count, Is.EqualTo(3));
            Assert.That(contracts.View(pests).OnFoot || contracts.State(mob).Active.Single(c => c.Id == pests.Id).OnFoot, Is.True);
        });
        // The beacon is read with the live contracts, every two seconds.
        await pair.RunTicksSync(90);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<TransformComponent>(mob).GridUid, Is.EqualTo(ContractFlowTest.Largest(server, sevastopol)),
                "The beacon did not bring its holder to the station.");
            Assert.That(hands.EnumerateHeld(mob).Any(e => entMan.HasComponent<WGContractChitComponent>(e)), Is.False, "A spent note was kept.");
            foreach (var pest in pests.Spawned.ToList())
                entMan.DeleteEntity(pest);
        });
        await pair.RunTicksSync(150);

        await server.WaitAssertion(() =>
        {
            Assert.That(pests.Status, Is.EqualTo(WGContractStatus.Completed), "Killing the vermin did not finish the job.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>An overdue loaner sets everyone aboard down at its station, out of containers, and only the ship is deleted.</summary>
    [Test]
    public async Task OverdueLoanersGoHome()
    {
        // Dirty: the test builds a station the next test should not inherit.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var maps = entMan.System<SharedMapSystem>();
        var timing = server.ResolveDependency<Robust.Shared.Timing.IGameTiming>();

        EntityUid central = default, loaner = default, rider = default, left = default, crate = default;
        await server.WaitPost(() =>
        {
            central = ContractFlowTest.Station(server, map, Vector2.Zero, "Frontier");
            var grid = maps.CreateGridEntity(map.MapId);
            for (var x = 0; x < 3; x++)
            {
                for (var y = 0; y < 3; y++)
                {
                    maps.SetTile(grid.Owner, grid.Comp, new Robust.Shared.Maths.Vector2i(x, y), map.Tile.Tile);
                }
            }

            loaner = grid.Owner;
            entMan.System<SharedTransformSystem>().SetLocalPosition(loaner, new Vector2(300f, 0f));
            var loan = entMan.AddComponent<WGContractLoanerComponent>(loaner);
            loan.Until = timing.CurTime - TimeSpan.FromMinutes(20);
            loan.Station = central;
            loan.Warned = true;

            rider = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(loaner, 1.5f, 1.5f));
            var minds = entMan.System<SharedMindSystem>();
            minds.TransferTo(minds.CreateMind(pair.Player!.UserId, "Loaner Rider").Owner, rider);
            crate = entMan.SpawnAttachedTo("CrateGenericSteel", new EntityCoordinates(loaner, 1.5f, 1.5f));
            Assert.That(entMan.System<Content.Shared.Storage.EntitySystems.SharedEntityStorageSystem>().Insert(rider, crate), Is.True);
            left = entMan.SpawnAttachedTo("MobHuman", new EntityCoordinates(loaner, 0.5f, 0.5f));
        });

        for (var i = 0; i < 60 && !entMan.Deleted(loaner); i++)
        {
            await pair.RunTicksSync(10);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(loaner), Is.True, "The overdue loaner was not taken back.");
            var home = ContractFlowTest.Largest(server, central);
            foreach (var body in new[] { rider, left })
            {
                Assert.That(entMan.Deleted(body), Is.False, "A body was deleted with the loaner.");
                Assert.That(entMan.System<SharedContainerSystem>().IsEntityInContainer(body), Is.False, "A body was left in its crate.");
                Assert.That(entMan.GetComponent<TransformComponent>(body).GridUid, Is.EqualTo(home), "A body was not set down at the station it was lent at.");
            }
        });

        await pair.CleanReturnAsync();
    }
}
