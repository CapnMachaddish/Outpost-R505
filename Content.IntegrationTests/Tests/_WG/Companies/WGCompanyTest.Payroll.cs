using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Content.Server._WG.Companies;
using Content.Server._WG.Contracts;
using Content.Shared._WG.Contracts;
using Content.Server.Afk;
using Content.Server._WG.Encounters.Systems;
using Content.Server.GameTicking;
using Content.Server.Preferences.Managers;
using Content.Server.Radio;
using Content.Server.Voting.Managers;
using Content.Shared._WG.Companies;
using Content.Shared.CCVar;
using Content.Shared.Cargo;
using Content.Shared.Cargo.BUI;
using Content.Shared.Cargo.Events;
using Content.Shared.Mind;
using Content.Shared.Preferences;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._WG.Companies;

public sealed partial class WGCompanyTest
{
    /// <summary>Wages for played hours, shared shortfalls, and the company's cut of bounties.</summary>
    [Test]
    public async Task PayrollPaysPlayedHoursAndTakesCuts()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true });
        var server = pair.Server;
        var em = server.EntMan;
        var companies = server.System<WGCompanySystem>();
        var ticker = server.System<GameTicker>();
        var preferences = server.ResolveDependency<IServerPreferencesManager>();
        var owner = pair.Player!;
        var preset = ticker.Preset;
        var autoVote = server.CfgMan.GetCVar(CCVars.AutoVoteEnabled);
        var original = (HumanoidCharacterProfile) preferences.GetPreferences(owner.UserId).SelectedCharacter;
        var slot = preferences.GetPreferences(owner.UserId).SelectedCharacterIndex;
        var spawnedSlots = (Dictionary<NetUserId, int>) typeof(WGCompanySystem)
            .GetField("_spawnedSlots", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(companies)!;
        var spawnedMinds = (Dictionary<NetUserId, EntityUid>) typeof(WGCompanySystem)
            .GetField("_spawnedMinds", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(companies)!;
        var nextSample = typeof(WGCompanySystem).GetField("_nextSample", BindingFlags.Instance | BindingFlags.NonPublic)!;
        await server.WaitPost(() =>
        {
            // The test samples by hand; the system's own timer would add a minute at a random point.
            nextSample.SetValue(companies, TimeSpan.MaxValue);
            server.CfgMan.SetCVar(CCVars.AutoVoteEnabled, false);
            foreach (var vote in server.ResolveDependency<IVoteManager>().ActiveVotes.ToArray())
                vote.Cancel();
        });
        var worker = (await server.AddDummySessions(1)).Single();
        int? id = null;
        try
        {
            await WaitFor(() => companies.Loaded && worker.Status == SessionStatus.InGame && preferences.HavePreferencesLoaded(worker));
            await server.WaitPost(() =>
            {
                preferences.SetProfile(owner.UserId, slot, original.WithName("Ada Owner").WithBankBalance(10000)).Wait();
                var prefs = preferences.GetPreferences(worker.UserId);
                preferences.SetProfile(worker.UserId, prefs.SelectedCharacterIndex,
                    ((HumanoidCharacterProfile) prefs.SelectedCharacter).WithName("Dee Worker").WithBankBalance(0)).Wait();
                ticker.SetGamePreset("Sandbox");
                ticker.StartRound(force: true);
            });
            var map = await pair.CreateTestMap();

            await RequestAs(owner, new(WGCompanyAction.Create) { Name = "Payday Works", Tag = "PAY" });
            await server.WaitPost(() => id = companies.FindCompany("PAY"));
            Assert.That(id, Is.Not.Null);
            await RequestAs(owner, new(WGCompanyAction.Deposit) { CompanyId = id!.Value, Amount = 1000 });
            await RequestAs(owner, new(WGCompanyAction.Invite) { CompanyId = id.Value, TargetUser = worker.UserId });
            await RequestAs(worker, new(WGCompanyAction.AcceptInvite) { CompanyId = id.Value });
            var recruitRank = 0;
            await server.WaitPost(() => recruitRank = RankIds(id.Value).Last());
            await RequestAs(owner, new(WGCompanyAction.UpsertRank)
            {
                CompanyId = id.Value, RankId = recruitRank, Name = "Recruit", BaseJob = "Contractor", Wage = 300,
            });

            // Lobby time never counts; only a living body spawned from the member character does.
            await server.WaitPost(() => companies.SamplePayroll(WGCompanyPolicy.PayrollHourSeconds));
            await server.WaitAssertion(() =>
            {
                Assert.That(companies.GetBalance(id.Value), Is.EqualTo(1000));
                Assert.That(companies.CutFor(worker, 1000), Is.Zero, "No cut from someone who never spawned the member character.");
            });
            var workerBody = EntityUid.Invalid;
            var workerMind = EntityUid.Invalid;
            await server.WaitPost(() =>
            {
                ticker.PlayerJoinGame(worker, silent: true);
                var body = workerBody = em.SpawnAttachedTo("MobHuman", map.GridCoords);
                var minds = server.System<SharedMindSystem>();
                workerMind = minds.CreateMind(worker.UserId, "Dee Worker");
                minds.TransferTo(workerMind, body);
                spawnedSlots[worker.UserId] = preferences.GetPreferences(worker.UserId).SelectedCharacterIndex;
                spawnedMinds[worker.UserId] = workerMind;
                // Dummy sessions send no input, so mark the worker active.
                server.ResolveDependency<IAfkManager>().PlayerDidAction(worker);
            });
            await pair.RunTicksSync(5);

            await server.WaitPost(() => companies.SamplePayroll(WGCompanyPolicy.PayrollHourSeconds - 60));
            await server.WaitAssertion(() => Assert.That(companies.GetBalance(id.Value), Is.EqualTo(1000), "No wage before a full hour."));
            await server.WaitPost(() => companies.SamplePayroll(60));
            await server.WaitAssertion(() =>
            {
                Assert.That(companies.GetBalance(id.Value), Is.EqualTo(700));
                Assert.That(WorkerBank(), Is.EqualTo(300));
            });

            // A ghost role takes a new mind, and that body is no part of the company: no wage or cut for it.
            await server.WaitPost(() =>
            {
                var minds = server.System<SharedMindSystem>();
                minds.TransferTo(minds.CreateMind(worker.UserId, "ADS unit"), em.SpawnAttachedTo("MobHuman", map.GridCoords));
            });
            await pair.RunTicksSync(5);
            await server.WaitPost(() => companies.SamplePayroll(WGCompanyPolicy.PayrollHourSeconds));
            await server.WaitAssertion(() =>
            {
                Assert.That(worker.AttachedEntity, Is.Not.EqualTo(workerBody));
                Assert.That(companies.GetBalance(id.Value), Is.EqualTo(700), "A ghost role drew a company wage.");
                Assert.That(WorkerBank(), Is.EqualTo(300), "A ghost role drew a company wage.");
                Assert.That(companies.CutFor(worker, 1000), Is.Zero, "The company took a cut of a ghost role's earnings.");
            });
            await server.WaitPost(() =>
            {
                var minds = server.System<SharedMindSystem>();
                minds.SetUserId(workerMind, worker.UserId);
                minds.TransferTo(workerMind, workerBody);
            });
            await pair.RunTicksSync(5);

            await RequestAs(owner, new(WGCompanyAction.UpsertRank)
            {
                CompanyId = id.Value, RankId = recruitRank, Name = "Recruit", BaseJob = "Contractor", Wage = 1000,
            });
            await server.WaitPost(() => companies.SamplePayroll(WGCompanyPolicy.PayrollHourSeconds));
            await server.WaitAssertion(() =>
            {
                Assert.That(companies.GetBalance(id.Value), Is.EqualTo(0), "A short account pays out what it has.");
                Assert.That(WorkerBank(), Is.EqualTo(1000), "70% of the 1000 wage.");
            });

            await server.WaitPost(() =>
            {
                Assert.That(server.System<WGEncounterBountySystem>().Deposit(worker, 1000), Is.True);
                Assert.That(companies.CutFor(owner, 0), Is.EqualTo(0));
            });
            await server.WaitAssertion(() =>
            {
                Assert.That(companies.GetBalance(id.Value), Is.EqualTo(100), "The default 10% cut goes to the company.");
                Assert.That(WorkerBank(), Is.EqualTo(1900));
            });

            // The owner pays a member directly from the account.
            var workerProfile = 0;
            await server.WaitPost(() => workerProfile = MemberProfiles(id.Value).Single(profile => profile != MemberProfiles(id.Value).First()));
            await RequestAs(owner, new(WGCompanyAction.Pay) { CompanyId = id.Value, Target = workerProfile, Amount = 40, Description = "Good work" });
            await server.WaitAssertion(() =>
            {
                Assert.That(companies.GetBalance(id.Value), Is.EqualTo(60));
                Assert.That(WorkerBank(), Is.EqualTo(1940));
            });
            await server.WaitPost(() => companies.AdminAdjust(id.Value, 40, "Test", "restore"));

            // A completed contract pays the company its cut of the earnings, but none of the returned deposit. The newbie
            // playtime is off, so the newcomer's bonus doesn't add to the pay.
            var newbieHours = 0f;
            await server.WaitPost(() =>
            {
                newbieHours = server.CfgMan.GetCVar(Content.Shared._WG.Newbie.WGNewbieCVars.Hours);
                server.CfgMan.SetCVar(Content.Shared._WG.Newbie.WGNewbieCVars.Hours, 0f);
                var contracts = server.System<WGContractSystem>();
                em.EnsureComponent<Content.Shared._NF.Bank.Components.BankAccountComponent>(workerBody);
                var contract = new WGContract
                {
                    Id = 9001, Prototype = "WGContractSevDataInbound", Status = WGContractStatus.Active,
                    Reward = 1000, Deposit = 200, User = worker.UserId, Character = "Dee Worker",
                };
                var live = (IDictionary<int, WGContract>) typeof(WGContractSystem)
                    .GetField("_contracts", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(contracts)!;
                live[contract.Id] = contract;
                typeof(WGContractSystem).GetMethod("Complete", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .Invoke(contracts, new object[] { contract });
                Assert.That(contract.Status, Is.EqualTo(WGContractStatus.Completed));
                var holder = new WGContractHolder(worker.UserId, "Dee Worker");
                Assert.That(contracts.MobOf(holder), Is.Not.Null, "The worker is not playing the contract's character.");
                Assert.That(contracts.Owed(holder), Is.Zero, "The contract pay was owed instead of paid.");
            });
            await server.WaitAssertion(() =>
            {
                Assert.That(companies.GetBalance(id.Value), Is.EqualTo(200), "The company took no cut of the contract pay.");
                Assert.That(WorkerBank(), Is.EqualTo(3040), "900 of the pay after the cut, plus the 200 deposit.");
            });
            await server.WaitPost(() => server.CfgMan.SetCVar(Content.Shared._WG.Newbie.WGNewbieCVars.Hours, newbieHours));

            // The sale console shows a member the payout after the company's cut, and the cut beside it.
            await server.WaitAssertion(() =>
            {
                var pallet = em.SpawnAttachedTo("CargoPalletSell", map.GridCoords);
                var palletXform = em.GetComponent<TransformComponent>(pallet);
                if (!palletXform.Anchored)
                    em.System<SharedTransformSystem>().AnchorEntity((pallet, palletXform));
                var console = em.SpawnAttachedTo("ComputerPalletConsole", map.GridCoords);
                var good = em.SpawnAttachedTo("SheetSteel", map.GridCoords);
                em.EventBus.RaiseLocalEvent(console, new CargoPalletAppraiseMessage { Actor = workerBody });
                Assert.That(em.System<SharedUserInterfaceSystem>().TryGetUiState<CargoPalletConsoleInterfaceState>(console,
                    CargoPalletConsoleUiKey.Sale, out var quote), Is.True);
                Assert.That(quote!.WgCompanyCut, Is.GreaterThan(0));
                Assert.That(quote.WgCompanyCut, Is.EqualTo(companies.CutFor(worker, quote.Appraisal + quote.WgCompanyCut)));
                em.DeleteEntity(good);
                em.DeleteEntity(console);
                em.DeleteEntity(pallet);
            });

            await RequestAs(owner, new(WGCompanyAction.SetCut) { CompanyId = id.Value, Amount = 0 });
            await server.WaitPost(() => Assert.That(server.System<WGEncounterBountySystem>().Deposit(worker, 500), Is.True));
            await server.WaitAssertion(() =>
            {
                Assert.That(companies.GetBalance(id.Value), Is.EqualTo(200), "No cut at 0%.");
                Assert.That(WorkerBank(), Is.EqualTo(3540));
            });
            await server.WaitAssertion(() =>
            {
                var report = new RoundEndTextAppendEvent();
                em.EventBus.RaiseEvent(EventSource.Local, report);
                Assert.That(report.Text, Does.Contain("Payday Works"));
                Assert.That(report.Text, Does.Contain("Wages paid 1000, payments 40, cuts earned 200, deposits 1000"), report.Text);
                Assert.That(report.Text, Does.Contain("1 member played 2"), report.Text);
            });

            // The command channel opens for a rank with Command radio and closes when the rank loses it.
            var synced = false;
            foreach (var permissions in new[] { WGCompanyPermissions.None, WGCompanyPermissions.CommandRadio, WGCompanyPermissions.None })
            {
                await RequestAs(owner, new(WGCompanyAction.UpsertRank)
                {
                    CompanyId = id.Value, RankId = recruitRank, Name = "Recruit", BaseJob = "Contractor", Permissions = permissions,
                });
                var command = permissions == WGCompanyPermissions.CommandRadio;

                // The rank counts at once, before the radios are next handed out.
                if (synced)
                    await server.WaitAssertion(() => AssertCommandTraffic(workerBody, command));
                await pair.RunTicksSync(pair.SecondsToTicks(1.5f));
                synced = true;
                await server.WaitAssertion(() =>
                {
                    var heard = em.GetComponent<ActiveRadioComponent>(workerBody).Channels;
                    Assert.That(heard.Contains(WGCompanySystem.CompanyChannel), Is.True, "Every member hears the company channel.");
                    Assert.That(heard.Contains(WGCompanySystem.CompanyCommandChannel), Is.EqualTo(command));
                    Assert.That(em.GetComponent<WGCompanyRadioComponent>(workerBody).Command, Is.EqualTo(command), "The player's channel list follows the rank.");
                    AssertCommandTraffic(workerBody, command);
                });
            }
        }
        finally
        {
            if (id is { } left)
                await server.WaitPost(() => companies.AdminDisband(left));
            await Run(() => companies.Flush());
            await server.WaitPost(() =>
            {
                ticker.RestartRound();
                ticker.SetGamePreset(preset);
                preferences.SetProfile(owner.UserId, slot, original).Wait();
            });
            await server.RemoveAllDummySessions();
            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(CCVars.AutoVoteEnabled, autoVote);
                nextSample.SetValue(companies, TimeSpan.Zero);
            });
        }
        await pair.RunTicksSync(2);
        await pair.CleanReturnAsync();

        void AssertCommandTraffic(EntityUid body, bool command)
        {
            var radio = server.ProtoMan.Index<RadioChannelPrototype>(WGCompanySystem.CompanyCommandChannel);
            var send = new RadioSendAttemptEvent(radio, body, radio.Frequency);
            em.EventBus.RaiseEvent(EventSource.Local, ref send);
            Assert.That(send.Cancelled, Is.EqualTo(!command), "Only a command rank speaks on the command channel.");
            var receive = new RadioReceiveAttemptEvent(radio, body, body);
            em.EventBus.RaiseEvent(EventSource.Local, ref receive);
            Assert.That(receive.Cancelled, Is.EqualTo(!command), "Only a command rank hears the command channel.");
        }

        int WorkerBank() => ((HumanoidCharacterProfile) preferences.GetPreferences(worker.UserId).SelectedCharacter).BankBalance;

        IEnumerable<int> MemberProfiles(int company)
        {
            var field = typeof(WGCompanySystem).GetField("_companies", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var entry = ((System.Collections.IDictionary) field.GetValue(companies)!)[company]!;
            var owner = (int) entry.GetType().GetField("Owner")!.GetValue(entry)!;
            var members = (System.Collections.IDictionary) entry.GetType().GetField("Members")!.GetValue(entry)!;
            yield return owner;
            foreach (int profile in members.Keys)
            {
                if (profile != owner)
                    yield return profile;
            }
        }

        IEnumerable<int> RankIds(int company)
        {
            var field = typeof(WGCompanySystem).GetField("_companies", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var entry = ((System.Collections.IDictionary) field.GetValue(companies)!)[company]!;
            var ranks = (System.Collections.IEnumerable) entry.GetType().GetField("Ranks")!.GetValue(entry)!;
            foreach (var rank in ranks)
                yield return (int) rank.GetType().GetField("Id")!.GetValue(rank)!;
        }

        async Task RequestAs(ICommonSession player, WGCompanyRequest request)
        {
            await pair.RunTicksSync(pair.SecondsToTicks(0.25f));
            await Run(() => companies.HandleRequest(request, player));
            await Run(() => companies.Flush());
        }

        async Task Run(System.Func<Task> start)
        {
            Task task = null;
            await server.WaitPost(() => task = start());
            for (var i = 0; i < 600 && !task.IsCompleted; i++)
            {
                await pair.RunTicksSync(1);
                await Task.Delay(5);
            }
            Assert.That(task.IsCompleted, Is.True, "Server task timed out.");
            await task;
        }

        async Task WaitFor(System.Func<bool> condition)
        {
            var done = false;
            for (var i = 0; i < 600 && !done; i++)
            {
                await server.WaitPost(() => done = condition());
                if (!done)
                {
                    await pair.RunTicksSync(1);
                    await Task.Delay(10);
                }
            }
            Assert.That(done, Is.True);
        }
    }
}
