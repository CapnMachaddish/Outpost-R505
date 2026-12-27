#nullable enable
using System;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests._WG.Contracts;
using Content.Server._WG.Contracts;
using Content.Server._WG.RoundSetup;
using Content.Server._WG.TradeGoods;
using Content.Server._WG.TradeGoods.Systems;
using Content.Server._WG.WolfChem.Narcotics;
using Content.Shared._WG.Contracts;
using Content.Shared._WG.TradeGoods;
using Content.Shared.GameTicking;
using Content.Shared.Mind;
using Content.Shared.Roles;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._WG.Underground;

/// <summary>Reports 2478 and 2497: who one signature on Rook's ledger takes on, and whom its heat can and can't reach.</summary>
[TestFixture]
[TestOf(typeof(WGContractSystem))]
public sealed class HollowCrewTest
{
    private const string Rook = "WGContractorHollow";

    [Test]
    public async Task OneSignatureCoversTheCrew()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;
        var contracts = em.System<WGContractSystem>();
        var heat = em.System<WGNarcoticHeatSystem>();
        var guests = await server.AddDummySessions(5);
        var prefs = server.ResolveDependency<Content.Server.Preferences.Managers.IServerPreferencesManager>();
        await PoolManager.WaitUntil(server, () => guests.All(prefs.HavePreferencesLoaded));

        await server.WaitAssertion(() =>
        {
            var central = ContractFlowTest.Largest(server, ContractFlowTest.Station(server, map, Vector2.Zero, "Frontier"));
            em.SpawnAttachedTo("WGContractBoard", new EntityCoordinates(central, 3.5f, 2.5f));
            var hollow = ContractFlowTest.Largest(server, ContractFlowTest.Station(server, map, new Vector2(19000, 0), "Underground"));
            var board = em.SpawnAttachedTo("WGContractBoardHollow", new EntityCoordinates(hollow, 3.5f, 2.5f));
            var chute = em.SpawnAttachedTo("WGCargoChuteUnderground", new EntityCoordinates(hollow, 0.5f, 0.5f));

            (EntityUid Mob, WGContractHolder Who) Player(NetUserId user, string name, EntityUid grid, string job)
            {
                var mob = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(grid, 2.5f, 2.5f));
                var minds = em.System<SharedMindSystem>();
                var mind = minds.CreateMind(user, name);
                minds.TransferTo(mind.Owner, mob);
                em.System<SharedRoleSystem>().MindAddJobRole(mind.Owner, silent: true, jobPrototype: job);
                return (mob, contracts.HolderOf(mob)!.Value);
            }

            string vagrant = SharedGameTicker.FallbackOverflowJob;
            var lead = Player(pair.Player!.UserId, "Captain", hollow, vagrant);
            // None of the others are at the ledger.
            var idle = Player(guests[0].UserId, "Idler", central, vagrant);
            var leaver = Player(guests[1].UserId, "Leaver", central, vagrant);
            // Report 2469: a Mercenary has no employer either.
            var worker = Player(guests[2].UserId, "Worker", central, "Mercenary");
            var officer = Player(guests[3].UserId, "Officer", central, "SecurityGuard");
            var late = Player(guests[4].UserId, "Latecomer", central, vagrant);
            Assert.That(contracts.IsIndependent(worker.Mob), Is.True);
            Assert.That(contracts.IsIndependent(officer.Mob), Is.False);

            var lobbies = HollowTest.SeedCrew(em.System<WGRoundSetupSystem>(), (lead.Who.User, lead.Mob), (idle.Who.User, idle.Mob),
                (leaver.Who.User, leaver.Mob), (worker.Who.User, worker.Mob), (officer.Who.User, officer.Mob));
            try
            {
                var job = contracts.PostOffer("WGContractHollowNoQuestions")!;
                var offer = contracts.State(lead.Mob, "Hollow", at: board).Offers.Single(v => v.Id == job.Id);
                Assert.That(offer.PayCrew, Is.EqualTo(4), "The offer doesn't show the crew's pay.");
                Assert.That(offer.Briefing, Does.Contain("whole crew").And.Contain("the heat").And.Contain("Idler").And.Contain("Worker"),
                    "The offer doesn't say who takes the heat.");
                Assert.That(offer.Briefing, Does.Contain("Not included: Officer"));

                Assert.That(contracts.TryAccept(lead.Mob, job.Id, board), Is.Null);
                Assert.That(job.Signatures, Is.EquivalentTo(new[] { lead.Who, idle.Who, leaver.Who, worker.Who }));

                // Joining later brings neither pay nor heat, and leaving before taking part gets out of both.
                var minds = em.System<SharedMindSystem>();
                var lateMind = minds.GetMind(late.Mob)!.Value;
                HollowTest.JoinCrew(lobbies, late.Who.User, late.Mob, lateMind);
                HollowTest.LeaveCrew(em, lobbies, leaver.Who.User);
                job.Involved.Add(worker.Who);
                HollowTest.LeaveCrew(em, lobbies, worker.Who.User);
                Assert.That(job.Signatures, Is.EquivalentTo(new[] { lead.Who, idle.Who, worker.Who }));
                Assert.That(contracts.State(late.Mob, pda: true).Active, Is.Empty);

                // A lead can't leave a crewmate who did nothing with the heat of a job that never pays.
                job.CrimeStarted = true;
                Assert.That(contracts.TryAbandon(lead.Who, job.Id), Is.True);
                Assert.That(heat.Heat(lead.Mob), Is.Positive);
                Assert.That(heat.Heat(worker.Mob), Is.Positive);
                foreach (var spared in new[] { idle, leaver, officer, late })
                    Assert.That(heat.Heat(spared.Mob), Is.Zero, spared.Who.Character);

                // The latecomer is in a new body, as after cloning or borging, and the one they joined with is gone.
                var body = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(central, 2.5f, 2.5f));
                minds.TransferTo(lateMind, body);
                em.DeleteEntity(late.Mob);
                late.Mob = body;
                Assert.That(contracts.HolderOf(late.Mob), Is.EqualTo(late.Who));

                // A finished job pays and heats everyone on it, wherever they were.
                var freight = contracts.PostOffer("WGContractHollowManifest")!;
                Assert.That(contracts.ForceAccept(lead.Mob, freight.Id, board), Is.True);
                Assert.That(freight.Signatures, Is.EquivalentTo(new[] { lead.Who, idle.Who, late.Who }));

                // The lead can't shed anyone before the pay, by kicking them or by leaving.
                HollowTest.KickFromCrew(lobbies, idle.Who.User);
                HollowTest.LeaveCrew(em, lobbies, lead.Who.User);
                Assert.That(freight.Signatures, Is.EquivalentTo(new[] { lead.Who, idle.Who, late.Who }));
                for (var i = 0; i < freight.Count; i++)
                {
                    var crate = em.SpawnAttachedTo(null, map.GridCoords);
                    em.EnsureComponent<WGTradeOriginComponent>(crate).Run = "test";
                    em.EventBus.RaiseEvent(EventSource.Local, new WGTradeSaleEvent(hollow, chute, "test", 5000, lead.Mob, null, crate));
                }

                Assert.That(freight.Status, Is.EqualTo(WGContractStatus.Completed));
                foreach (var paid in new[] { idle, late })
                {
                    Assert.That(contracts.Owed(paid.Who), Is.Positive, paid.Who.Character);
                    Assert.That(contracts.Standing(paid.Who, Rook), Is.Positive, paid.Who.Character);
                    Assert.That(heat.Heat(paid.Mob), Is.EqualTo(180_000).Within(0.001), paid.Who.Character);
                }

                foreach (var other in new[] { officer, leaver })
                {
                    Assert.That(contracts.Owed(other.Who), Is.Zero, other.Who.Character);
                    Assert.That(contracts.Standing(other.Who, Rook), Is.Zero, other.Who.Character);
                    Assert.That(heat.Heat(other.Mob), Is.Zero, other.Who.Character);
                }

                // Someone else's signature doesn't get a crewmate round the wait to repeat a job.
                HollowTest.JoinCrew(lobbies, lead.Who.User, lead.Mob);
                HollowTest.JoinCrew(lobbies, idle.Who.User, idle.Mob);
                var again = contracts.PostOffer("WGContractHollowNoQuestions")!;
                var terms = contracts.State(late.Mob, "Hollow", at: board).Offers.Single(v => v.Id == again.Id).Briefing;
                Assert.That(terms[terms.IndexOf("Not included:", StringComparison.Ordinal)..], Does.Contain("Captain").And.Contain("Idler"));
                Assert.That(contracts.ForceAccept(late.Mob, again.Id, board), Is.True);
                Assert.That(again.Signatures, Is.EquivalentTo(new[] { late.Who }));
            }
            finally
            {
                lobbies.Remove(-1);
            }
        });

        await PoolManager.WaitUntil(server, () => contracts.SavesComplete);
        await server.RemoveAllDummySessions();
        await pair.CleanReturnAsync();
    }
}
