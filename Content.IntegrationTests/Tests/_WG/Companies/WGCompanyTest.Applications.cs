using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Content.Client._WG.Companies;
using Content.Server._WG.Companies;
using Content.Server.Preferences.Managers;
using Content.Shared._WG.Companies;
using Content.Shared.Preferences;
using Content.Shared.StatusIcon;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._WG.Companies;

public sealed partial class WGCompanyTest
{
    /// <summary>Applications with a rank and message, open access, rank loadouts and job icon presets.</summary>
    [Test]
    public async Task ApplicationsOpenAccessAndLoadouts()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true });
        var server = pair.Server;
        var em = server.EntMan;
        var companies = server.System<WGCompanySystem>();
        var client = pair.Client.System<WGCompanyClientSystem>();
        var preferences = server.ResolveDependency<IServerPreferencesManager>();
        var prototypes = server.ResolveDependency<IPrototypeManager>();
        var owner = pair.Player!;
        var original = (HumanoidCharacterProfile) preferences.GetPreferences(owner.UserId).SelectedCharacter;
        var slot = preferences.GetPreferences(owner.UserId).SelectedCharacterIndex;
        var players = await server.AddDummySessions(2);
        var applicant = players[0];
        var walkIn = players[1];
        int? id = null;
        try
        {
            await WaitFor(() => companies.Loaded && players.All(player => player.Status == SessionStatus.InGame &&
                preferences.HavePreferencesLoaded(player)));
            await server.WaitPost(() =>
            {
                preferences.SetProfile(owner.UserId, slot, original.WithName("Ada Owner").WithBankBalance(100000)).Wait();
                foreach (var (player, name) in new[] { (applicant, "Bea Applicant"), (walkIn, "Cal Walkin") })
                {
                    var prefs = preferences.GetPreferences(player.UserId);
                    preferences.SetProfile(player.UserId, prefs.SelectedCharacterIndex,
                        ((HumanoidCharacterProfile) prefs.SelectedCharacter).WithName(name).WithBankBalance(100000)).Wait();
                }
            });
            // Creating needs enough hours played and the fee from the founder's bank.
            await server.WaitPost(() => server.CfgMan.SetCVar(WGCompanyCVars.CreateHours, 100000));
            var state = await Request(new(WGCompanyAction.Create) { Name = "Open Door Freight", Tag = "DOOR" });
            Assert.That(state.Own, Is.Null, "Too few hours played.");
            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(WGCompanyCVars.CreateHours, 0);
                server.CfgMan.SetCVar(WGCompanyCVars.CreateFee, 20000);
            });
            state = await Request(new(WGCompanyAction.Create) { Name = "Open Door Freight", Tag = "DOOR" });
            await server.WaitPost(() => server.CfgMan.SetCVar(WGCompanyCVars.CreateFee, 0));
            Assert.That(state.Own, Is.Not.Null, state.Message);
            Assert.That(state.CharacterBalance, Is.EqualTo(80000), "The fee comes out of the founder's bank.");
            id = state.Own!.Id;
            var member = state.Own.Ranks[1];
            var recruit = state.Own.Ranks[^1];

            // An application carries the rank asked for and why, and survives a reload.
            await RequestAs(applicant, new(WGCompanyAction.Apply) { CompanyId = id.Value, RankId = member.Id, Description = new string('x', 501) });
            state = await Request(new(WGCompanyAction.Refresh));
            Assert.That(state.Own!.Applications, Is.Empty, "Over-long applications are refused.");
            await RequestAs(applicant, new(WGCompanyAction.Apply) { CompanyId = id.Value, RankId = member.Id, Description = "I fly cargo.\nReliable." });
            await Run(() => companies.Reload());
            state = await Request(new(WGCompanyAction.Refresh));
            var application = state.Own!.Applications.Single();
            Assert.Multiple(() =>
            {
                Assert.That(application.Name, Is.EqualTo("Bea Applicant"));
                Assert.That(application.RankId, Is.EqualTo(member.Id));
                Assert.That(application.Message, Is.EqualTo("I fly cargo.\nReliable."));
                Assert.That(state.Directory.Single().Ranks!.Select(rank => rank.Id), Does.Contain(member.Id), "Listings show ranks to apply for.");
            });
            await RenderWindow();
            await pair.Client.WaitPost(() =>
            {
                var form = new WGCompanyApplyWindow(state.Directory.Single(), _ => { });
                form.OpenCentered();
                form.Close();
            });
            state = await Request(new(WGCompanyAction.AcceptApplication) { CompanyId = id.Value, Target = application.Profile });
            Assert.Multiple(() =>
            {
                Assert.That(state.Own!.Applications, Is.Empty);
                Assert.That(state.Own.Members.Single(entry => entry.Name == "Bea Applicant").Rank, Is.EqualTo(member.Id),
                    "Accepted applicants get the rank they asked for.");
            });

            // Open access lets anyone join straight in at the owner's chosen rank.
            await RequestAs(walkIn, new(WGCompanyAction.JoinOpen) { CompanyId = id.Value });
            state = await Request(new(WGCompanyAction.Refresh));
            Assert.That(state.Own!.Members, Has.Length.EqualTo(2), "Joining needs open access.");
            await RequestAs(applicant, new(WGCompanyAction.SetOpenRank) { CompanyId = id.Value, RankId = recruit.Id });
            state = await Request(new(WGCompanyAction.Refresh));
            Assert.That(state.Own!.OpenRankId, Is.Null, "Only the owner sets open access.");
            state = await Request(new(WGCompanyAction.SetOpenRank) { CompanyId = id.Value, RankId = recruit.Id });
            Assert.That(state.Directory.Single().OpenRankId, Is.EqualTo(recruit.Id));
            await RequestAs(walkIn, new(WGCompanyAction.JoinOpen) { CompanyId = id.Value });
            state = await Request(new(WGCompanyAction.Refresh));
            Assert.That(state.Own!.Members.Single(entry => entry.Name == "Cal Walkin").Rank, Is.EqualTo(recruit.Id));

            // A player has up to three characters in a company: a fourth of the walk-in's is turned away.
            var join = typeof(WGCompanySystem).GetMethod("Join", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var companyField = typeof(WGCompanySystem).GetField("_companies", BindingFlags.Instance | BindingFlags.NonPublic)!;
            string joinError = null;
            await server.WaitPost(() =>
            {
                var company = ((System.Collections.IDictionary) companyField.GetValue(companies)!)[id.Value]!;
                // Only in memory, beside the real member: the database has no such characters to join.
                var members = (System.Collections.IDictionary) company.GetType().GetField("Members")!.GetValue(company)!;
                var real = members.Values.Cast<object>().Single(entry => (string) entry.GetType().GetField("Name")!.GetValue(entry)! == "Cal Walkin");
                members[int.MaxValue - 1] = real;
                members[int.MaxValue - 2] = real;
                joinError = (string) join.Invoke(companies, new object[] { company, int.MaxValue, walkIn.UserId, "Cal Alt", 5, null, null });
                members.Remove(int.MaxValue - 1);
                members.Remove(int.MaxValue - 2);
            });
            Assert.That(joinError, Is.EqualTo("wg-company-error-same-player"));

            // Profiles list members, unless the owner made the company private; members still see their own.
            state = await Request(new(WGCompanyAction.SetPrivate) { CompanyId = id.Value, Private = true });
            Assert.That(state.Own!.Private, Is.True);
            WGCompanyProfileEvent profile = null;
            await pair.Client.WaitPost(() =>
            {
                client.ProfileReceived += received => profile = received;
                var window = new WGCompanyProfileWindow(state.Directory.Single(), null);
                window.OpenCentered();
            });
            await pair.RunTicksSync(pair.SecondsToTicks(0.5f));
            Assert.That(profile?.Members, Has.Length.EqualTo(3), "Members see their own company's roster.");
            var profileOf = typeof(WGCompanySystem).GetMethod("Profile", BindingFlags.Instance | BindingFlags.NonPublic)!;
            WGCompanyProfileEvent outsider = null;
            await server.WaitPost(() =>
            {
                var company = ((System.Collections.IDictionary) companyField.GetValue(companies)!)[id.Value]!;
                outsider = (WGCompanyProfileEvent) profileOf.Invoke(companies, new object[] { company, false })!;
            });
            Assert.That(outsider.Hidden, Is.True);
            Assert.That(outsider.Members, Is.Empty, "Outsiders don't see a private company's members.");

            // Rank loadouts: only loadouts a crew job can take, saved with the rank.
            var allowed = WGCompanyLoadouts.Catalogue(prototypes).Select(entry => entry.Loadout).ToList();
            Assert.That(allowed.Count, Is.GreaterThan(WGCompanyLoadouts.Catalogue(prototypes).Count(entry => entry.Group.ID.StartsWith("Contractor"))),
                "The catalogue spans every crew job, not one.");
            var paid = allowed.First(loadout => loadout.Price > 0 && WGCompanyLoadouts.Items(prototypes, loadout).Count > 0);
            state = await Request(new(WGCompanyAction.SetRankLoadout) { CompanyId = id.Value, RankId = recruit.Id, Loadouts = new[] { "NotALoadout" } });
            Assert.That(state.Own!.Ranks[^1].Loadouts, Is.Empty, "Unknown loadouts are refused.");
            await Request(new(WGCompanyAction.SetRankLoadout) { CompanyId = id.Value, RankId = recruit.Id, Loadouts = new[] { paid.ID } });
            await Run(() => companies.Reload());
            state = await Request(new(WGCompanyAction.Refresh));
            Assert.That(state.Own!.Ranks[^1].Loadouts, Is.EqualTo(new[] { paid.ID }));
            await RenderWindow();
            await pair.Client.WaitPost(() =>
            {
                var picker = new WGCompanyLoadoutWindow("Loadout", new[] { paid.ID }, _ => { });
                picker.OpenCentered();
                picker.Close();
                var lateJoin = new Content.Client._NF.LateJoin.Windows.PickerWindow();
                lateJoin.OpenCentered();
                lateJoin.Close();
            });

            // Issuing: the company pays while it can, then the member's own bank.
            var map = await pair.CreateTestMap();
            var issue = typeof(WGCompanySystem).GetMethod("IssueRankLoadout", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var item = WGCompanyLoadouts.Items(prototypes, paid)[0];
            var walkInSlot = preferences.GetPreferences(walkIn.UserId).SelectedCharacterIndex;
            await Request(new(WGCompanyAction.Deposit) { CompanyId = id.Value, Amount = paid.Price * 2 });
            await server.WaitPost(() =>
            {
                issue.Invoke(companies, new object[] { walkIn, em.SpawnAttachedTo("MobHuman", map.GridCoords), walkInSlot });
                issue.Invoke(companies, new object[] { walkIn, em.SpawnAttachedTo("MobHuman", map.GridCoords), walkInSlot });
            });
            await Run(() => companies.Flush());
            await server.WaitAssertion(() =>
            {
                Assert.That(companies.GetBalance(id.Value), Is.EqualTo(paid.Price), "The company pays for one spawn per member per round.");
                Assert.That(((HumanoidCharacterProfile) preferences.GetPreferences(walkIn.UserId).SelectedCharacter).BankBalance,
                    Is.EqualTo(100000 - paid.Price), "The member paid for the second.");
                var issued = 0;
                var query = em.EntityQueryEnumerator<MetaDataComponent>();
                while (query.MoveNext(out var meta))
                {
                    if (meta.EntityPrototype?.ID == item.Id)
                        issued++;
                }
                Assert.That(issued, Is.GreaterThanOrEqualTo(2));
            });
            state = await Request(new(WGCompanyAction.Refresh));
            Assert.That(state.Own!.Ledger[0].Kind, Is.EqualTo(WGCompanyLedgerKind.Loadout));

            // The client reads job icons for the rank icon editor from loaded textures. A headless client never draws, so only the request is tested.
            var icon = prototypes.EnumeratePrototypes<JobIconPrototype>().First(entry => entry.Icon is SpriteSpecifier.Rsi);
            var readable = false;
            await pair.Client.WaitPost(() => readable = client.ReadIconPreset(icon.Icon, _ => { }));
            Assert.That(readable, Is.True);
        }
        finally
        {
            if (id is { } left)
                await server.WaitPost(() => companies.AdminDisband(left));
            await Run(() => companies.Flush());
            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(WGCompanyCVars.CreateHours, 0);
                server.CfgMan.SetCVar(WGCompanyCVars.CreateFee, 0);
                preferences.SetProfile(owner.UserId, slot, original).Wait();
            });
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

        async Task RenderWindow()
        {
            WGCompanyWindow window = null;
            await pair.Client.WaitPost(() =>
            {
                window = new WGCompanyWindow();
                window.OpenCentered();
            });
            await pair.RunTicksSync(pair.SecondsToTicks(0.3f));
            await pair.Client.WaitPost(() => window.Close());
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
