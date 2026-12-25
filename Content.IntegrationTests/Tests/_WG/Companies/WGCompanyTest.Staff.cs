using System;
using System.Linq;
using System.Threading.Tasks;
using Content.Client._WG.Companies;
using Content.Server._WG.Companies;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
using Content.Shared._WG.Companies;
using Content.Shared.Preferences;
using Robust.Shared.Enums;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._WG.Companies;

public sealed partial class WGCompanyTest
{
    /// <summary>
    /// A locked company whose characters were all deleted can't be unlocked, since the next reload would disband it with
    /// its money.
    /// </summary>
    [Test]
    public async Task AnEmptiedCompanyStaysLocked()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true });
        var server = pair.Server;
        var companies = server.System<WGCompanySystem>();
        var preferences = server.ResolveDependency<IServerPreferencesManager>();
        var db = server.ResolveDependency<IServerDbManager>();
        var founder = (await server.AddDummySessions(1)).Single();
        var user = founder.UserId;
        int? id = null;
        try
        {
            await RunUntil(() => companies.Loaded && founder.Status == SessionStatus.InGame && preferences.HavePreferencesLoaded(founder));
            var slot = 0;
            await server.WaitPost(() =>
            {
                var prefs = preferences.GetPreferences(user);
                slot = prefs.SelectedCharacterIndex;
                preferences.SetProfile(user, slot,
                    ((HumanoidCharacterProfile) prefs.SelectedCharacter).WithName("Dee Founder").WithBankBalance(5000)).Wait();
            });
            await Run(() => companies.HandleRequest(new(WGCompanyAction.Create) { Name = "Empty Halls", Tag = "HALL" }, founder));
            await server.WaitPost(() => id = companies.ListCompanies().Single().Id);
            await pair.RunTicksSync(pair.SecondsToTicks(0.5f));
            await Run(() => companies.HandleRequest(new(WGCompanyAction.Deposit) { CompanyId = id!.Value, Amount = 1000 }, founder));
            await Run(() => companies.Flush());

            Assert.That(await Staff(() => companies.StaffLock(id!.Value, true, "Under review.", "Test")), Is.EqualTo(WGCompanyStaffOutcome.Done));
            Assert.That(await Staff(() => companies.StaffLock(id!.Value, false, "", "Test")), Is.EqualTo(WGCompanyStaffOutcome.Done));
            await Run(() => companies.StaffLock(id!.Value, true, "Under review.", "Test"));

            // Deleted during the round, so the company in memory still lists its member.
            var stored = await Staff(() => db.GetPlayerPreferencesAsync(user, default));
            await Run(() => db.SaveCharacterSlotAsync(user, null, slot));
            await Run(() => db.SaveCharacterSlotAsync(user, stored!.Characters[slot], slot));
            Assert.That(await Staff(() => companies.StaffLock(id!.Value, false, "", "Test")), Is.EqualTo(WGCompanyStaffOutcome.Empty));

            await Run(() => companies.Reload());
            Assert.That(await Staff(() => companies.StaffLock(id!.Value, false, "", "Test")), Is.EqualTo(WGCompanyStaffOutcome.Empty));
            await Run(() => companies.Reload());
            await server.WaitAssertion(() =>
            {
                Assert.That(companies.IsFrozen(id!.Value), Is.True);
                Assert.That(companies.GetBalance(id!.Value), Is.EqualTo(1000));
            });
        }
        finally
        {
            if (id is { } left)
                await server.WaitPost(() => companies.AdminDisband(left));
            await Run(() => companies.Flush());
            await server.RemoveAllDummySessions();
        }
        await pair.CleanReturnAsync();

        async Task<T> Staff<T>(Func<Task<T>> start)
        {
            Task<T> task = null;
            await Run(() => task = start());
            return await task;
        }

        // Server tasks continue on the server thread, so they only finish while ticks run.
        async Task Run(Func<Task> start)
        {
            Task task = null;
            await server.WaitPost(() => task = start());
            await RunUntil(() => task.IsCompleted);
            await task;
        }

        async Task RunUntil(Func<bool> condition)
        {
            var done = false;
            for (var i = 0; i < 600 && !done; i++)
            {
                await server.WaitPost(() => done = condition());
                if (done)
                    break;
                await pair.RunTicksSync(1);
                await Task.Delay(5);
            }
            Assert.That(done, Is.True, "Timed out.");
        }
    }

    /// <summary>What the panel can do to a company: warn, lock, pay members online and offline, and delete.</summary>
    [Test]
    public async Task StaffWarnLockPayOutAndDelete()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true });
        var server = pair.Server;
        var companies = server.System<WGCompanySystem>();
        var client = pair.Client.System<WGCompanyClientSystem>();
        var preferences = server.ResolveDependency<IServerPreferencesManager>();
        var db = server.ResolveDependency<IServerDbManager>();
        var owner = pair.Player!;
        var original = (HumanoidCharacterProfile) preferences.GetPreferences(owner.UserId).SelectedCharacter;
        var slot = preferences.GetPreferences(owner.UserId).SelectedCharacterIndex;
        var member = (await server.AddDummySessions(1)).Single();
        var memberUser = member.UserId;
        int? id = null;
        try
        {
            await WaitFor(() => companies.Loaded && member.Status == SessionStatus.InGame && preferences.HavePreferencesLoaded(member));
            var memberSlot = 0;
            await server.WaitPost(() =>
            {
                preferences.SetProfile(owner.UserId, slot, original.WithName("Ada Owner").WithBankBalance(10000)).Wait();
                var prefs = preferences.GetPreferences(memberUser);
                memberSlot = prefs.SelectedCharacterIndex;
                preferences.SetProfile(memberUser, memberSlot,
                    ((HumanoidCharacterProfile) prefs.SelectedCharacter).WithName("Bo Member").WithBankBalance(0)).Wait();
            });
            var own = (await Request(new(WGCompanyAction.Create) { Name = "Audited Works", Tag = "AUD" })).Own!;
            id = own.Id;
            await Request(new(WGCompanyAction.Deposit) { CompanyId = own.Id, Amount = 1000 });
            await Request(new(WGCompanyAction.Invite) { CompanyId = own.Id, TargetUser = memberUser });
            await Run(() => companies.HandleRequest(new(WGCompanyAction.AcceptInvite) { CompanyId = own.Id }, member));
            var state = await Request(new(WGCompanyAction.Refresh));
            var bo = state.Own!.Members.Single(entry => entry.Name == "Bo Member").Profile;

            // A warning stays until the owner acknowledges it, over a reload too.
            Assert.That(await Staff(() => companies.StaffWarn(own.Id, "   ", "Test")), Is.EqualTo(WGCompanyStaffOutcome.Invalid));
            Assert.That(await Staff(() => companies.StaffWarn(own.Id, "Change that name.", "Test")), Is.EqualTo(WGCompanyStaffOutcome.Done));
            await Run(() => companies.Reload());
            state = await Request(new(WGCompanyAction.Refresh));
            var notice = state.Own!.Notices.Single();
            Assert.That(notice.Text, Is.EqualTo("Change that name."));
            await Run(() => companies.HandleRequest(new(WGCompanyAction.AcknowledgeNotice) { CompanyId = own.Id, Target = notice.Id }, member));
            state = await Request(new(WGCompanyAction.Refresh));
            Assert.That(state.Own!.Notices, Has.Length.EqualTo(1), "Only the owner acknowledges a warning.");
            state = await Request(new(WGCompanyAction.AcknowledgeNotice) { CompanyId = own.Id, Target = notice.Id });
            Assert.That(state.Own!.Notices, Is.Empty);

            // The console command gives no reason, so an older lock's must not show.
            await Staff(() => companies.StaffLock(own.Id, true, "Settled long ago.", "Test"));
            await Staff(() => companies.StaffLock(own.Id, false, "", "Test"));
            await pair.WaitCommand($"companyfreeze {own.Id} true");
            await WaitFor(() => companies.IsFrozen(own.Id) == true);
            state = await Request(new(WGCompanyAction.Refresh));
            Assert.That(state.Own!.Notices.Single().Text, Is.Not.EqualTo("Settled long ago."));
            await pair.WaitCommand($"companyfreeze {own.Id} false");
            await WaitFor(() => companies.IsFrozen(own.Id) == false);

            // A lock stops money and changes, and says why.
            Assert.That(await Staff(() => companies.StaffLock(own.Id, true, "Under review.", "Test")), Is.EqualTo(WGCompanyStaffOutcome.Done));
            await Request(new(WGCompanyAction.Withdraw) { CompanyId = own.Id, Amount = 100 });
            await Request(new(WGCompanyAction.Kick) { CompanyId = own.Id, Target = bo });
            state = await Request(new(WGCompanyAction.Disband) { CompanyId = own.Id });
            Assert.Multiple(() =>
            {
                Assert.That(state.Own, Is.Not.Null, "A locked company can't be disbanded.");
                Assert.That(state.Own!.Balance, Is.EqualTo(1000));
                Assert.That(state.Own.Members, Has.Length.EqualTo(2));
                Assert.That(state.Own.Notices.Single().Kind, Is.EqualTo(WGCompanyNoticeKind.Lock));
            });

            // Payouts work while locked, and never take more than the account holds.
            var payout = new[] { new WGCompanyStaffPayout(bo, 300) };
            Assert.That((await Staff(() => companies.StaffDisburse(own.Id, payout, 701, "Too much", "Test"))).Outcome,
                Is.EqualTo(WGCompanyStaffOutcome.Overdraw));
            Assert.That((await Staff(() => companies.StaffDisburse(own.Id, payout, long.MaxValue, "Too much", "Test"))).Outcome,
                Is.EqualTo(WGCompanyStaffOutcome.Overdraw));
            Assert.That((await Staff(() => companies.StaffDisburse(own.Id, new[] { new WGCompanyStaffPayout(-1, 5) }, 0, "Nobody", "Test"))).Outcome,
                Is.EqualTo(WGCompanyStaffOutcome.NotMember));
            Assert.That((await Staff(() => companies.StaffDisburse(own.Id, payout, 200, "Settling up", "Test"))).Outcome,
                Is.EqualTo(WGCompanyStaffOutcome.Done));
            await server.WaitAssertion(() =>
            {
                Assert.That(companies.GetBalance(own.Id), Is.EqualTo(500));
                Assert.That(((HumanoidCharacterProfile) preferences.GetPreferences(memberUser).Characters[memberSlot]).BankBalance, Is.EqualTo(300));
            });

            // Someone offline is paid too.
            await server.RemoveAllDummySessions();
            await pair.RunTicksSync(5);
            Assert.That((await Staff(() => companies.StaffDisburse(own.Id, payout, 0, "Settling up", "Test"))).Outcome,
                Is.EqualTo(WGCompanyStaffOutcome.Done));
            var stored = await Staff(() => db.GetPlayerPreferencesAsync(memberUser, default));
            Assert.That(((HumanoidCharacterProfile) stored!.Characters[memberSlot]).BankBalance, Is.EqualTo(600));
            await Run(() => companies.Reload());
            await server.WaitAssertion(() => Assert.That(companies.GetBalance(own.Id), Is.EqualTo(200), "The balance is saved."));

            // Two payouts at once to someone offline both land.
            var small = new[] { new WGCompanyStaffPayout(bo, 50) };
            var both = await Staff(() => Task.WhenAll(companies.StaffDisburse(own.Id, small, 0, "First", "Test"),
                companies.StaffDisburse(own.Id, small, 0, "Second", "Test")));
            Assert.That(both.Select(result => result.Outcome), Is.All.EqualTo(WGCompanyStaffOutcome.Done));
            stored = await Staff(() => db.GetPlayerPreferencesAsync(memberUser, default));
            Assert.That(((HumanoidCharacterProfile) stored!.Characters[memberSlot]).BankBalance, Is.EqualTo(700));

            // A payment that isn't saved leaves the account alone: the slot no longer holds the member's character.
            var held = await Staff(() => db.GetProfileIdsAsync(memberUser.UserId));
            Assert.That(held[memberSlot], Is.EqualTo(bo));
            await Run(() => db.SaveCharacterSlotAsync(memberUser, null, memberSlot));
            await Run(() => db.SaveCharacterSlotAsync(memberUser, stored.Characters[memberSlot], memberSlot));
            Assert.That((await Staff(() => companies.StaffDisburse(own.Id, small, 0, "Replaced", "Test"))).Outcome,
                Is.EqualTo(WGCompanyStaffOutcome.Unpaid));
            stored = await Staff(() => db.GetPlayerPreferencesAsync(memberUser, default));
            Assert.That(((HumanoidCharacterProfile) stored!.Characters[memberSlot]).BankBalance, Is.EqualTo(700));
            await Run(() => companies.Reload());
            await server.WaitAssertion(() => Assert.That(companies.GetBalance(own.Id), Is.EqualTo(100)));

            Assert.That(await Staff(() => companies.StaffDisband(own.Id, false, "Closed", "Test")), Is.EqualTo(WGCompanyStaffOutcome.HasBalance));
            Assert.That(await Staff(() => companies.StaffDisband(own.Id, true, "Closed", "Test")), Is.EqualTo(WGCompanyStaffOutcome.Done));
            await Run(() => companies.Reload());
            await server.WaitAssertion(() => Assert.That(companies.ListCompanies(), Is.Empty));
            id = null;
        }
        finally
        {
            if (id is { } left)
                await server.WaitPost(() => companies.AdminDisband(left));
            await Run(() => companies.Flush());
            await server.WaitPost(() => preferences.SetProfile(owner.UserId, slot, original).Wait());
            await server.RemoveAllDummySessions();
        }
        await pair.CleanReturnAsync();

        async Task<WGCompanyState> Request(WGCompanyRequest request)
        {
            await pair.RunTicksSync(pair.SecondsToTicks(0.25f));
            await pair.Client.WaitPost(() => client.Send(request));
            await pair.RunTicksSync(pair.SecondsToTicks(0.5f));
            await Run(() => companies.Flush());
            await pair.RunTicksSync(5);
            WGCompanyState result = null;
            await pair.Client.WaitPost(() => result = client.State);
            Assert.That(result, Is.Not.Null);
            return result;
        }

        async Task<T> Staff<T>(Func<Task<T>> start)
        {
            Task<T> task = null;
            await Run(() => task = start());
            return await task;
        }

        // Server tasks continue on the server thread, so they only finish while ticks run.
        async Task Run(Func<Task> start)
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

        async Task WaitFor(Func<bool> condition)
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
