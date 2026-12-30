using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Client._WG.FactionLock;
using Content.Client.Players.PlayTimeTracking;
using Content.Server._WG.Companies;
using Content.Server._WG.FactionLock;
using Content.Server._WG.RoundSetup;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Events;
using Content.Server.Preferences.Managers;
using Content.Server.Station.Components;
using Content.Server.Station.Events;
using Content.Server.Station.Systems;
using Content.Server.Voting.Managers;
using Content.Shared._WG.Companies;
using Content.Shared._WG.ExamineCard;
using Content.Shared._WG.FactionLock;
using Content.Shared._WG.ShipAccess;
using Content.Shared.CCVar;
using Content.Shared.Preferences;
using Content.Shared.Radio.Components;
using Content.Shared.Roles;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.FactionLock;

[TestFixture]
[TestOf(typeof(WGFactionLockSystem))]
public sealed class WGFactionLockTest
{
    [Test]
    public async Task FactionLockBindsCharacterAndSuspendsCompanyOnFactionSpawn()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true });
        var server = pair.Server;
        var em = server.EntMan;
        var locks = server.System<WGFactionLockSystem>();
        var companies = server.System<WGCompanySystem>();
        var clientLocks = pair.Client.System<WGFactionLockClientSystem>();
        var clientReqs = pair.Client.ResolveDependency<JobRequirementsManager>();
        var clientProtos = pair.Client.ResolveDependency<IPrototypeManager>();
        var ticker = server.System<GameTicker>();
        var preferences = server.ResolveDependency<IServerPreferencesManager>();
        var player = pair.Player!;
        var preset = ticker.Preset;
        var autoVote = server.CfgMan.GetCVar(CCVars.AutoVoteEnabled);
        var timers = server.CfgMan.GetCVar(CCVars.GameRoleTimers);
        var slot = preferences.GetPreferences(player.UserId).SelectedCharacterIndex;
        var original = (HumanoidCharacterProfile) preferences.GetPreferences(player.UserId).SelectedCharacter;
        int? companyId = null;
        try
        {
            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(CCVars.AutoVoteEnabled, false);
                server.CfgMan.SetCVar(CCVars.GameRoleTimers, false);
                Assert.That(locks.IsJobAllowed(player.UserId, "Godfather"), Is.False);
                Assert.That(locks.IsJobAllowed(player.UserId, "Fugitive"), Is.False);
                Assert.That(locks.IsLockableFaction("WGUnderground"), Is.False);
                server.CfgMan.SetCVar(WGFactionLockCVars.Record, true);
                foreach (var vote in server.ResolveDependency<IVoteManager>().ActiveVotes.ToArray())
                    vote.Cancel();
                preferences.SetProfile(player.UserId, slot, original.WithName("Vex Lock").WithBankBalance(200000)).Wait();
            });
            for (var i = 0; i < 300 && !companies.Loaded; i++)
                await pair.RunTicksSync(1);
            await locks.Flush();

            // The client asks for its company on joining, and a second request right after that is dropped.
            await pair.RunTicksSync(pair.SecondsToTicks(0.3f));

            // Put the character in a player company first so we can also verify suspension on faction spawn.
            await server.WaitPost(() => companies.HandleRequest(new WGCompanyRequest(WGCompanyAction.Create)
            {
                Name = "Vagrant Only Co",
                Tag = "VAG",
            }, player).Wait());
            await companies.Flush();
            await server.WaitPost(() => companyId = companies.CompanyIdOf(player));
            Assert.That(companyId, Is.Not.Null);

            // Start the round and spawn the character as a TSF Deputy (locked faction, non-Vagrant).
            EntityUid station = EntityUid.Invalid;
            await server.WaitPost(() =>
            {
                ticker.SetGamePreset("Sandbox");
                ticker.StartRound(force: true);
                var jobs = server.System<StationJobsSystem>();
                var setup = server.System<WGRoundSetupSystem>();
                var query = em.EntityQueryEnumerator<StationJobsComponent, StationSpawningComponent>();
                while (query.MoveNext(out var candidate, out _, out _))
                {
                    if (!setup.IsStandardStation(candidate))
                        continue;
                    jobs.TrySetJobSlot(candidate, "Deputy", 4, createSlot: true);
                    station = candidate;
                    break;
                }
            });
            Assert.That(station, Is.Not.EqualTo(EntityUid.Invalid));

            await server.WaitPost(() => ticker.MakeJoinGame(player, station, "Deputy"));
            await pair.RunTicksSync(pair.SecondsToTicks(1.5f));
            await locks.Flush();

            // 1. Verify character is locked to TSF on server and client, can still take TSF and civilian jobs,
            //    and is blocked from other locked factions.
            await server.WaitAssertion(() =>
            {
                Assert.That(locks.GetLock(player.UserId, slot), Is.EqualTo("TSF"));

                AssertJobAllowed(server, player, "Cadet", true);
                AssertJobAllowed(server, player, "TsfCivilian", true);
                AssertJobAllowed(server, player, "Contractor", true);
                AssertJobAllowed(server, player, "MMCEmployee", false);
                AssertJobAllowed(server, player, "MdMedic", true);
                AssertJobAllowed(server, player, "SecurityGuard", true);
                AssertJobAllowed(server, player, "CCServiceWorker", true);
                AssertJobAllowed(server, player, "StationRepresentative", false);
                AssertJobAllowed(server, player, "DirectorOfCare", false);

                AssertJobAllowed(server, player, "Pirate", false);
                AssertJobAllowed(server, player, "VGInfanteer", false);
                AssertJobAllowed(server, player, "WGAsfColonist", false);
                AssertJobAllowed(server, player, "Fugitive", false);

                var candidates = new List<ProtoId<JobPrototype>> { "Cadet", "Contractor", "MMCEmployee", "Pirate", "VGInfanteer" };
                var candEv = new StationJobsGetCandidatesEvent(player.UserId, candidates);
                em.EventBus.RaiseEvent(EventSource.Local, ref candEv);
                Assert.That(candidates.Select(j => j.Id), Is.EquivalentTo(new[] { "Cadet", "Contractor" }));

                var disallowed = new HashSet<ProtoId<JobPrototype>>();
                var disEv = new GetDisallowedJobsEvent(player, disallowed);
                em.EventBus.RaiseEvent(EventSource.Local, ref disEv);
                Assert.That(disallowed.Contains("Pirate"), Is.True);
                Assert.That(disallowed.Contains("Contractor"), Is.False);
                Assert.That(disallowed.Contains("MMCEmployee"), Is.True);
                Assert.That(disallowed.Contains("Cadet"), Is.False);
                Assert.That(disallowed.Contains("StationRepresentative"), Is.True);
            });

            await pair.Client.WaitAssertion(() =>
            {
                Assert.That(clientLocks.Locks.GetValueOrDefault(slot), Is.EqualTo("TSF"));
                Assert.That(clientReqs.IsAllowed(clientProtos.Index<JobPrototype>("Pirate"), null, out var reason), Is.False);
                Assert.That(reason, Is.Not.Null);
                Assert.That(clientReqs.IsAllowed(clientProtos.Index<JobPrototype>("Contractor"), null, out _), Is.True);
                Assert.That(clientReqs.IsAllowed(clientProtos.Index<JobPrototype>("MMCEmployee"), null, out _), Is.False);
                Assert.That(clientReqs.IsAllowed(clientProtos.Index<JobPrototype>("Cadet"), null, out _), Is.True);
            });

            var db = server.ResolveDependency<IServerDbManager>();
            Assert.That((await db.GetCharacterFactionLocksAsync(player.UserId.UserId)).Single(e => e.Slot == slot).Faction,
                Is.EqualTo("TSF"), "The spawn's lock is saved.");

            // 2. Verify player company perks are fully suspended while spawned as TSF Deputy.
            await server.WaitAssertion(() =>
            {
                Assert.That(companies.CompanyIdOf(player), Is.EqualTo(companyId), "Membership remains intact in DB.");
                var body = player.AttachedEntity!.Value;
                var shipKeys = server.System<WGShipAccessSystem>();
                Assert.That(shipKeys.TryGetCard(body, out var card), Is.True);
                Assert.That(em.HasComponent<WGCompanyIdComponent>(card), Is.False, "Faction ID must not carry company examine.");
                Assert.That(em.HasComponent<WGCompanyRankIconComponent>(card), Is.False, "Faction ID must not carry company rank icon.");

                var examine = new ExamineCardEvent();
                companies.FillExamineCard(body, examine);
                Assert.That(examine.Company, Is.Null);
                Assert.That(examine.CompanyRank, Is.Null);

                Assert.That(em.HasComponent<WGCompanyRadioComponent>(body), Is.False, "Faction spawn must not receive :4 company comms.");
                if (em.TryGetComponent<IntrinsicRadioTransmitterComponent>(body, out var transmitter))
                    Assert.That(transmitter.Channels.Contains(WGCompanySystem.CompanyChannel), Is.False);

                Assert.That(companies.CutFor(player, 1000), Is.EqualTo(0), "Faction earnings must not be cut by player company.");
            });

            // Company money and the company as seen by other systems (phone chat, cargo zones) are closed to a faction character.
            long? balance = null;
            await server.WaitPost(() =>
            {
                balance = companies.GetBalance(companyId!.Value);
                companies.HandleRequest(new WGCompanyRequest(WGCompanyAction.Deposit) { CompanyId = companyId.Value, Amount = 1000 }, player).Wait();
            });
            await companies.Flush();
            await server.WaitAssertion(() =>
            {
                Assert.That(companies.GetBalance(companyId!.Value), Is.EqualTo(balance), "A faction character can't deposit into the company.");
                Assert.That(companies.ActiveCompanyIdOf(player), Is.Null, "Other systems see no company for a faction character.");
            });

            // 3. Verify admin reset clears the lock on server and client.
            await server.WaitPost(() => locks.SetLockAsync(player.UserId, slot, null).Wait());
            await pair.RunTicksSync(5);
            Assert.That((await db.GetCharacterFactionLocksAsync(player.UserId.UserId)).Single(e => e.Slot == slot).Faction,
                Is.Null, "The reset is saved.");
            await server.WaitAssertion(() =>
            {
                Assert.That(locks.GetLock(player.UserId, slot), Is.Null);
                AssertJobAllowed(server, player, "Pirate", true);
            });
            await pair.Client.WaitAssertion(() =>
            {
                Assert.That(clientLocks.Locks.ContainsKey(slot), Is.False);
                Assert.That(clientReqs.IsAllowed(clientProtos.Index<JobPrototype>("Pirate"), null, out _), Is.True);
            });
        }
        finally
        {
            await server.WaitPost(() =>
            {
                locks.SetLockAsync(player.UserId, slot, null).Wait();
                if (companyId != null)
                    companies.AdminDisband(companyId.Value);
            });
            await companies.Flush();
            await locks.Flush();
            await server.WaitPost(() => preferences.SetProfile(player.UserId, slot, original).Wait());
            await server.WaitPost(() =>
            {
                ticker.RestartRound();
                // A null preset is restored too: Sandbox left on the pair starts later lobby tests with its rule.
                ticker.SetGamePreset(preset);
                server.CfgMan.SetCVar(CCVars.GameRoleTimers, timers);
                server.CfgMan.SetCVar(WGFactionLockCVars.Record, false);
                server.CfgMan.SetCVar(CCVars.AutoVoteEnabled, autoVote);
            });
            await companies.Flush();
            await locks.Flush();
        }
        await pair.RunTicksSync(2);
        await pair.CleanReturnAsync();
    }

    private static void AssertJobAllowed(Robust.UnitTesting.RobustIntegrationTest.ServerIntegrationInstance server,
        Robust.Shared.Player.ICommonSession player, string jobId, bool expected)
    {
        var ev = new IsJobAllowedEvent(player, new ProtoId<JobPrototype>(jobId));
        server.EntMan.EventBus.RaiseEvent(EventSource.Local, ref ev);
        Assert.That(!ev.Cancelled, Is.EqualTo(expected), $"Job {jobId} expected allowed={expected}.");
    }
}
