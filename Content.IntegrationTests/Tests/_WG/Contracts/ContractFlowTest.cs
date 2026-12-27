#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._WG.Contracts;
using Content.Server.Anomaly;
using Content.Server._WG.Encounters.Components;
using Content.Server.Station.Systems;
using Content.Shared._WG.Contracts;
using Content.Shared.Maps;
using Content.Shared.Mind;
using Content.Shared.Stacks;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._WG.Contracts;

/// <summary>
/// The contract board end to end, on stations built from the real Caelestinus, Sevastopol, MMC Hokkaido and Stellar
/// Blessing map configs and names: contractors post only where their station is, a courier run is done once its parcels are aboard
/// the destination, a supply crate is taken when closed full on its station and not before, a wreck's find completes a
/// recovery, lost cargo fails a contract, high tiers wait for standing, and pay that cannot reach a bank is owed.
/// </summary>
[TestFixture]
[TestOf(typeof(WGContractSystem))]
public sealed class ContractFlowTest
{
    private const string Board = "WGContractBoard";
    private const string Mob = "MobHuman";

    [Test]
    public async Task ContractsRunFromOfferToPay()
    {
        // Dirty: the test builds stations the next test should not inherit.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var contracts = entMan.System<WGContractSystem>();
        var xforms = entMan.System<SharedTransformSystem>();

        EntityUid central = default, sevastopol = default, hokkaido = default, colony = default, lab = default, board = default, mob = default;
        WGContractHolder holder = default;

        await server.WaitAssertion(() =>
        {
            central = Station(server, map, Vector2.Zero, "Frontier");
            sevastopol = Station(server, map, new Vector2(4000f, 0f), "Sevastopol");
            hokkaido = Station(server, map, new Vector2(0f, 3000f), "Hokkaido");
            colony = Station(server, map, new Vector2(-600f, 0f), "TSFMCIndustry");
            lab = Station(server, map, new Vector2(0f, -4000f), "AnomalousLab");
            board = entMan.SpawnAttachedTo(Board, new EntityCoordinates(Largest(server, central), 4.5f, 4.5f));

            mob = entMan.SpawnAttachedTo(Mob, new EntityCoordinates(Largest(server, central), 2.5f, 2.5f));
            var minds = entMan.System<SharedMindSystem>();
            var mind = minds.CreateMind(pair.Player!.UserId, "Test Contractor");
            minds.TransferTo(mind.Owner, mob);
            holder = contracts.HolderOf(mob)!.Value;

            Assert.That(contracts.StationOf("Sevastopol"), Is.EqualTo(sevastopol));
            Assert.That(contracts.BoardStation(), Is.EqualTo(central));
            var homes = contracts.ContractorHomes();
            Assert.That(homes.ContainsKey("WGContractorMMC") && homes.ContainsKey("WGContractorCaelPort"), Is.True);
            Assert.That(homes.ContainsKey("WGContractorCamelot"), Is.False, "Camelot posted without its station in the round.");
            Assert.That(contracts.PostOffer("WGContractCamelotParcel"), Is.Null);

            // Helios takes work from the PDV board only: open-ended public runs never end there.
            var helios = Station(server, map, new Vector2(-3000f, 3000f), "HeliosFortress");
            Assert.That(contracts.ContractorHomes()["WGContractorPDVQuartermaster"], Is.EqualTo(helios));
            for (var i = 0; i < 40; i++)
            {
                Assert.That(contracts.PostOffer("WGContractCaelParcelRun")!.Destination, Is.Not.EqualTo(helios),
                    "A public board contract was sent to Helios.");
                Assert.That(contracts.PostOffer("WGContractCaelEscortTrader")!.Destination, Is.Not.EqualTo(helios),
                    "A public board escort was sent to Helios.");
            }
        });

        // A PDA accept picks the board: the nearest on the taker's station, else the one at the heart of its station,
        // never just whichever comes first or happens to lie nearest from another station.
        await server.WaitAssertion(() =>
        {
            var offer = contracts.PostOffer("WGContractSevDataInbound")!;
            // The test station's middle is (3, 3); this board is further from it than the main one, but nearer Sevastopol.
            var arm = entMan.SpawnAttachedTo(Board, new EntityCoordinates(Largest(server, central), 5.5f, 0.5f));
            try
            {
                xforms.SetCoordinates(mob, new EntityCoordinates(Largest(server, central), 5.5f, 1.5f));
                Assert.That(contracts.BoardFor(offer.Id, mob), Is.EqualTo(arm), "A PDA on the station did not use its nearest board.");
                xforms.SetCoordinates(mob, new EntityCoordinates(Largest(server, sevastopol), 1.5f, 1.5f));
                Assert.That(contracts.BoardFor(offer.Id, mob), Is.EqualTo(board), "A PDA away from the station did not use its central board.");
            }
            finally
            {
                entMan.DeleteEntity(arm);
                xforms.SetCoordinates(mob, new EntityCoordinates(Largest(server, central), 2.5f, 2.5f));
            }
        });

        // Courier: data cases from the board to Sevastopol.
        WGContract courier = default!;
        await server.WaitAssertion(() =>
        {
            var offer = courier = contracts.PostOffer("WGContractSevDataInbound")!;
            Assert.That(offer.Destination, Is.EqualTo(sevastopol));
            Assert.That(offer.Reward, Is.GreaterThan(2000), "Pay per kilometre was not added.");

            // A table on the tile in front of the board: the cargo goes to the nearest clear floor instead, all on one tile.
            var grid = Largest(server, central);
            entMan.SpawnAttachedTo("Table", new EntityCoordinates(grid, 4.5f, 3.5f));
            Assert.That(contracts.TryAccept(mob, offer.Id, board), Is.Null);
            Assert.That(offer.Items, Has.Count.EqualTo(offer.Count));
            var maps = entMan.System<SharedMapSystem>();
            var gridComp = entMan.GetComponent<MapGridComponent>(grid);
            var tiles = offer.Items.Select(i => maps.TileIndicesFor(grid, gridComp, entMan.GetComponent<TransformComponent>(i).Coordinates))
                .Distinct().ToList();
            Assert.That(tiles, Has.Count.EqualTo(1), "Parcels should be left together on one tile.");
            Assert.That(tiles[0], Is.Not.EqualTo(new Vector2i(4, 3)), "Cargo was left under a table.");
            Assert.That(tiles[0], Is.Not.EqualTo(new Vector2i(4, 4)), "Cargo was left on the board's own tile.");

            // Taken from a PDA far off, the app still says which station's board the cargo is at and points at it.
            Assert.That(offer.Pickup, Is.EqualTo(central), "The contract did not keep where its cargo was left.");
            var view = contracts.View(offer);
            Assert.That(view.Location, Does.Contain(entMan.GetComponent<MetaDataComponent>(central).EntityName),
                "The app did not name the station the cargo waits at.");
            Assert.That(view.Coordinates, Is.Not.Null, "The app did not point at cargo waiting at the board.");
            Assert.That(contracts.State(mob).Active.Single(c => c.Id == offer.Id).Bearing, Is.Not.Null,
                "The app did not say which way the waiting cargo lies.");
            foreach (var parcel in offer.Items)
            {
                xforms.SetCoordinates(parcel, new EntityCoordinates(Largest(server, sevastopol), 1.5f, 1.5f));
            }

            Assert.That(contracts.State(mob).Active.Single(c => c.Id == offer.Id).Bearing, Is.Null,
                "The app still sent the crew to where the cargo was.");
        });
        await pair.RunTicksSync(90);
        await server.WaitAssertion(() =>
        {
            Assert.That(contracts.ActiveFor(holder), Is.Empty, "Delivered parcels did not complete the contract.");
            Assert.That(contracts.Owed(holder), Is.GreaterThan(0), "Pay with no bank to take it should be owed.");
            Assert.That(contracts.Standing(holder, "WGContractorSevastopol"), Is.EqualTo(Earned(server, contracts, courier, 0)));
        });

        // Supply: an iron quota for Hokkaido. The parcel takes only what is still needed, is not taken short, and is
        // taken the moment it is full on the station.
        WGContract supply = default!;
        EntityUid parcel = default, surplus = default, stowaway = default, hokkaidoSilo = default;
        await server.WaitAssertion(() =>
        {
            // MMC stocks Hokkaido's silo with what its supply runs bring in.
            hokkaidoSilo = entMan.SpawnAttachedTo("MachineMaterialSilo", new EntityCoordinates(Largest(server, hokkaido), 4.5f, 4.5f));
            entMan.RemoveComponent<Content.Server.Power.Components.ApcPowerReceiverComponent>(hokkaidoSilo);
            supply = contracts.PostOffer("WGContractMMCIronQuota")!;
            Assert.That(contracts.TryAccept(mob, supply.Id, board), Is.Null);
            parcel = supply.Items.Single();
            Assert.That(entMan.HasComponent<WGContractParcelComponent>(parcel), Is.True, "Supply work should hand out a parcel.");
            entMan.System<SharedContainerSystem>().TryRemoveFromContainer(parcel);
            Fill(server, contracts, mob, parcel, "SteelOre1", supply.Goods.Single().Count - 1);
            stowaway = entMan.SpawnAttachedTo(Mob, entMan.GetComponent<TransformComponent>(parcel).Coordinates);
            contracts.FillParcel(parcel, stowaway, mob);
            xforms.SetCoordinates(parcel, new EntityCoordinates(Largest(server, hokkaido), 1.5f, 1.5f));
        });
        await pair.RunTicksSync(90);
        await server.WaitAssertion(() =>
        {
            Assert.That(contracts.ActiveFor(holder).Single().Id, Is.EqualTo(supply.Id), "A short parcel was taken.");
            Assert.That(contracts.Packed(supply, parcel).Single(), Is.EqualTo(supply.Goods.Single().Count - 1));
            Assert.That(entMan.GetComponent<TransformComponent>(stowaway).ParentUid, Is.Not.EqualTo(parcel), "A parcel took a mob.");
            // A stack bigger than what is missing: one unit goes in, the rest stays.
            surplus = entMan.SpawnAttachedTo("SteelOre1", entMan.GetComponent<TransformComponent>(parcel).Coordinates);
            entMan.System<SharedStackSystem>().SetCount(surplus, 6);
            Assert.That(contracts.FillParcel(parcel, surplus, mob), Is.True);
            Assert.That(entMan.GetComponent<StackComponent>(surplus).Count, Is.EqualTo(5), "The parcel took more than it needed.");
            Assert.That(contracts.ActiveFor(holder), Is.Empty, "A full parcel on its station was not taken.");
            Assert.That(contracts.Standing(holder, "WGContractorMMC"), Is.EqualTo(Earned(server, contracts, supply, 0)));
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(parcel) || entMan.IsQueuedForDeletion(parcel), Is.True, "The delivered parcel was left behind.");
            Assert.That(entMan.System<Content.Shared.Materials.SharedMaterialStorageSystem>().GetTotalMaterialAmount(hokkaidoSilo, localOnly: true),
                Is.GreaterThan(0), "MMC's delivered ore never reached Hokkaido's silo.");
            entMan.DeleteEntity(hokkaidoSilo);
        });

        // A faction station keeps what is delivered: the test colony has no silo, so the goods go to a receiving crate.
        WGContract greenhouse = default!;
        await server.WaitAssertion(() =>
        {
            greenhouse = contracts.PostOffer("WGContractColonyGreenhouse")!;
            greenhouse.Deposit = 0;
            Assert.That(contracts.ForceAccept(mob, greenhouse.Id, board), Is.True);
            var manifest = greenhouse.Items.Single();
            entMan.System<SharedContainerSystem>().TryRemoveFromContainer(manifest);
            var supply = (WGContractSupply) server.ProtoMan.Index<WGContractPrototype>("WGContractColonyGreenhouse").Objective;
            var sheets = new Dictionary<string, string> { ["Glass"] = "SheetGlass1", ["Plastic"] = "SheetPlastic1", ["Steel"] = "SheetSteel1" };
            foreach (var (line, count) in greenhouse.Goods)
            {
                Fill(server, contracts, mob, manifest, sheets[supply.Goods[line].Stack!.Value.Id], count);
            }

            xforms.SetCoordinates(manifest, new EntityCoordinates(Largest(server, colony), 1.5f, 1.5f));
        });
        await pair.RunTicksSync(150);
        await server.WaitAssertion(() =>
        {
            Assert.That(greenhouse.Status, Is.EqualTo(WGContractStatus.Completed), "The greenhouse delivery did not complete.");
            var stations = entMan.System<StationSystem>();
            var receiving = new List<EntityUid>();
            var query = entMan.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var meta, out var xform))
            {
                if (meta.EntityPrototype?.ID == "WGContractReceivingCrate" && stations.GetOwningStation(uid, xform) == colony)
                    receiving.Add(uid);
            }

            Assert.That(receiving, Has.Count.EqualTo(1), "The faction station got no receiving crate.");
            var kept = entMan.GetComponent<Content.Server.Storage.Components.EntityStorageComponent>(receiving[0]).Contents.ContainedEntities
                .Sum(e => entMan.GetComponent<StackComponent>(e).Count);
            Assert.That(kept, Is.EqualTo(greenhouse.Goods.Sum(g => g.Count)), "The delivered goods were not all kept for the faction.");
            // Sealed for the colony, so nobody else can take the goods back out and deliver them again.
            Assert.That(entMan.GetComponent<WGContractReceivingComponent>(receiving[0]).Companies.Select(c => c.Id), Does.Contain("TSFCivilian"));
            var storage = entMan.System<SharedEntityStorageSystem>();
            Assert.That(storage.TryOpenStorage(mob, receiving[0]), Is.False, "An outsider opened a faction's receiving crate.");
            Assert.That(entMan.GetComponent<TransformComponent>(receiving[0]).Anchored, Is.True, "The receiving crate can be hauled off to sell.");
            var pulled = new Content.Shared.Pulling.Events.BeingPulledAttemptEvent(mob, receiving[0]);
            entMan.EventBus.RaiseLocalEvent(receiving[0], pulled);
            Assert.That(pulled.Cancelled, Is.True, "An outsider could pull a faction's receiving crate.");
        });

        // A member supplying their own faction, as on every faction board: the goods go into its silo, never a crate
        // the member could open and deliver from again.
        WGContract ownSupply = default!;
        EntityUid silo = default;
        var cratedBefore = 0;
        await server.WaitAssertion(() =>
        {
            silo = entMan.SpawnAttachedTo("MachineMaterialSilo", new EntityCoordinates(Largest(server, colony), 4.5f, 4.5f));
            entMan.RemoveComponent<Content.Server.Power.Components.ApcPowerReceiverComponent>(silo);
            cratedBefore = ReceivingCrated(server, colony);

            ownSupply = contracts.PostOffer("WGContractColonyGreenhouse")!;
            ownSupply.Deposit = 0;
            Assert.That(contracts.ForceAccept(mob, ownSupply.Id, board), Is.True);
            ownSupply.Company = "TSFCivilian";
            var manifest = ownSupply.Items.Single();
            entMan.System<SharedContainerSystem>().TryRemoveFromContainer(manifest);
            var supply = (WGContractSupply) server.ProtoMan.Index<WGContractPrototype>("WGContractColonyGreenhouse").Objective;
            var sheets = new Dictionary<string, string> { ["Glass"] = "SheetGlass1", ["Plastic"] = "SheetPlastic1", ["Steel"] = "SheetSteel1" };
            foreach (var (line, count) in ownSupply.Goods)
            {
                Fill(server, contracts, mob, manifest, sheets[supply.Goods[line].Stack!.Value.Id], count);
            }

            xforms.SetCoordinates(manifest, new EntityCoordinates(Largest(server, colony), 1.5f, 1.5f));
        });
        await pair.RunTicksSync(150);
        await server.WaitAssertion(() =>
        {
            Assert.That(ownSupply.Status, Is.EqualTo(WGContractStatus.Completed), "The member's delivery did not complete.");
            var materials = entMan.System<Content.Shared.Materials.SharedMaterialStorageSystem>();
            Assert.That(materials.GetTotalMaterialAmount(silo, localOnly: true), Is.GreaterThan(0),
                "A member's delivery to their own faction never reached its silo.");
            Assert.That(ReceivingCrated(server, colony), Is.EqualTo(cratedBefore),
                "A member's delivery to their own faction went into a crate they can open.");
            entMan.DeleteEntity(silo);
        });

        // Recovery: a colony shuttle's recorder, out of a loaded wreck, back aboard the Stellar Blessing.
        WGContract recovery = default!;
        await server.WaitAssertion(() =>
        {
            recovery = contracts.PostOffer("WGContractSBLostShuttle")!;
            Assert.That(contracts.TryAccept(mob, recovery.Id, board), Is.Null);
            Assert.That(recovery.WreckGrid, Is.Not.Null);
            var recorder = recovery.Items.Single();
            Assert.That(entMan.GetComponent<TransformComponent>(recorder).GridUid, Is.EqualTo(recovery.WreckGrid));

            // The only find is not pointed out until the crew has searched long enough, and no more once it is off the site.
            string? Bearing() => contracts.State(mob).Active.Single(c => c.Id == recovery.Id).Bearing;
            Assert.That(Bearing(), Is.Null, "A lone find was pointed out before anyone searched for it.");
            recovery.Searched = WGContractSystem.SearchTime;
            Assert.That(Bearing(), Does.Contain("The last one is"), "A long search got no help.");
            xforms.SetCoordinates(recorder, new EntityCoordinates(Largest(server, colony), 1.5f, 1.5f));
            Assert.That(Bearing(), Is.Null, "A find already taken off the site was still pointed at.");
        });
        await pair.RunTicksSync(90);
        await server.WaitAssertion(() =>
        {
            Assert.That(contracts.ActiveFor(holder), Is.Empty, "A recovered recorder did not complete the contract.");
            Assert.That(contracts.Standing(holder, "WGContractorStellarBlessing"), Is.EqualTo(Earned(server, contracts, recovery, 0)));
        });

        // Lost cargo fails, and costs more standing than the run earned.
        await server.WaitAssertion(() =>
        {
            var before = contracts.Standing(holder, "WGContractorSevastopol");
            var lost = contracts.PostOffer("WGContractSevDataInbound")!;
            Assert.That(contracts.TryAccept(mob, lost.Id, board), Is.Null);
            entMan.DeleteEntity(lost.Items[0]);
            Assert.That(contracts.ActiveFor(holder), Is.Empty, "Destroyed cargo did not fail the contract.");
            var loss = server.ProtoMan.Index<WGContractStandingPrototype>("WGContractStanding").Loss;
            Assert.That(contracts.Standing(holder, "WGContractorSevastopol"), Is.EqualTo(before - loss));
            Assert.That(contracts.State(mob).Standing.Single(s => s.Contractor == "Sevastopol Data Storage").Ledger.First().Points, Is.EqualTo(-loss),
                "The failure was not listed on the contractor's card.");
            Assert.That(contracts.State(mob).History.First().Status, Is.EqualTo(WGContractStatus.Failed));
        });

        // Tier 3 waits for standing; abandoning ends a contract and frees the slot.
        await server.WaitAssertion(() =>
        {
            var lithium = contracts.PostOffer("WGContractMMCLithium")!;
            Assert.That(contracts.Locked(holder, lithium), Is.Not.Null, "A tier 3 contract was open to an Applicant.");
            contracts.GrantStanding(holder, "WGContractorMMC", 250);
            Assert.That(contracts.Locked(holder, lithium), Is.Null, "A tier 3 contract was shut to a Junior contractor.");
            var secure = contracts.PostOffer("WGContractSevSecureTransfer")!;
            Assert.That(contracts.Locked(holder, secure), Is.Not.Null, "A tier 3 contract was open to an Applicant.");

            var parcel = contracts.PostOffer("WGContractCaelParcelRun")!;
            Assert.That(parcel.Destination, Is.Not.EqualTo(central));
            Assert.That(contracts.TryAccept(mob, parcel.Id, board), Is.Null);
            Assert.That(contracts.TryAbandon(holder, parcel.Id), Is.True);
            Assert.That(contracts.ActiveFor(holder), Is.Empty);
            Assert.That(contracts.State(mob).History.First().Status, Is.EqualTo(WGContractStatus.Abandoned));
        });

        // Crew work: a lone contractor can't take it, and the board shows what a crew would be paid.
        await server.WaitAssertion(() =>
        {
            var bulk = contracts.PostOffer("WGContractMMCBulkOre")!;
            Assert.That(contracts.Locked(holder, bulk, mob), Does.Contain("crew"), "A crew contract was open to a crew of one.");
            Assert.That(contracts.TryAccept(mob, bulk.Id, board), Is.Not.Null);
            var view = contracts.State(mob).Offers.Single(o => o.Id == bulk.Id);
            Assert.That(view.MinCrew, Is.EqualTo(2));
            Assert.That(view.Share, Is.Not.Null, "A crew contract should show the crew's pay.");
        });

        // Survey: anomalies aboard a derelict, done once every one has been scanned.
        WGContract survey = default!;
        await server.WaitAssertion(() =>
        {
            survey = contracts.PostOffer("WGContractLabSurvey")!;
            Assert.That(contracts.TryAccept(mob, survey.Id, board), Is.Null);
            Assert.That(survey.WreckGrid, Is.Not.Null);
            Assert.That(survey.Anomalies, Has.Count.EqualTo(survey.Count));
            Assert.That(survey.Anomalies.All(a => entMan.GetComponent<TransformComponent>(a).GridUid == survey.WreckGrid), Is.True,
                "Survey anomalies should be aboard the derelict.");

            // One scanner per anomaly: a scanner remembers only its last scan.
            foreach (var anomaly in survey.Anomalies)
            {
                var scanner = entMan.SpawnAttachedTo("AnomalyScanner", entMan.GetComponent<TransformComponent>(anomaly).Coordinates);
                entMan.System<AnomalySystem>().UpdateScannerWithNewAnomaly(scanner, anomaly);
            }
        });
        await pair.RunTicksSync(90);
        await server.WaitAssertion(() =>
        {
            Assert.That(contracts.ActiveFor(holder), Is.Empty, "Scanning every anomaly did not complete the survey.");
            Assert.That(contracts.State(mob).History.First().Status, Is.EqualTo(WGContractStatus.Completed));
        });

        // Tow: a derelict brought within range of its station.
        WGContract tow = default!;
        await server.WaitAssertion(() =>
        {
            tow = contracts.PostOffer("WGContractCaelClearLane")!;
            Assert.That(contracts.TryAccept(mob, tow.Id, board), Is.Not.Null, "A tow was taken without a tow kit.");
            var hands = entMan.System<Content.Shared.Hands.EntitySystems.SharedHandsSystem>();
            var at = entMan.GetComponent<TransformComponent>(mob).Coordinates;
            hands.PickupOrDrop(mob, entMan.SpawnAttachedTo("WGRopeTowCableCoil", at));
            hands.PickupOrDrop(mob, entMan.SpawnAttachedTo("WGTetherInstaller", at));
            Assert.That(contracts.TryAccept(mob, tow.Id, board), Is.Null);
            Assert.That(tow.WreckGrid, Is.Not.Null);
            Assert.That(contracts.TowGap(tow), Is.GreaterThan(1000f));
            xforms.SetWorldPosition(tow.WreckGrid!.Value, xforms.GetWorldPosition(Largest(server, central)) + new Vector2(60f, 0f));
        });
        await pair.RunTicksSync(90);
        await server.WaitAssertion(() =>
        {
            Assert.That(contracts.ActiveFor(holder), Is.Empty, "A hull towed to its station did not complete the contract.");
            Assert.That(contracts.State(mob).History.First().Status, Is.EqualTo(WGContractStatus.Completed));
        });

        // Escort: the run waits for its escort, then takes its orders and sets off, its stop a station grid.
        WGContract escort = default!;
        await server.WaitAssertion(() =>
        {
            escort = contracts.PostOffer("WGContractCaelEscortTrader")!;
            Assert.That(contracts.TryAccept(mob, escort.Id, board), Is.Null);
            var run = entMan.GetComponent<WGEncounterComponent>(escort.EncounterEntity!.Value);
            Assert.That(run.Begun, Is.False, "The freighter set off before its escort arrived.");
            Assert.That(run.Stops.Single(), Is.EqualTo(Largest(server, escort.Destination!.Value)), "An escort's stop must be the station's grid.");
            var freighter = run.Ships["freighter"].Grid;
            xforms.SetMapCoordinates(mob, new MapCoordinates(xforms.GetWorldPosition(freighter) + new Vector2(50f, 0f), escort.Site!.Value.MapId));
        });
        // Encounters look for players every 5 s; exactly 5 s could end a tick before the next look.
        await pair.RunTicksSync(pair.SecondsToTicks(6f));
        await server.WaitAssertion(() =>
        {
            Assert.That(escort.EncounterEntity is { } run && !entMan.Deleted(run), Is.True, "The escort run removed itself when its escort arrived.");
            Assert.That(entMan.GetComponent<WGEncounterComponent>(escort.EncounterEntity!.Value).Begun, Is.True);
            Assert.That(contracts.ActiveFor(holder).Single().Id, Is.EqualTo(escort.Id), "The escort contract ended when its escort arrived.");
            // Surrendered and held still: not arrived, whatever its orders say.
            entMan.GetComponent<WGEncounterComponent>(escort.EncounterEntity!.Value).Ships["freighter"].Surrendered = true;
        });
        await pair.RunTicksSync(pair.SecondsToTicks(6f));
        await server.WaitAssertion(() =>
        {
            Assert.That(escort.Status, Is.EqualTo(WGContractStatus.Failed), "An escorted ship's surrender did not fail the escort.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>The standing a finished contract earned a character who held a standing before it.</summary>
    private static int Earned(RobustIntegrationTest.ServerIntegrationInstance server, WGContractSystem contracts, WGContract contract, int before)
    {
        var tier = server.ProtoMan.Index(contract.Prototype).Tier;
        return contracts.Gain(tier, contracts.RankOf(before), contract.BonusesMet.Count, out _);
    }

    /// <summary>A contract site is never put within <see cref="WGContractSystem.PlayerClearance"/> of a player out in the band.</summary>
    [Test]
    public async Task SitesKeepClearOfPlayers()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var contracts = entMan.System<WGContractSystem>();
        var pickSite = typeof(WGContractSystem).GetMethod("PickSite",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic, null,
            new[] { typeof(EntityUid), typeof(float), typeof(float), typeof(float), typeof(bool) }, null)!;

        await server.WaitAssertion(() =>
        {
            var central = Station(server, map, Vector2.Zero, "Frontier");
            var bystander = new Vector2(3750f, 0f);
            var mob = entMan.Spawn(Mob, new MapCoordinates(bystander, map.MapId));
            var minds = entMan.System<SharedMindSystem>();
            minds.TransferTo(minds.CreateMind(pair.Player!.UserId, "Bystander").Owner, mob);
            Assert.That(entMan.HasComponent<Robust.Shared.Player.ActorComponent>(mob), Is.True);

            for (var i = 0; i < 200; i++)
            {
                var site = (MapCoordinates?) pickSite.Invoke(contracts, new object?[] { central, 3000f, 4500f, 2500f, false });
                Assert.That(site, Is.Not.Null, "No site was found with one player in the band.");
                Assert.That((site!.Value.Position - bystander).Length(), Is.GreaterThanOrEqualTo(WGContractSystem.PlayerClearance),
                    "A contract site was put on top of a player.");
            }
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A small station grid at a position, made from a real game map's station config.</summary>
    internal static EntityUid Station(RobustIntegrationTest.ServerIntegrationInstance server, TestMapData map, Vector2 position, string gameMap)
    {
        var entMan = server.EntMan;
        var maps = entMan.System<SharedMapSystem>();
        var grid = maps.CreateGridEntity(map.MapId);
        for (var x = 0; x < 6; x++)
        {
            for (var y = 0; y < 6; y++)
            {
                maps.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), map.Tile.Tile);
            }
        }

        entMan.System<SharedTransformSystem>().SetLocalPosition(grid.Owner, position);
        // Named as the round names it, which is how contractors find their stations.
        var proto = server.ProtoMan.Index<GameMapPrototype>(gameMap);
        return entMan.System<StationSystem>().InitializeNewStation(proto.Stations.Values.First(), new[] { grid.Owner }, proto.MapName);
    }

    /// <summary>Feeds a number of a stacked item to a contract parcel, in stacks of thirty at most.</summary>
    private static void Fill(RobustIntegrationTest.ServerIntegrationInstance server, WGContractSystem contracts, EntityUid user,
        EntityUid parcel, string single, int count)
    {
        var entMan = server.EntMan;
        while (count > 0)
        {
            var stack = entMan.SpawnAttachedTo(single, entMan.GetComponent<TransformComponent>(parcel).Coordinates);
            var size = System.Math.Min(30, count);
            entMan.System<SharedStackSystem>().SetCount(stack, size);
            Assert.That(contracts.FillParcel(parcel, stack, user), Is.True);
            Assert.That(entMan.GetComponent<TransformComponent>(stack).ParentUid, Is.EqualTo(parcel), "The parcel refused goods it needed.");
            count -= size;
        }
    }

    /// <summary>Units held in a station's receiving crates.</summary>
    private static int ReceivingCrated(RobustIntegrationTest.ServerIntegrationInstance server, EntityUid station)
    {
        var entMan = server.EntMan;
        var stations = entMan.System<StationSystem>();
        var total = 0;
        var query = entMan.EntityQueryEnumerator<WGContractReceivingComponent, Content.Server.Storage.Components.EntityStorageComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var storage, out var xform))
        {
            if (stations.GetOwningStation(uid, xform) == station)
                total += storage.Contents.ContainedEntities.Sum(e => entMan.TryGetComponent<StackComponent>(e, out var stack) ? stack.Count : 1);
        }

        return total;
    }

    internal static EntityUid Largest(RobustIntegrationTest.ServerIntegrationInstance server, EntityUid station)
    {
        return server.EntMan.System<StationSystem>().GetLargestGrid(station)!.Value;
    }

}
