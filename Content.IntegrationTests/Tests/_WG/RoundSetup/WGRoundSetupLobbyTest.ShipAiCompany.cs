#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Content.Client._WG.Companies;
using Content.Client._WG.RoundSetup;
using Content.IntegrationTests.Pair;
using Content.Server._WG.Companies;
using Content.Server._WG.RoundSetup;
using Content.Server.Preferences.Managers;
using Content.Shared._WG.Companies;
using Content.Shared._WG.RoundSetup;
using Content.Shared._WG.ShipAi;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._WG.RoundSetup;

public sealed partial class WGRoundSetupLobbyTest
{
    /// <summary>
    /// A leader who picks the AI job and then flies for their company stays the AI and wakes up in the core of a ship with
    /// the company's tag. Their rank's job is the only other one they can take.
    /// </summary>
    [Test]
    public async Task AiLeaderFliesForTheirCompany()
    {
        await WithAiCompany(async (pair, company) =>
        {
            var server = pair.Server;
            var state = await Request(pair, new(WGRoundSetupAction.Create) { Scenario = WGRoundScenario.Ship });
            var id = OwnLobby(state).Id;
            await Request(pair, new(WGRoundSetupAction.SelectJob) { LobbyId = id, Job = WGShipAiRules.Job });
            state = await Request(pair, new(WGRoundSetupAction.SetCompany) { LobbyId = id, CompanyId = company });
            Assert.That(OwnLobby(state).CompanyId, Is.EqualTo(company), state.Message);
            Assert.That(OwnLobby(state).HostJob, Is.EqualTo(WGShipAiRules.Job), "Flying for a company took the AI job away.");

            // The company check runs every two seconds.
            await pair.RunTicksSync(pair.SecondsToTicks(2.5f));
            state = await Request(pair, new(WGRoundSetupAction.Refresh));
            Assert.That(OwnLobby(state).HostJob, Is.EqualTo(WGShipAiRules.Job), "The company check took the AI job away.");

            state = await Request(pair, new(WGRoundSetupAction.SelectJob) { LobbyId = id, Job = "Pilot" });
            Assert.That(OwnLobby(state).HostJob, Is.EqualTo(WGShipAiRules.Job), "A company member can't pick any other job.");

            WGRoundSetupWindow window = null!;
            await pair.Client.WaitPost(() =>
            {
                window = new WGRoundSetupWindow();
                window.OpenCentered();
                window.ShowLobby(id);
            });
            await pair.RunTicksSync(2);
            state = await PickJob(pair, window, state.CompanyRank!);
            var member = OwnLobby(state).Members.Single();
            Assert.That(member.Job, Is.EqualTo("Contractor"), "The leader can't go back to their rank.");
            Assert.That(member.Title, Is.EqualTo(state.CompanyRank));
            state = await PickJob(pair, window, pair.Client.ResolveDependency<ILocalizationManager>().GetString("wg-ship-ai-job"));
            member = OwnLobby(state).Members.Single();
            Assert.That(member.Job, Is.EqualTo(WGShipAiRules.Job), "A company's leader isn't offered the AI job.");
            Assert.That(member.Title, Is.Empty, "The AI still has the rank's title.");
            await pair.Client.WaitPost(() => window.Close());

            await Request(pair, new(WGRoundSetupAction.SelectVessel) { LobbyId = id, Vessel = AiShip });
            state = await Request(pair, new(WGRoundSetupAction.ConfirmJoin) { LobbyId = id });
            Assert.That(OwnLobby(state).Started, Is.True, state.Message);
            await pair.RunTicksSync(pair.SecondsToTicks(2.5f));
            await server.WaitAssertion(() =>
            {
                var (ai, _, ship) = AiOf(pair);
                Assert.That(server.EntMan.HasComponent<WGShipAiBrainComponent>(ai), Is.True);
                Assert.That(server.EntMan.GetComponent<WGCompanyShipComponent>(ship).CompanyId, Is.EqualTo(company), "The ship doesn't fly for the company.");
            });
        });
    }

    /// <summary>A company member can take the AI opening of their company's crew, and go back to their rank.</summary>
    [Test]
    public async Task CompanyMemberTakesTheAiOpening()
    {
        await WithAiCompany(async (pair, company) =>
        {
            var server = pair.Server;
            var companies = server.System<WGCompanySystem>();
            var preferences = server.ResolveDependency<IServerPreferencesManager>();
            var hand = (await server.AddDummySessions(1)).Single();
            try
            {
                for (var i = 0; i < 300 && !preferences.HavePreferencesLoaded(hand); i++)
                    await pair.RunTicksSync(1);
                await SendCompany(pair, new(WGCompanyAction.Invite) { CompanyId = company, TargetUser = hand.UserId });
                await RunOnServer(pair, () => companies.HandleRequest(new(WGCompanyAction.AcceptInvite) { CompanyId = company }, hand));

                var state = await Request(pair, new(WGRoundSetupAction.Create) { Scenario = WGRoundScenario.Ship, CompanyId = company });
                var id = OwnLobby(state).Id;
                await Request(pair, new(WGRoundSetupAction.Configure) { LobbyId = id, Access = WGLobbyAccess.CompanyOnly, AllowLateJoin = true });
                await Request(pair, new(WGRoundSetupAction.SelectVessel) { LobbyId = id, Vessel = AiShip });
                state = await Request(pair, new(WGRoundSetupAction.UpsertRole) { LobbyId = id, Job = WGShipAiRules.Job, Capacity = 1 });
                var opening = OwnLobby(state).Roles.Single().Id;

                var joined = await RequestAs(new(WGRoundSetupAction.Join) { LobbyId = id, AsRank = true });
                Assert.That(joined.Job, Is.EqualTo("Contractor"));
                joined = await RequestAs(new(WGRoundSetupAction.SelectRole) { LobbyId = id, RoleId = opening });
                Assert.That(joined.Job, Is.EqualTo(WGShipAiRules.Job), "A company member can't take the AI opening.");
                Assert.That(joined.RoleId, Is.EqualTo(opening));
                await pair.RunTicksSync(pair.SecondsToTicks(2.5f));
                joined = await RequestAs(new(WGRoundSetupAction.SelectJob) { LobbyId = id });
                Assert.That(joined.Job, Is.EqualTo("Contractor"));
                Assert.That(joined.RoleId, Is.Null, "The opening should be free again.");
                Assert.That(joined.Title, Is.EqualTo("Recruit"));

                await RequestAs(new(WGRoundSetupAction.Leave) { LobbyId = id }, false);
                await Request(pair, new(WGRoundSetupAction.Leave) { LobbyId = id });

                async Task<WGRoundSetupMember> RequestAs(WGRoundSetupRequest request, bool stays = true)
                {
                    await pair.RunTicksSync(pair.SecondsToTicks(0.25f));
                    await server.WaitPost(() => typeof(WGRoundSetupSystem).GetMethod("OnRequest", BindingFlags.Instance | BindingFlags.NonPublic)!
                        .Invoke(server.System<WGRoundSetupSystem>(), new object[] { request, new EntitySessionEventArgs(hand) }));
                    var seen = await Request(pair, new(WGRoundSetupAction.Refresh));
                    return stays ? OwnLobby(seen).Members.Single(member => member.UserId == hand.UserId) : null!;
                }
            }
            finally
            {
                await RunOnServer(pair, () => companies.Flush());
                await server.RemoveAllDummySessions();
            }
        });
    }

    /// <summary>Picks a job on the open Crew Setup page by its label.</summary>
    private static async Task<WGRoundSetupState> PickJob(TestPair pair, WGRoundSetupWindow window, string label)
    {
        OptionButton picker = null!;
        await pair.Client.WaitAssertion(() =>
        {
            picker = Below(window).OfType<OptionButton>().Single(control => control.Name == "RoundSetupPersonalJob");
            Assert.That(picker.Disabled, Is.False);
        });
        await RoundSetupUiTest.Click(pair, picker);
        Button option = null!;
        await pair.Client.WaitPost(() => option = Below(picker.OptionsScroll).OfType<Button>().Single(button => button.Text == label));
        await RoundSetupUiTest.Click(pair, option);
        return await Request(pair, new(WGRoundSetupAction.Refresh));
    }

    private static IEnumerable<Control> Below(Control control) => control.Children.SelectMany(child => Below(child).Prepend(child));

    /// <summary>Runs a test in a round whose player owns a company, and disbands it afterwards.</summary>
    private static Task WithAiCompany(Func<TestPair, int, Task> test) => WithAiRound(async pair =>
    {
        var companies = pair.Server.System<WGCompanySystem>();
        for (var i = 0; i < 300 && !companies.Loaded; i++)
            await pair.RunTicksSync(1);
        var state = await SendCompany(pair, new(WGCompanyAction.Create) { Name = "Core Works", Tag = "CORE" });
        Assert.That(state.Own, Is.Not.Null, state.Message);
        try
        {
            await test(pair, state.Own!.Id);
        }
        finally
        {
            await pair.Server.WaitPost(() => companies.AdminDisband(state.Own!.Id));
            await RunOnServer(pair, () => companies.Flush());
        }
    });

    private static async Task<WGCompanyState> SendCompany(TestPair pair, WGCompanyRequest request)
    {
        var client = pair.Client.System<WGCompanyClientSystem>();
        await pair.RunTicksSync(pair.SecondsToTicks(0.25f));
        await pair.Client.WaitPost(() => client.Send(request));
        await pair.RunTicksSync(pair.SecondsToTicks(0.75f));
        return client.State!;
    }

    private static async Task RunOnServer(TestPair pair, Func<Task> start)
    {
        Task task = null!;
        await pair.RunTicksSync(pair.SecondsToTicks(0.25f));
        await pair.Server.WaitPost(() => task = start());
        for (var i = 0; i < 600 && !task.IsCompleted; i++)
            await pair.RunTicksSync(1);
        await task;
    }
}
