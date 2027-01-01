#nullable enable
using System;
using System.Collections;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Threading.Tasks;
using Content.Client._WG.Contracts;
using Content.IntegrationTests.Tests._WG.Contracts;
using Content.IntegrationTests.Tests._WG.TradeGoods;
using Content.Server._WG.Contracts;
using Content.Server._WG.Encounters;
using Content.Server._WG.Encounters.Components;
using Content.Server._WG.Encounters.Systems;
using Content.Server.Store.Systems;
using Content.Server._WG.RoundSetup;
using Content.Server._WG.TradeGoods;
using Content.Server._WG.TradeGoods.Systems;
using Content.Server._WG.Traders;
using Content.Server._WG.WolfChem.Narcotics;
using Content.Server.Storage.Components;
using Content.Server.Stack;
using Content.Server.Station.Systems;
using Content.Shared._WG.Contracts;
using Content.Shared._WG.Encounters;
using Content.Shared._WG.TradeGoods;
using Content.Shared._WG.Traders;
using Content.Shared.Access.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Contraband;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Verbs;
using Content.Shared.Stacks;
using Content.Shared.Store;
using Content.Shared.Store.Components;
using Content.Shared.GameTicking;
using Content.Shared.Mind;
using Content.Shared.Roles;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.UnitTesting;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._WG.Underground;

/// <summary>One Vagrant's signature takes Rook's work for their crew, who share its pay, standing and heat.</summary>
[TestFixture]
[TestOf(typeof(WGContractSystem))]
public sealed class HollowTest
{
    /// <summary>The offer says that the whole crew takes the heat, and its button is reachable in either view of a small board.</summary>
    [Test]
    public async Task CrewOfferLayout()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        WGContractBoardWindow window = default!;
        var offer = new WGContractView
        {
            Id = 42, Ledger = true, Status = WGContractStatus.Offered,
            Title = "Crew job", Contractor = "Rook", Tier = 3, PayCrew = 2, Briefing = new string('x', 500),
        };
        var state = new WGContractBoardState { Offers = { offer }, CanHold = true, CrewSize = 5 };
        await client.WaitPost(() =>
        {
            window = new WGContractBoardWindow { SetSize = new Vector2(1040, 660) };
            window.OpenCentered();
            window.UpdateState(state);
        });

        static System.Collections.Generic.IEnumerable<Control> Visible(Control root)
        {
            foreach (var child in root.Children.Where(c => c.VisibleInTree))
            {
                yield return child;
                foreach (var control in Visible(child))
                    yield return control;
            }
        }

        foreach (var chart in new[] { true, false })
        {
            await client.WaitPost(() =>
            {
                window.SetView(chart);
                window.Select(offer.Id);
            });
            await pair.RunTicksSync(5);
            await client.WaitAssertion(() =>
            {
                var sign = Visible(window).OfType<WGContractLetters>().Single(l => l.Text == "SIGN FOR THE CREW");
                Assert.That(sign.Width, Is.Positive);
                Assert.That(sign.GlobalPosition.Y, Is.GreaterThanOrEqualTo(window.GlobalPosition.Y));
                Assert.That(sign.GlobalPosition.Y + sign.Height, Is.LessThanOrEqualTo(window.GlobalPosition.Y + window.Height));
                Assert.That(Visible(window).OfType<RichTextLabel>().Any(l => l.GetMessage()?.Contains("all of you take the heat") == true), Is.True,
                    "The offer doesn't say that the whole crew takes the heat.");
            });
        }
        await client.WaitPost(window.Close);
        await pair.CleanReturnAsync();
    }

    /// <summary>Report 2589. Exercise the hauler load and two-handed chute interactions, including the payout delay.</summary>
    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public async Task ShortShipmentAtTheGrail(bool storage, bool alternate)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        var contracts = em.System<WGContractSystem>();
        var hands = em.System<SharedHandsSystem>();
        var interaction = em.System<SharedInteractionSystem>();
        WGContract job = default!;
        EntityUid user = default, chute = default, run = default, hauler = default, grail = default;
        EntityCoordinates at = default;
        var reward = 0;
        var pulling = em.System<PullingSystem>();
        var lockers = em.System<SharedEntityStorageSystem>();
        var sealedCrate = EntityUid.Invalid;
        EntityUid[] contents = Array.Empty<EntityUid>();
        Verb? TurnIn() => em.System<SharedVerbSystem>().GetLocalVerbs(chute, user, typeof(AlternativeVerb))
            .SingleOrDefault(v => v.Text.Contains("Short shipment"));

        EntityUid Load(string prototype)
        {
            var crate = em.SpawnAttachedTo(prototype, new EntityCoordinates(hauler, 0.5f, 0.5f));
            var loaded = new WGEncounterCargoLoadedEvent(run, hauler, crate);
            em.EventBus.RaiseEvent(EventSource.Local, ref loaded);
            em.System<SharedTransformSystem>().SetCoordinates(crate, at);
            return crate;
        }

        void Offer(EntityUid crate)
        {
            hands.PickupOrDrop(user, crate);
            Assert.That(hands.IsHolding(user, crate), Is.True);
            Assert.That(interaction.InteractUsing(user, hands.GetActiveItem(user)!.Value, chute,
                em.GetComponent<TransformComponent>(chute).Coordinates, false, false), Is.True);
        }

        await server.WaitAssertion(() =>
        {
            var central = ContractFlowTest.Largest(server, ContractFlowTest.Station(server, map, Vector2.Zero, "Frontier"));
            grail = ContractFlowTest.Largest(server, ContractFlowTest.Station(server, map, new Vector2(19000, 0), "Underground"));
            em.SpawnAttachedTo("WGContractBoard", new EntityCoordinates(central, 3.5f, 2.5f));
            hauler = TradeTestWorld.Grid(em, map, new Vector2(4000, 0), "Test hauler", 2);
            run = em.Spawn();
            em.AddComponent<WGEncounterComponent>(run).Stops.Add(central);
            at = new EntityCoordinates(grail, 2.5f, 2.5f);
            var board = em.SpawnAttachedTo("WGContractBoardHollow", new EntityCoordinates(grail, 1.5f, 2.5f));
            chute = em.SpawnAttachedTo(TradeTestWorld.Fence, new EntityCoordinates(grail, 3.5f, 2.5f));
            user = em.SpawnAttachedTo("MobHuman", at);
            var minds = em.System<SharedMindSystem>();
            var mind = minds.CreateMind(pair.Player!.UserId, "Courier");
            minds.TransferTo(mind.Owner, user);
            em.System<SharedRoleSystem>().MindAddJobRole(mind.Owner, silent: true, jobPrototype: SharedGameTicker.FallbackOverflowJob);
            if (alternate)
                TradeTestWorld.MarketChute(em, map);
            job = contracts.PostOffer("WGContractHollowManifest")!;
            Assert.That(contracts.ForceAccept(user, job.Id, board), Is.True);
            reward = job.Reward;

            if (storage)
            {
                var local = em.SpawnAttachedTo("CrateMaterialSteel", at);
                Assert.That(pulling.TryStartPull(user, local), Is.True);
                Assert.That(TurnIn(), Is.Null, "A local crate has no hauler seal.");
                Assert.That(pulling.TryStopPull(local, em.GetComponent<PullableComponent>(local)), Is.True);
                em.DeleteEntity(local);
            }
            else
            {
                var unsealed = em.SpawnAttachedTo("TradeGoodFabric", at);
                Offer(unsealed);
                Assert.That(job.Delivered, Is.Zero);
                Assert.That(hands.TryDrop(user, unsealed), Is.True);
                em.DeleteEntity(unsealed);
            }
        });

        // Dropping a two-handed item or releasing a pull frees the virtual hand on the next tick.
        await pair.RunTicksSync(3);
        if (storage)
        {
            await server.WaitAssertion(() =>
            {
                var opened = Load("CrateMaterialSteel");
                Assert.That(pulling.TryStartPull(user, opened), Is.True);
                var stale = TurnIn();
                Assert.That(stale, Is.Not.Null);
                lockers.OpenStorage(opened);
                var transform = em.System<SharedTransformSystem>();
                transform.SetCoordinates(opened, new EntityCoordinates(grail, 4.5f, 4.5f));
                lockers.CloseStorage(opened);
                transform.SetCoordinates(opened, at);
                stale!.Act!();
                Assert.That(TurnIn(), Is.Null, "Reclosing must not restore a broken seal.");
                Assert.That(job.Delivered, Is.Zero);
                Assert.That(pulling.TryStopPull(opened, em.GetComponent<PullableComponent>(opened)), Is.True);
                em.DeleteEntity(opened);
            });
            await pair.RunTicksSync(3);
        }

        await server.WaitAssertion(() =>
        {
            if (storage)
            {
                sealedCrate = Load("CrateMaterialPlastic");
                contents = em.GetComponent<EntityStorageComponent>(sealedCrate).Contents.ContainedEntities.ToArray();
                Assert.That(contents, Is.Not.Empty);
                Assert.That(pulling.TryStartPull(user, sealedCrate), Is.True);
                var submit = TurnIn();
                Assert.That(submit, Is.Not.Null);
                submit!.Act!();
                submit.Act!();
            }
            else
                Offer(Load("TradeGoodFabric"));
            Assert.That(job.Delivered, Is.EqualTo(1));
        });

        await pair.RunTicksSync(30);
        await server.WaitAssertion(() =>
        {
            if (storage)
            {
                Assert.That(em.Deleted(sealedCrate), Is.True);
                Assert.That(contents.All(i => em.Deleted(i)), Is.True, "Turn-in must consume the contents.");
                if (alternate)
                {
                    chute = job.DeadDrop!.Value.Chute;
                    at = map.GridCoords;
                    em.System<SharedTransformSystem>().SetCoordinates(user, at);
                }
                var other = Load("WGCrateLotTools");
                Assert.That(pulling.TryStartPull(user, other), Is.True);
                if (alternate)
                    TurnIn()!.Act!();
                else
                    Assert.That(interaction.InteractUsing(user, hands.EnumerateHeld(user).Single(), chute,
                        em.GetComponent<TransformComponent>(chute).Coordinates, false, false), Is.True);
            }
            else
            {
                var supplies = Load("TradeGoodSupplies");
                Assert.That(pulling.TryStartPull(user, supplies), Is.True);
                Assert.That(interaction.InteractUsing(user, hands.EnumerateHeld(user).Single(), chute,
                    em.GetComponent<TransformComponent>(chute).Coordinates, false, false), Is.True);
            }
            Assert.That(job.Status, Is.EqualTo(WGContractStatus.Completed));
        });
        await pair.RunTicksSync(30);
        await server.WaitAssertion(() =>
        {
            var advance = TradeTestHelpers.CashOnMap(em, map.MapId);
            if (storage)
                Assert.That(advance, Is.Zero);
            else
                Assert.That(advance, Is.Positive);
            Assert.That(job.Reward + advance, Is.EqualTo(reward));
        });
        await PoolManager.WaitUntil(server, () => contracts.SavesComplete);
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PrivateWorkAndSettlement()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        var contracts = em.System<WGContractSystem>();
        var heat = em.System<WGNarcoticHeatSystem>();
        var market = em.System<WGMarketCartridgeSystem>();
        var transform = em.System<SharedTransformSystem>();
        var guest = (await server.AddDummySessions(1)).First();
        var prefs = server.ResolveDependency<Content.Server.Preferences.Managers.IServerPreferencesManager>();
        await PoolManager.WaitUntil(server, () => prefs.HavePreferencesLoaded(guest));
        EntityUid central = default, hollow = default, lead = default, partner = default, board = default;
        WGContractHolder first = default, second = default;
        WGContract intro = default!, job = default!, handoff = default!, lost = default!;

        EntityUid Vagrant(NetUserId user, string name, EntityUid grid)
        {
            var mob = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, 2.5f, 2.5f));
            var minds = em.System<SharedMindSystem>();
            var mind = minds.CreateMind(user, name);
            minds.TransferTo(mind.Owner, mob);
            Assert.That(contracts.IsIndependent(mob), Is.False);
            em.System<SharedRoleSystem>().MindAddJobRole(mind.Owner, silent: true, jobPrototype: SharedGameTicker.FallbackOverflowJob);
            Assert.That(contracts.IsIndependent(mob), Is.True);
            return mob;
        }

        await server.WaitAssertion(() =>
        {
            EntityUid Grid(string id, int x) => ContractFlowTest.Largest(server,
                ContractFlowTest.Station(server, map, new Vector2(x, 0), id));
            central = Grid("Frontier", 0);
            var publicBoard = em.SpawnAttachedTo("WGContractBoard", new EntityCoordinates(central, 3.5f, 2.5f));
            Assert.That(contracts.PostOffer("WGContractHollowLastOrder"), Is.Null);
            hollow = Grid("Underground", 19000);
            board = em.SpawnAttachedTo("WGContractBoardHollow", new EntityCoordinates(hollow, 3.5f, 2.5f));
            lead = Vagrant(pair.Player!.UserId, "Courier", central);
            partner = Vagrant(guest.UserId, "Navigator", hollow);
            first = contracts.HolderOf(lead)!.Value;
            second = contracts.HolderOf(partner)!.Value;

            var templates = server.ResolveDependency<IPrototypeManager>().EnumeratePrototypes<WGContractPrototype>()
                .Where(t => t.Contractor == "WGContractorHollow").ToList();
            Assert.That(templates, Has.Count.EqualTo(22));
            foreach (var template in templates)
            {
                Assert.That(template.Heat, Is.InRange(new[] { 0, 60000, 100000, 180000, 300000, 500000 }[template.Tier],
                    new[] { 0, 90000, 200000, 300000, 450000, 600000 }[template.Tier]), template.ID);
                Assert.That(template.Credits, Is.InRange(new[] { 0, 3, 5, 7, 11, 18 }[template.Tier],
                    new[] { 0, 4, 6, 10, 14, 22 }[template.Tier]), template.ID);
            }

            job = contracts.PostOffer("WGContractHollowNoQuestions")!;
            Assert.That(contracts.BoardFor(job.Id, lead), Is.Null);
            Assert.That(contracts.TryAccept(lead, job.Id, publicBoard), Is.Not.Null);
            Assert.That(contracts.TryAccept(lead, job.Id, board), Is.Not.Null, "Remote acceptance");
            Assert.That(contracts.State(lead, pda: true).Offers.Any(v => v.Id == job.Id), Is.False);
            Assert.That(market.SeesUnderground(lead), Is.False);
            intro = contracts.PostOffer("WGContractHollowLastOrder")!;
            Assert.That(contracts.View(intro).Coordinates, Is.Null);
            Assert.That(contracts.View(intro).Map, Is.Null);
            var app = contracts.State(lead, pda: true);
            Assert.That(app.Map!.Stations.Any(s => s.Position.X > 18000), Is.False);
            Assert.That(app.Standing.Any(s => s.Id == "WGContractorHollow"), Is.False);
            Assert.That(contracts.TryAccept(lead, intro.Id, publicBoard), Is.Null);
            var menus = intro.Items.Single();
            Assert.That(em.HasComponent<ContrabandComponent>(menus), Is.False);
            Vector2? Directions() => contracts.State(lead, pda: true).Active.Single(v => v.Id == intro.Id).Coordinates;
            Assert.That(Directions(), Is.EqualTo(transform.GetWorldPosition(menus)));
            transform.SetCoordinates(menus, new EntityCoordinates(map.MapUid, 9000, 0));
            Assert.That(Directions(), Is.EqualTo(new Vector2(19003, 3)), "The PDA should now show the Grail's centre");
            transform.SetCoordinates(menus, new EntityCoordinates(hollow, 1.5f, 1.5f));
            transform.SetCoordinates(lead, new EntityCoordinates(hollow, 3.5f, 1.5f));
        });

        await pair.RunTicksSync(100);
        await server.WaitAssertion(() =>
        {
            Assert.That(intro.Status, Is.EqualTo(WGContractStatus.Completed));
            Assert.That(market.SeesUnderground(lead), Is.True);
            Assert.That(market.SeesUnderground(partner), Is.False);
            Assert.That(heat.Heat(lead), Is.Zero);
            Assert.That(contracts.State(lead, "Hollow", at: board).Offers.Single(v => v.Id == job.Id).PayCrew, Is.EqualTo(1));
            var lobbies = SeedCrew(em.System<WGRoundSetupSystem>(), (first.User, lead), (second.User, partner));
            try
            {
                var ui = em.System<SharedUserInterfaceSystem>();
                ui.OpenUi(board, WGContractBoardUiKey.Key, lead);
                Assert.That(ui.IsUiOpen(board, WGContractBoardUiKey.Key, lead), Is.True);
                ui.RaiseUiMessage(board, WGContractBoardUiKey.Key, new WGContractAcceptMessage(job.Id) { Actor = lead });
                ui.CloseUi(board, WGContractBoardUiKey.Key, lead);
                Assert.That(em.HasComponent<ContrabandComponent>(job.Items.Single()), Is.True);
                Assert.That(job.Signatures, Is.EquivalentTo(new[] { first, second }), "One signature should cover the crew");
                Assert.That(contracts.CrewSlots(first.User).Held, Is.Zero);
                Assert.That(contracts.State(lead, pda: true).Active.Single().PayCrew, Is.EqualTo(2));
                Assert.That(contracts.State(partner, pda: true).Active.Single().Id, Is.EqualTo(job.Id));
                Assert.That(heat.Heat(partner), Is.Zero);
                Assert.That(contracts.TryAbandon(second, job.Id), Is.False);
                // The crew below ends without the partner choosing to leave it, so they stay on the job.
            }
            finally
            {
                lobbies.Remove(-1);
            }

            server.PlayerMan.SetAttachedEntity(guest, null);
            Assert.That(em.HasComponent<ActorComponent>(partner), Is.False);
            transform.SetCoordinates(job.Items.Single(), new EntityCoordinates(central, 1.5f, 1.5f));
        });

        await pair.RunTicksSync(100);
        await server.WaitAssertion(() =>
        {
            Assert.That(job.Status, Is.EqualTo(WGContractStatus.Completed));
            Assert.That(em.HasComponent<ActorComponent>(partner), Is.False);
            server.PlayerMan.SetAttachedEntity(guest, partner);
            Assert.That(heat.Heat(partner), Is.Positive, "A reconnect must keep the disconnected crewmate's heat");
            // The lead used their newcomer bonus on Last Orders. This is the partner's first job.
            var newcomer = server.ProtoMan.Index<WGContractStandingPrototype>("WGContractStanding").NewcomerPay;
            var introPay = intro.Reward + (int) MathF.Round(intro.Reward * newcomer);
            var partnerPay = job.Reward / 2;
            if (contracts.IsNewcomer(second, "WGContractorHollow"))
                partnerPay += (int) MathF.Round(partnerPay * newcomer);
            Assert.That(contracts.Owed(first), Is.EqualTo(introPay + job.Reward / 2 + job.Reward % 2));
            Assert.That(contracts.Owed(second), Is.EqualTo(partnerPay));
            Assert.That(TradeTestHelpers.StackOnMap(em, map.MapId, "Telecrystal"), Is.EqualTo(4));
            foreach (var holder in new[] { first, second })
            {
                Assert.That(contracts.Standing(holder, "WGContractorHollow"), Is.EqualTo(50));
                Assert.That(heat.Heat(contracts.MobOf(holder)!.Value), Is.Positive);
            }

            var card = contracts.State(lead, pda: true).Standing.Single(s => s.Id == "WGContractorHollow");
            Assert.That(card.Rank, Is.EqualTo("Outsider"));
            Assert.That(card.NextRankAt, Is.EqualTo(250));
            Assert.That(card.Ledger.Single().Points, Is.EqualTo(50));
            Assert.That(contracts.Streak(first, card.Id), Is.EqualTo(1));
            Assert.That(contracts.TryFavour(lead, WGContractFavour.Word, 0, "WGContractorCaelPort", card.Id), Is.Not.Null);

            var repeat = contracts.PostOffer("WGContractHollowNoQuestions")!;
            Assert.That(contracts.TryAccept(lead, repeat.Id, board), Does.Contain("20 min"));
            Assert.That(contracts.Locked(second, repeat, partner), Does.Contain("20 min"));
            var basic = contracts.PostOffer("WGContractHollowPaperTrail")!;
            contracts.GrantStanding(first, "WGContractorHollow", -100);
            Assert.That(contracts.Locked(first, basic, lead), Is.Null, "A debtor can still work");
            contracts.GrantStanding(first, "WGContractorHollow", 100);
            var premium = contracts.PostOffer("WGContractHollowKingpin")!;
            var listing = contracts.View(premium);
            Assert.That(listing.Location, Does.Contain("NPC").And.Not.Contain("sector radar"));
            Assert.That(listing.Credits, Does.Contain("22 TC").And.Contain("lead only"));
            Assert.That(listing.Briefing, Does.Contain("High heat").And.Not.Contain("Other players"));
            Assert.That(contracts.State(lead, pda: true).Customs, Does.Contain("Heat").And.Contain("Clear in"));
            Assert.That(contracts.State(lead, "Hollow", at: board).Customs, Does.Contain("warrant none"));
            Assert.That(contracts.State(lead).Customs, Is.Null);
            Assert.That(contracts.Locked(first, premium, lead), Is.Not.Null);
            contracts.GrantStanding(first, "WGContractorHollow", 1699);
            Assert.That(contracts.Locked(first, premium, lead), Is.Not.Null);
            contracts.GrantStanding(first, "WGContractorHollow", 1);
            Assert.That(contracts.Locked(first, premium, lead), Is.Null);
            var firstDrop = TradeTestWorld.MarketChute(em, map);
            var (_, secondDrop) = TradeTestWorld.Station(em, map, new Vector2(2200, 0), "Alternate");
            var freight = contracts.PostOffer("WGContractHollowManifest")!;
            Assert.That(contracts.ForceAccept(lead, freight.Id, board), Is.True);
            var chute = em.SpawnAttachedTo("WGCargoChuteUnderground", new EntityCoordinates(hollow, 0.5f, 0.5f));
            Assert.That(freight.DeadDrop?.Chute, Is.AnyOf(firstDrop, secondDrop));
            Assert.That(contracts.State(lead, pda: true).Active.Single(v => v.Id == freight.Id).Briefing,
                Does.Contain("Alternate drop"));
            var price = freight.Reward;
            var crate = em.SpawnAttachedTo(null, map.GridCoords);
            void Sale(EntityUid item, EntityUid seller)
            {
                em.EventBus.RaiseEvent(EventSource.Local, new WGTradeSaleEvent(hollow, chute, "test", 5000, seller, null, item));
            }

            var before = heat.Heat(lead);
            Sale(crate, lead);
            Assert.That(heat.Heat(lead), Is.EqualTo(before));
            em.EnsureComponent<WGTradeOriginComponent>(crate).Run = "test";
            Sale(crate, partner);
            Assert.That(freight.Delivered, Is.Zero);
            Sale(crate, lead);
            Sale(crate, lead);
            Assert.That(freight.Delivered, Is.EqualTo(1));
            Assert.That(heat.Heat(lead), Is.EqualTo(before + 75_000).Within(0.001));
            var other = em.SpawnAttachedTo(null, map.GridCoords);
            em.EnsureComponent<WGTradeOriginComponent>(other).Run = "test";
            var alternate = freight.DeadDrop!.Value.Chute;
            var alternateGrid = em.GetComponent<TransformComponent>(alternate).GridUid!.Value;
            em.EventBus.RaiseEvent(EventSource.Local, new WGTradeSaleEvent(alternateGrid, alternate, "test", 5000, lead, null, other));
            Assert.That(freight.Status, Is.EqualTo(WGContractStatus.Completed));
            Assert.That(freight.Reward, Is.EqualTo(price - 10000));
            Assert.That(heat.Heat(lead), Is.EqualTo(before + 180_000).Within(0.001), "Fence heat counted twice");
            Assert.That(TradeTestHelpers.StackOnMap(em, map.MapId, "Telecrystal"), Is.EqualTo(12));
            Assert.That(contracts.Standing(second, "WGContractorHollow"), Is.EqualTo(50));

            // Ordinary freight work leaves room below the warrant line.
            var ring = contracts.PostOffer("WGContractHollowFreightRing")!;
            Assert.That(contracts.ForceAccept(lead, ring.Id, board), Is.True);
            Assert.That(ring.DeadDrop?.Chute, Is.EqualTo(alternate == firstDrop ? secondDrop : firstDrop));
            for (var i = 0; i < ring.Count; i++)
            {
                var shipment = em.SpawnAttachedTo(null, map.GridCoords);
                em.EnsureComponent<WGTradeOriginComponent>(shipment).Run = "test";
                Sale(shipment, lead);
            }

            Assert.That(heat.Heat(lead), Is.EqualTo(before + 570_000).Within(0.001));
            Assert.That(heat.Warrant(lead), Is.Null);
            Assert.That(contracts.PostOffer("WGContractHollowLostTransit"), Is.Null);
            var hauler = ContractFlowTest.Largest(server,
                ContractFlowTest.Station(server, map, new Vector2(300, 0), "Hokkaido"));
            em.EnsureComponent<WGEncounterGridComponent>(hauler);
            EntityUid LoadFreight()
            {
                var cargo = em.SpawnAttachedTo("TradeGoodMedicalSupplies", new EntityCoordinates(hauler, 2.5f, 2.5f));
                var stamp = em.GetComponent<WGTradeOriginComponent>(cargo);
                stamp.Run = em.GetComponent<MetaDataComponent>(hauler).EntityName;
                stamp.Destination = central;
                return cargo;
            }

            var diverted = LoadFreight();
            var transit = contracts.PostOffer("WGContractHollowLostTransit")!;
            Assert.That(transit, Is.Not.Null);
            Assert.That(contracts.View(transit).Map?.Route, Has.Count.EqualTo(1), "The ledger's chart leaves out freight work (report 2617).");
            Assert.That(contracts.ForceAccept(lead, transit.Id, board), Is.True);
            var wrongRun = em.SpawnAttachedTo(null, map.GridCoords);
            em.EnsureComponent<WGTradeOriginComponent>(wrongRun).Run = "different";
            var defense = contracts.Get(transit.Opponent!.Value)!;
            Assert.That(defense.Prototype.Id, Is.EqualTo("WGContractGrailFreight"));
            Assert.That(contracts.Locked(first, defense, lead), Is.Not.Null);
            Assert.That(contracts.View(transit).Briefing, Does.Contain("posted a response"));
            Assert.That(contracts.View(defense).Briefing, Does.Contain("another player crew").And.Not.Contain("Alternate drop"));
            Assert.That(contracts.ForceAccept(partner, defense.Id, board), Is.True);
            Assert.That(contracts.View(transit).Briefing, Does.Contain("has taken the opposing assignment"));
            Sale(wrongRun, lead);
            Assert.That(heat.Warrant(lead)?.Description, Does.Contain("stolen freight"));
            Assert.That(transit.Delivered, Is.Zero, "A different run cannot fulfil this order");
            Sale(diverted, lead);
            Assert.That(transit.Status, Is.EqualTo(WGContractStatus.Completed));
            Assert.That(defense.Status, Is.EqualTo(WGContractStatus.Failed));
            Assert.That(contracts.Get(defense.Id), Is.Null);
            Assert.That(transit.WantedSigners, Is.Null, "The job cannot qualify itself for a bonus");
            Assert.That(heat.WantedByCustoms(lead), Is.True);
            Assert.That(heat.Warrant(partner), Is.Null);

            em.DeleteEntity(diverted);
            var unloaded = LoadFreight();
            lost = contracts.PostOffer("WGContractHollowLostTransit")!;
            Assert.That(contracts.ForceAccept(partner, lost.Id, board), Is.True);
            em.DeleteEntity(unloaded);
        });

        await pair.RunTicksSync(100);
        await server.WaitAssertion(() =>
        {
            Assert.That(lost.Status, Is.EqualTo(WGContractStatus.Void));
            Assert.That(contracts.Standing(second, "WGContractorHollow"), Is.EqualTo(50));

            // No inherited faction restriction or starting currency.
            var window = em.SpawnAttachedTo("WGHollowVendor", new EntityCoordinates(hollow, 4.5f, 3.5f));
            var store = em.GetComponent<StoreComponent>(window);
            Assert.That(store.Balance["Telecrystal"], Is.EqualTo(FixedPoint2.Zero));
            Assert.That(store.RefundAllowed, Is.False);
            var original = em.SpawnAttachedTo("VendingMachineSyndieContraband", new EntityCoordinates(hollow, 4.5f, 4.5f));
            var syndie = em.GetComponent<StoreComponent>(original);
            Assert.That(store.Categories, Is.EquivalentTo(syndie.Categories));
            var stores = em.System<StoreSystem>();
            var stock = stores.GetAvailableListings(partner, original, syndie).ToList();
            Assert.That(stock.Count, Is.GreaterThan(16));
            // Only this market sells the boarding tube. It rotates and needs standing like the rest.
            stock.Add(store.FullListingsCatalog.Single(l => l.ID == "WGHollowBoardingTube"));
            const string translator = "UplinkUndergroundCodespeakTranslatorImplanter";
            var implant = stores.GetAvailableListings(partner, window, store).Single(l => l.ID == translator);
            Assert.That(implant.OriginalCost["Telecrystal"], Is.EqualTo(FixedPoint2.New(10)));
            contracts.GrantStanding(first, "WGContractorHollow", 3500 - contracts.Standing(first, "WGContractorHollow"));
            Assert.That(stores.GetAvailableListings(lead, window, store).Select(l => l.ID),
                Is.EquivalentTo(stock.Where(l => Price(l) < 25 || contracts.InStock(l.ID)).Select(l => l.ID)));
            Assert.That(stores.GetAvailableListings(partner, window, store).Select(l => l.ID),
                Does.Contain("UplinkHeadsetEncryptionKey"));

            // Check every price band on the same machine as the customer's standing changes.
            static FixedPoint2 Price(ListingData listing) =>
                listing.OriginalCost.TryGetValue("Telecrystal", out var price) ? price : FixedPoint2.Zero;

            foreach (var (id, unlock) in new[] { ("WGExcelsior", 250), ("Bluefin", 750), ("Mudskipper", 1750), ("WGLurker", 3500) })
            {
                contracts.GrantStanding(second, "WGContractorHollow", unlock - 1 - contracts.Standing(second, "WGContractorHollow"));
                Assert.That(contracts.HullLocked(partner, id), Is.Not.Null, id);
                contracts.GrantStanding(second, "WGContractorHollow", 1);
                Assert.That(contracts.HullLocked(partner, id), Is.Null, id);
            }

            contracts.GrantStanding(second, "WGContractorHollow", 50 - contracts.Standing(second, "WGContractorHollow"));
            Assert.That(stock.Where(l => Price(l) >= 25).All(l => Enumerable.Range(0, 3)
                .Count(i => WGContractSystem.InStock(l.ID, TimeSpan.FromMinutes(i * 30))) == 2), Is.True);
            var points = 50;
            foreach (var (standing, ceiling) in new[] { (249, 15), (250, 25), (750, 40), (1750, 70), (3500, 0) })
            {
                contracts.GrantStanding(second, "WGContractorHollow", standing - points);
                points = standing;
                var available = stores.GetAvailableListings(partner, window, store).ToList();
                var expected = stock.Where(l => (ceiling == 0 || Price(l) < ceiling)
                    && (Price(l) < 25 || contracts.InStock(l.ID)));
                Assert.That(available.Select(l => (l.ID, Price(l))),
                    Is.EquivalentTo(expected.Select(l => (l.ID, Price(l)))), $"Standing {standing}");
                TestContext.Out.WriteLine($"Grail at {standing} standing: {available.Count} listings");
            }

            contracts.GrantStanding(second, "WGContractorHollow", 749 - points);
            Assert.That(em.GetComponent<AccessReaderComponent>(window).AccessLists, Is.Empty);

            // The Fixer must reject insufficient standing before taking any crystals.
            var fixer = em.SpawnAttachedTo("WGHollowFixer", new EntityCoordinates(hollow, 2.5f, 3.5f));
            var hands = em.System<SharedHandsSystem>();
            var chips = em.System<StackSystem>().SpawnMultiple("Telecrystal", 13, map.GridCoords).Single();
            hands.PickupOrDrop(partner, chips);
            Assert.That(hands.GetActiveItem(partner), Is.EqualTo(chips));
            void Order()
            {
                var request = new TraderActionEvent(fixer, partner, TraderAction.Hollow, "order");
                em.EventBus.RaiseLocalEvent(fixer, ref request);
                Assert.That(request.Handled, Is.True);
            }

            Order();
            Assert.That(em.GetComponent<StackComponent>(chips).Count, Is.EqualTo(13));
            contracts.GrantStanding(second, "WGContractorHollow", 1);
            Order();
            Assert.That(em.GetComponent<StackComponent>(chips).Count, Is.EqualTo(1));
            Order();
            Assert.That(em.GetComponent<StackComponent>(chips).Count, Is.EqualTo(1));

            var mara = em.SpawnAttachedTo("WGHollowBartender", new EntityCoordinates(hollow, 1.5f, 3.5f));
            void Ask(EntityUid contact, string argument)
            {
                var request = new TraderActionEvent(contact, partner, TraderAction.Hollow, argument);
                em.EventBus.RaiseLocalEvent(contact, ref request);
                Assert.That(request.Handled, Is.True);
            }

            var exclusive = contracts.PostOffer("WGContractHollowDeadLetter")!;
            Assert.That(contracts.Locked(second, exclusive, partner), Is.Not.Null);
            Assert.That(contracts.Locked(first, exclusive, lead), Is.Null);
            Ask(fixer, "rook");
            Ask(mara, "news");
            Ask(mara, "drop");
            Ask(fixer, "private");
            Ask(fixer, "private");
            var reserved = contracts.All.Single(c => c.ReservedFor == second.User
                && server.ProtoMan.Index(c.Prototype).Contractor == "WGContractorHollow");
            Assert.That(reserved.ReservedCharacter, Is.EqualTo(second.Character));
            Assert.That(contracts.State(lead, "Hollow", at: board).Offers.Any(v => v.Id == reserved.Id), Is.False);
            Assert.That(contracts.State(partner, "Hollow", at: board).Offers.Any(v => v.Id == reserved.Id), Is.True);
            Assert.That(contracts.TryAccept(lead, reserved.Id, board), Is.Not.Null);

            foreach (var (id, goods, count) in new (ProtoId<WGContractPrototype>, string, int)[]
                     {
                         ("WGContractHollowUnderCounter", "CombatMedipen", 2),
                         ("WGContractHollowBadChemistry", "WGHashBrick", 2),
                         ("WGContractHollowSecondHand", "ClothingHeadHatUtilityTsfmc", 1),
                     })
            {
                var supply = contracts.PostOffer(id)!;
                Assert.That(contracts.ForceAccept(lead, supply.Id, board), Is.True);
                var parcel = supply.Items.Single();
                if (goods == "ClothingHeadHatUtilityTsfmc")
                {
                    var substitute = em.SpawnAttachedTo("ClothingHeadHatHopcap", new EntityCoordinates(hollow, 2.5f, 3.5f));
                    contracts.FillParcel(parcel, substitute, lead);
                    Assert.That(contracts.Packed(supply, parcel).Single(), Is.Zero, "A printed HoP cap is not a marine's cap");
                }
                if (goods is "CombatMedipen" or "WGHashBrick")
                {
                    var solutions = em.System<SharedSolutionContainerSystem>();
                    var used = em.SpawnAttachedTo(goods, new EntityCoordinates(hollow, 2.5f, 3.5f));
                    var name = goods == "CombatMedipen" ? "pen" : "food";
                    Assert.That(solutions.TryGetSolution(used, name, out var solution, out _), Is.True);
                    solutions.SplitSolution(solution!.Value, goods == "CombatMedipen" ? 30 : 1);
                    contracts.FillParcel(parcel, used, lead);
                    Assert.That(contracts.Packed(supply, parcel).Single(), Is.Zero, goods);

                    var packed = em.SpawnAttachedTo(goods, new EntityCoordinates(hollow, 2.5f, 3.5f));
                    contracts.FillParcel(parcel, packed, lead);
                    Assert.That(contracts.Packed(supply, parcel).Single(), Is.EqualTo(1));
                    Assert.That(solutions.TryGetSolution(packed, name, out solution, out _), Is.True);
                    solutions.SplitSolution(solution!.Value, 1);
                    Assert.That(contracts.Packed(supply, parcel).Single(), Is.Zero, "Recheck contents after packing");
                }
                for (var i = 0; i < count; i++)
                {
                    Assert.That(supply.Status, Is.EqualTo(WGContractStatus.Active));
                    var good = em.SpawnAttachedTo(goods, new EntityCoordinates(hollow, 2.5f, 3.5f));
                    Assert.That(contracts.FillParcel(parcel, good, lead), Is.True);
                }

                Assert.That(supply.Status, Is.EqualTo(WGContractStatus.Completed));
            }

            Assert.That(contracts.PostOffer("WGContractHollowCourtesy"), Is.Null);
            transform.SetCoordinates(lead, new EntityCoordinates(central, 2.5f, 2.5f));
            handoff = contracts.PostOffer("WGContractHollowCourtesy")!;
            Assert.That(handoff, Is.Not.Null);
            Assert.That(contracts.TryAccept(partner, handoff.Id, board), Is.Null);
            transform.SetCoordinates(handoff.Items.Single(), new EntityCoordinates(central, 2.5f, 2.5f));
        });

        await pair.RunTicksSync(100);
        await server.WaitAssertion(() =>
        {
            Assert.That(handoff.Status, Is.EqualTo(WGContractStatus.Active), "Leaving the parcel on the floor is not a handoff");
            var hands = em.System<SharedHandsSystem>();
            foreach (var item in hands.EnumerateHeld(lead).ToList())
                hands.TryDrop(lead, item);
            hands.PickupOrDrop(lead, handoff.Items.Single());
            Assert.That(hands.IsHolding(lead, handoff.Items.Single()), Is.True);
        });
        await pair.RunTicksSync(100);
        await server.WaitAssertion(() => Assert.That(handoff.Status, Is.EqualTo(WGContractStatus.Completed)));

        await server.WaitAssertion(() =>
        {
            var offer = contracts.PostOffer("WGContractHollowManifest")!;
            var tc = TradeTestHelpers.StackOnMap(em, map.MapId, "Telecrystal");
            var owed = contracts.Owed(first);
            var otherOwed = contracts.Owed(second);
            var chute = em.SpawnAttachedTo("WGCargoChuteUnderground", new EntityCoordinates(hollow, 0.5f, 0.5f));
            transform.SetCoordinates(lead, new EntityCoordinates(hollow, 2.5f, 2.5f));
            var lobbies = SeedCrew(em.System<WGRoundSetupSystem>(), (first.User, lead), (second.User, partner));
            try
            {
                // Keep the lead at Senior with a regular run, and the partner at Contractor.
                Assert.That(contracts.Streak(first, "WGContractorHollow"), Is.GreaterThanOrEqualTo(3));
                Assert.That(contracts.ForceAccept(lead, offer.Id, board), Is.True);
                Assert.That(offer.Signatures, Is.EquivalentTo(new[] { first, second }));
                Assert.That(offer.WantedSigners, Is.EquivalentTo(new[] { first }));
                var before = heat.Heat(partner);
                for (var i = 0; i < offer.Count; i++)
                {
                    var item = em.SpawnAttachedTo(null, map.GridCoords);
                    em.EnsureComponent<WGTradeOriginComponent>(item).Run = "test";
                    em.EventBus.RaiseEvent(EventSource.Local, new WGTradeSaleEvent(hollow, chute, "test", 5000, partner, null, item));
                }

                Assert.That(offer.Status, Is.EqualTo(WGContractStatus.Completed));
                Assert.That(heat.Heat(partner), Is.EqualTo(before + 180_000).Within(0.001));
                var share = offer.Reward / 2;
                var leadShare = share + offer.Reward % 2;
                leadShare += (int) MathF.Round(leadShare * (0.16f + 0.08f));
                Assert.That(contracts.Owed(first) - owed, Is.EqualTo(leadShare + leadShare / 10));
                Assert.That(contracts.Owed(second) - otherOwed, Is.EqualTo(share + (int) MathF.Round(share * 0.08f)));
                Assert.That(TradeTestHelpers.StackOnMap(em, map.MapId, "Telecrystal") - tc, Is.EqualTo(9));
            }
            finally
            {
                lobbies.Remove(-1);
            }
        });

        // The same cargo can instead be recovered by a different crew for the Bench.
        WGContract seizure = default!, response = default!;
        await server.WaitAssertion(() =>
        {
            var carrier = ContractFlowTest.Largest(server,
                ContractFlowTest.Station(server, map, new Vector2(700, 0), "Sevastopol"));
            em.EnsureComponent<WGEncounterGridComponent>(carrier);
            var cargo = em.SpawnAttachedTo("TradeGoodMedicalSupplies", new EntityCoordinates(carrier, 2.5f, 2.5f));
            var stamp = em.GetComponent<WGTradeOriginComponent>(cargo);
            stamp.Run = em.GetComponent<MetaDataComponent>(carrier).EntityName;
            stamp.Destination = central;
            seizure = contracts.PostOffer("WGContractHollowLostTransit")!;
            Assert.That(contracts.ForceAccept(lead, seizure.Id, board), Is.True);
            response = contracts.Get(seizure.Opponent!.Value)!;
            Assert.That(contracts.ForceAccept(partner, response.Id, board), Is.True);
            transform.SetCoordinates(partner, new EntityCoordinates(central, 2.5f, 2.5f));
            transform.SetCoordinates(cargo, new EntityCoordinates(central, 2.5f, 2.5f));
        });
        await pair.RunTicksSync(100);
        try
        {
            await server.WaitAssertion(() =>
            {
                Assert.That(response.Status, Is.EqualTo(WGContractStatus.Completed));
                Assert.That(seizure.Status, Is.EqualTo(WGContractStatus.Failed));
                Assert.That(contracts.Get(seizure.Id), Is.Null);
                Assert.That(contracts.Get(response.Id), Is.Null);
                var before = heat.Heat(partner);
                heat.RecordAbsentSigner(second.User, 5000);
                Assert.That(heat.Heat(partner), Is.EqualTo(before + 5000).Within(0.001));

                // Report 2551: the outlaws give up while a responder has the evidence, wherever that is.
                var hands = em.System<SharedHandsSystem>();
                foreach (var held in new[] { true, false })
                {
                    transform.SetCoordinates(lead, new EntityCoordinates(hollow, 2.5f, 2.5f));
                    var recorders = contracts.PostOffer("WGContractHollowBlackBox")!;
                    Assert.That(contracts.ForceAccept(lead, recorders.Id, board), Is.True);
                    var intercept = contracts.Get(recorders.Opponent!.Value)!;
                    Assert.That(contracts.ForceAccept(partner, intercept.Id, board), Is.True);
                    foreach (var item in hands.EnumerateHeld(partner).ToList())
                        hands.TryDrop(partner, item);
                    if (held)
                    {
                        transform.SetCoordinates(recorders.Items[0], em.GetComponent<TransformComponent>(partner).Coordinates);
                        hands.PickupOrDrop(partner, recorders.Items[0]);
                        Assert.That(hands.IsHolding(partner, recorders.Items[0]), Is.True);
                    }

                    var owed = contracts.Owed(second);
                    Assert.That(contracts.TryAbandon(first, recorders.Id), Is.True);
                    Assert.That(intercept.Status, Is.EqualTo(held ? WGContractStatus.Completed : WGContractStatus.Void));
                    Assert.That(contracts.Owed(second) > owed, Is.EqualTo(held));
                    if (held)
                        Assert.That(contracts.Owed(second) - owed, Is.GreaterThanOrEqualTo(intercept.Reward), "The pay should be full");
                }

                // A witness sees the encrypted case away from the Grail. Abandoning cannot erase the evidence.
                transform.SetCoordinates(partner, new EntityCoordinates(hollow, 2.5f, 2.5f));
                foreach (var item in hands.EnumerateHeld(partner).ToList())
                    hands.TryDrop(partner, item);
                var theft = contracts.PostOffer("WGContractHollowDoubleBook")!;
                Assert.That(contracts.ForceAccept(partner, theft.Id, board), Is.True);
                var dataCase = theft.Items.First();
                if (!hands.IsHolding(partner, dataCase))
                    hands.PickupOrDrop(partner, dataCase);
                Assert.That(hands.IsHolding(partner, dataCase), Is.True);
                transform.SetCoordinates(lead, new EntityCoordinates(central, 2.5f, 2.5f));
                transform.SetCoordinates(partner, new EntityCoordinates(central, 1.5f, 2.5f));
                before = heat.Heat(partner);
                var reputation = contracts.Standing(second, "WGContractorMMC");
                Assert.That(contracts.TryAbandon(second, theft.Id), Is.True);
                Assert.That(theft.Witnessed, Is.True);
                Assert.That(contracts.Standing(second, "WGContractorMMC"), Is.EqualTo(reputation - 25));
                Assert.That(heat.Heat(partner), Is.EqualTo(before + 200_000).Within(0.001));
            });
        }
        finally
        {
            await PoolManager.WaitUntil(server, () => contracts.SavesComplete);
        }

        // A crate still aboard its hauler was never stolen, so the Bench pays nothing for it when the outlaws quit.
        EntityUid freighter = default;
        await server.WaitPost(() =>
        {
            freighter = TradeTestWorld.Grid(em, map, new Vector2(1100, 0), "Test hauler", 2);
            em.EnsureComponent<WGEncounterGridComponent>(freighter);
        });
        foreach (var aboard in new[] { true, false })
        {
            // A two-handed crate frees the hands on the next tick.
            await pair.RunTicksSync(5);
            await server.WaitAssertion(() =>
            {
                var hands = em.System<SharedHandsSystem>();
                var cargo = em.SpawnAttachedTo("TradeGoodFabric", new EntityCoordinates(freighter, 0.5f, 0.5f));
                var stamp = em.EnsureComponent<WGTradeOriginComponent>(cargo);
                stamp.Run = em.GetComponent<MetaDataComponent>(freighter).EntityName;
                stamp.Destination = central;
                var raid = contracts.PostOffer("WGContractHollowLostTransit")!;
                Assert.That(raid.FreightCarrier, Is.EqualTo(freighter));
                Assert.That(contracts.ForceAccept(lead, raid.Id, board), Is.True);
                var secure = contracts.Get(raid.Opponent!.Value)!;
                Assert.That(contracts.ForceAccept(partner, secure.Id, board), Is.True);
                foreach (var item in hands.EnumerateHeld(partner).ToList())
                    hands.TryDrop(partner, item);
                var spot = aboard ? new EntityCoordinates(freighter, 0.5f, 0.5f) : new EntityCoordinates(hollow, 2.5f, 2.5f);
                transform.SetCoordinates(partner, spot);
                transform.SetCoordinates(cargo, spot);
                hands.PickupOrDrop(partner, cargo);
                Assert.That(hands.IsHolding(partner, cargo), Is.True);

                var owed = contracts.Owed(second);
                Assert.That(contracts.TryAbandon(first, raid.Id), Is.True);
                Assert.That(secure.Status, Is.EqualTo(aboard ? WGContractStatus.Void : WGContractStatus.Completed));
                Assert.That(contracts.Owed(second) > owed, Is.EqualTo(!aboard));
                em.DeleteEntity(cargo);
            });
        }
        await PoolManager.WaitUntil(server, () => contracts.SavesComplete);

        // The victim penalty and Rook's loss are separate, ordered database writes.
        var db = server.ResolveDependency<Content.Server.Database.IServerDbManager>();
        foreach (var client in new[] { "WGContractorMMC", "WGContractorHollow" })
        {
            var points = contracts.Standing(second, client);
            Assert.That(await ContractReputationTest.Stored(pair, db, second, client, points), Is.EqualTo(points), client);
        }

        // Spare keys needs both original chips, even with a store-bought key already at the Grail.
        WGContract keys = default!;
        var drop = new EntityCoordinates(hollow, 2.5f, 2.5f);
        await server.WaitAssertion(() =>
        {
            transform.SetCoordinates(lead, drop);
            keys = contracts.PostOffer("WGContractHollowInsideJob")!;
            var crew = SeedCrew(em.System<WGRoundSetupSystem>(), (first.User, lead), (second.User, partner));
            try
            {
                transform.SetCoordinates(partner, drop);
                contracts.GrantStanding(second, "WGContractorHollow", 249 - contracts.Standing(second, "WGContractorHollow"));
                Assert.That(contracts.Locked(second, keys, partner), Is.Not.Null, "Tier 3 needs 250 standing to sign");
                Assert.That(contracts.ForceAccept(lead, keys.Id, board), Is.True);
                Assert.That(keys.Signatures, Is.EquivalentTo(new[] { first, second }), "Only the signer needs the standing");
                LeaveCrew(em, crew, second.User);
                Assert.That(keys.Signatures, Is.EquivalentTo(new[] { first }), "A crewmate who left without helping is off the job");
            }
            finally
            {
                crew.Remove(-1);
            }
            Assert.That(keys.WreckGrid, Is.Not.Null);
            Assert.That(keys.Items, Has.Count.EqualTo(2));
            foreach (var key in keys.Items)
            {
                Assert.That(em.GetComponent<MetaDataComponent>(key).EntityPrototype!.ID, Is.EqualTo("WGContractMMCKey"));
                Assert.That(em.GetComponent<TransformComponent>(key).GridUid, Is.EqualTo(keys.WreckGrid));
            }
            response = contracts.Get(keys.Opponent!.Value)!;
            Assert.That(response.Prototype.ToString(), Is.EqualTo("WGContractGrailIntercept"));
            em.SpawnAttachedTo("EncryptionKeySyndie", drop);
            transform.SetCoordinates(keys.Items[0], drop);
        });
        await pair.RunTicksSync(100);
        await server.WaitAssertion(() =>
        {
            Assert.That(keys.Delivered, Is.EqualTo(1));
            Assert.That(keys.Status, Is.EqualTo(WGContractStatus.Active));
            Assert.That(keys.DeadDrop, Is.Not.Null);
            transform.SetCoordinates(keys.Items[1], em.GetComponent<TransformComponent>(keys.DeadDrop!.Value.Chute).Coordinates);
        });
        await pair.RunTicksSync(100);
        await server.WaitAssertion(() =>
        {
            Assert.That(keys.Status, Is.EqualTo(WGContractStatus.Completed));
            Assert.That(contracts.Get(response.Id), Is.Null);
        });
        await PoolManager.WaitUntil(server, () => contracts.SavesComplete);
        await server.RemoveAllDummySessions();
        await pair.CleanReturnAsync();
    }

    /// <summary>A private NPC target pays through the contract once, without posting a second warrant.</summary>
    [Test]
    public async Task PrivateBountySettlement()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var central = ContractFlowTest.Station(server, map, Vector2.Zero, "Frontier");
            em.SpawnAttachedTo("WGContractBoard", new EntityCoordinates(ContractFlowTest.Largest(server, central), 3.5f, 2.5f));
            var port = ContractFlowTest.Station(server, map, new Vector2(19000, 0), "Underground");
            var grid = ContractFlowTest.Largest(server, port);
            var board = em.SpawnAttachedTo("WGContractBoardHollow", new EntityCoordinates(grid, 3.5f, 2.5f));
            var mob = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, 2.5f, 2.5f));
            var minds = em.System<SharedMindSystem>();
            var mind = minds.CreateMind(pair.Player!.UserId, "Bounty Hunter");
            minds.TransferTo(mind.Owner, mob);
            em.System<SharedRoleSystem>().MindAddJobRole(mind.Owner, silent: true, jobPrototype: SharedGameTicker.FallbackOverflowJob);

            var contracts = em.System<WGContractSystem>();
            var holder = contracts.HolderOf(mob)!.Value;
            Assert.That(contracts.BoardStation(), Is.EqualTo(central));
            Assert.That(contracts.StationOf("Underground"), Is.EqualTo(port));
            Assert.That(contracts.ContractorHomes(), Does.ContainKey("WGContractorHollow"));
            // A station can acquire its final map name after contractors have already looked it up.
            var stations = em.System<StationSystem>();
            var name = em.GetComponent<MetaDataComponent>(port).EntityName;
            stations.RenameStation(port, "Temporary name", loud: false);
            Assert.That(contracts.ContractorHomes(), Does.Not.ContainKey("WGContractorHollow"));
            stations.RenameStation(port, name, loud: false);
            Assert.That(contracts.ContractorHomes()["WGContractorHollow"], Is.EqualTo(port));
            // Reports 2587 and 2595: the Bench protects only ships that leave Judges alone, and has such work in reach of new signers.
            var guarded = server.ProtoMan.EnumeratePrototypes<WGContractPrototype>()
                .Where(t => t.Response != null && t.Objective is WGContractBounty).ToList();
            Assert.That(guarded.SelectMany(t => ((WGContractBounty) t.Objective).Encounters).Where(e => contracts.FiresOnJudges(e)), Is.Empty);
            Assert.That(guarded.Any(t => t.Tier <= 2 && t.Weight > 0), Is.True);
            foreach (var hostile in new ProtoId<WGEncounterPrototype>[] { "WGContractTargetWarlord", "WGContractTargetSmugglerConvoy" })
                Assert.That(contracts.FiresOnJudges(hostile), Is.True, hostile.Id);

            var bounty = contracts.PostOffer("WGContractHollowBadDebt");
            Assert.That(bounty, Is.Not.Null, "Bad Debt needs a clear bounty site in the test sector.");
            bounty!.Deposit = 0;
            Assert.That(contracts.View(bounty).Briefing, Does.Contain("Other players"));
            Assert.That(contracts.TryAccept(mob, bounty.Id, board), Is.Null);
            Assert.That(contracts.Get(bounty.Opponent!.Value)!.Prototype.Id, Is.EqualTo("WGContractGrailProtect"));
            contracts.RenameCharacter(holder, "Renamed Hunter");
            holder = contracts.HolderOf(mob)!.Value;
            Assert.That(holder.Character, Is.EqualTo("Renamed Hunter"));
            Assert.That(bounty.Signatures, Does.Contain(holder));
            var encounter = bounty.EncounterEntity!.Value;
            Assert.That(em.HasComponent<WGEncounterBountyComponent>(encounter), Is.False);
            var encounters = em.System<WGEncounterSystem>();
            encounters.Resolve(encounter, WGEncounterResolution.Destroyed);
            encounters.Resolve(encounter, WGEncounterResolution.Destroyed);
            Assert.That(bounty.Status, Is.EqualTo(WGContractStatus.Completed));
            Assert.That(contracts.Standing(holder, "WGContractorHollow"), Is.EqualTo(100));
            Assert.That(contracts.Standing(holder, "WGContractorCaelMarshals"), Is.Zero);
            var newcomer = server.ProtoMan.Index<WGContractStandingPrototype>("WGContractStanding").NewcomerPay;
            Assert.That(contracts.Owed(holder), Is.EqualTo(bounty.Reward + (int) MathF.Round(bounty.Reward * newcomer)));
            Assert.That(TradeTestHelpers.StackOnMap(em, map.MapId, "Telecrystal"), Is.EqualTo(6));
        });
        await pair.CleanReturnAsync();
    }

    /// <summary>Insert membership for one tick without launching a separate ship scenario.</summary>
    internal static IDictionary SeedCrew(WGRoundSetupSystem setup, params (NetUserId User, EntityUid Body)[] crew)
    {
        var type = typeof(WGRoundSetupSystem);
        var lobbies = (IDictionary) type.GetField("_lobbies", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(setup)!;
        var lobby = Activator.CreateInstance(type.GetNestedType("Lobby", BindingFlags.NonPublic)!)!;
        lobbies.Add(-1, lobby);
        foreach (var (user, body) in crew)
            JoinCrew(lobbies, user, body);
        return lobbies;
    }

    /// <summary>Puts a player who is in the round into the seeded crew, with the mind they joined with if it matters.</summary>
    internal static void JoinCrew(IDictionary lobbies, NetUserId user, EntityUid body, EntityUid? mind = null)
    {
        var member = Activator.CreateInstance(typeof(WGRoundSetupSystem).GetNestedType("Member", BindingFlags.NonPublic)!)!;
        member.GetType().GetField("Spawned")!.SetValue(member, true);
        member.GetType().GetField("Body")!.SetValue(member, (EntityUid?) body);
        member.GetType().GetField("Mind")!.SetValue(member, mind);
        Members(lobbies).Add(user, member);
    }

    /// <summary>A player leaves the seeded crew by their own choice.</summary>
    internal static void LeaveCrew(IEntityManager em, IDictionary lobbies, NetUserId user)
    {
        var left = new WGCrewLeftEvent(user, em.System<WGRoundSetupSystem>().CrewIdOf(user)!.Value);
        KickFromCrew(lobbies, user);
        em.EventBus.RaiseEvent(EventSource.Local, ref left);
    }

    /// <summary>Takes a player out of the seeded crew without their choosing it.</summary>
    internal static void KickFromCrew(IDictionary lobbies, NetUserId user) => Members(lobbies).Remove(user);

    private static IDictionary Members(IDictionary lobbies)
    {
        var lobby = lobbies[-1]!;
        return (IDictionary) lobby.GetType().GetField("Members")!.GetValue(lobby)!;
    }
}
