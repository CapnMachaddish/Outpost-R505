using System.Linq;
using System.Threading.Tasks;
using Content.Client._WG.Companies;
using Content.Client._WG.RoundSetup;
using Content.Server._WG.Companies;
using Content.Server._WG.RoundSetup;
using Content.Server.GameTicking;
using Content.Server.Preferences.Managers;
using Content.Server.Station.Components;
using Content.Server.Station.Systems;
using Content.Server.Voting.Managers;
using Content.Shared._WG.Companies;
using Content.Shared._WG.RoundSetup;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.CCVar;
using Content.Shared.Preferences;
using Content.Server.Chat.Systems;
using Content.Shared.Chat;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Content.Shared.StatusIcon;
using Content.Shared.StatusIcon.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._WG.Companies;

public sealed partial class WGCompanyTest
{
    private static readonly ProtoId<Content.Shared.Preferences.Loadouts.RoleLoadoutPrototype> JobContractorProto = "JobContractor";
    private static readonly ProtoId<JobIconPrototype> JobIconContractorProto = "JobIconContractor";

    /// <summary>Joining as a rank spawns the base job with the rank title, marks the ID and grants the company channel.</summary>
    [Test]
    public async Task MembersJoinAsTheirRank()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true });
        var server = pair.Server;
        var em = server.EntMan;
        var companies = server.System<WGCompanySystem>();
        var shuttles = server.System<Content.Shared.Shuttles.Systems.SharedShuttleSystem>();
        var client = pair.Client.System<WGCompanyClientSystem>();
        var ticker = server.System<GameTicker>();
        var preferences = server.ResolveDependency<IServerPreferencesManager>();
        var owner = pair.Player!;
        var preset = ticker.Preset;
        var autoVote = server.CfgMan.GetCVar(CCVars.AutoVoteEnabled);
        var timers = server.CfgMan.GetCVar(CCVars.GameRoleTimers);
        var original = (HumanoidCharacterProfile) preferences.GetPreferences(owner.UserId).SelectedCharacter;
        var slot = preferences.GetPreferences(owner.UserId).SelectedCharacterIndex;
        int? id = null;
        var paidLoadouts = 0;
        var boughtShip = EntityUid.Invalid;
        var factionShip = EntityUid.Invalid;
        try
        {
            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(CCVars.AutoVoteEnabled, false);
                server.CfgMan.SetCVar(CCVars.GameRoleTimers, false);
                foreach (var vote in server.ResolveDependency<IVoteManager>().ActiveVotes.ToArray())
                    vote.Cancel();
                // A bought loadout replaces the stored profile mid-spawn, which must not lose the character's company.
                var prototypes = server.ResolveDependency<Robust.Shared.Prototypes.IPrototypeManager>();
                var role = prototypes.Index<Content.Shared.Preferences.Loadouts.RoleLoadoutPrototype>(JobContractorProto);
                var loadout = new Content.Shared.Preferences.Loadouts.RoleLoadout(role.ID);
                var named = original.WithName("Ada Owner").WithBankBalance(100000);
                loadout.SetDefault(named, owner, prototypes);
                foreach (var group in role.Groups)
                {
                    var paid = prototypes.Index(group).Loadouts.Select(entry => prototypes.Index(entry)).FirstOrDefault(entry => entry.Price > 0);
                    if (paid != null && loadout.AddLoadout(group, paid.ID, prototypes))
                        break;
                }
                paidLoadouts = loadout.SelectedLoadouts.Values.SelectMany(picked => picked)
                    .Sum(picked => prototypes.Index(picked.Prototype).Price);
                preferences.SetProfile(owner.UserId, slot, named.WithLoadout(loadout)).Wait();
            });
            for (var i = 0; i < 300 && !companies.Loaded; i++)
                await pair.RunTicksSync(1);
            var state = await Send(new(WGCompanyAction.Create) { Name = "Rankline", Tag = "RANK" });
            id = state.Own!.Id;
            Assert.That(state.CanJoinRound, Is.False, "Joining as a rank needs a running round.");

            // Starting a round reads the database off the main thread, which the synchronous test database refuses mid-request.
            await FlushCompanies();
            await server.WaitPost(() =>
            {
                ticker.SetGamePreset("Sandbox");
                ticker.StartRound(force: true);
                var jobs = server.System<StationJobsSystem>();
                var setup = server.System<WGRoundSetupSystem>();
                var query = em.EntityQueryEnumerator<StationJobsComponent, StationSpawningComponent>();
                while (query.MoveNext(out var station, out _, out _))
                {
                    if (setup.IsStandardStation(station))
                        jobs.TrySetJobSlot(station, "Contractor", 4, createSlot: true);
                }
            });
            // A custom icon on the top rank, which the owner shows.
            var icon = new byte[WGCompanyPolicy.IconBytes];
            icon[0] = 200;
            icon[3] = 255;
            // The owner sets up their own rank: title, base job and icon.
            var topRank = state.Own!.OwnerRank!.Id;
            Assert.That(state.Own.OwnerRank.Title, Is.EqualTo("Owner"));
            state = await Send(new(WGCompanyAction.UpsertRank) { CompanyId = id.Value, RankId = topRank, Name = "Captain", BaseJob = "Contractor" });
            Assert.That(state.Own!.OwnerRank!.Title, Is.EqualTo("Captain"), state.Message);
            state = await Send(new(WGCompanyAction.SetRankIcon) { CompanyId = id.Value, RankId = topRank, Logo = icon });
            Assert.That(state.Own!.OwnerRank!.IconVersion, Is.GreaterThan(0), state.Message);
            state = await Send(new(WGCompanyAction.Refresh));
            Assert.That(state.Characters.Single().RankId, Is.EqualTo(topRank), "The character creator shows the owner rank's icon.");
            Assert.That(state.Characters.Single().IconVersion, Is.GreaterThan(0));
            Assert.That(state.CanJoinRound, Is.True);
            await Send(new(WGCompanyAction.JoinAsRank) { CompanyId = id.Value });
            await pair.RunTicksSync(pair.SecondsToTicks(1.5f));
            await server.WaitAssertion(() =>
            {
                Assert.That(ticker.UserHasJoinedGame(owner), Is.True);
                Assert.That(paidLoadouts, Is.GreaterThan(0), "The character spawns with a paid loadout.");
                Assert.That(((HumanoidCharacterProfile) preferences.GetPreferences(owner.UserId).SelectedCharacter).BankBalance, Is.LessThan(100000),
                    "The paid loadout was bought.");
                var body = owner.AttachedEntity!.Value;
                Assert.That(server.System<SharedIdCardSystem>().TryFindIdCard(body, out var card), Is.True);
                Assert.That(card.Comp.LocalizedJobTitle, Is.EqualTo("Captain"), "The rank title replaces the job title on the ID.");
                var marker = em.GetComponent<WGCompanyIdComponent>(card);
                Assert.That(marker.Tag, Is.EqualTo("RANK"));
                Assert.That(marker.Rank, Is.EqualTo("Captain"));
                Assert.That(em.GetComponent<WGCompanyRankIconComponent>(card).RankId, Is.EqualTo(topRank));
                var examine = server.System<Content.Server._WG.ExamineCard.ExamineCardSystem>().BuildCard(body, body, true);
                companies.FillExamineCard(body, examine);
                Assert.That(examine.Company, Is.EqualTo("[RANK] Rankline"), "The personal record shows the company.");
                Assert.That(examine.CompanyRank, Is.EqualTo("Captain"));
                Assert.That(examine.CompanyRankId, Is.EqualTo(topRank));
                Assert.That(em.HasComponent<WGCompanyRankHudComponent>(body), Is.True);
            });
            // A player who turns the switch off spawns with their job's own title.
            string Title() => companies.RankTitleFor(owner, (HumanoidCharacterProfile) preferences.GetPreferences(owner.UserId).SelectedCharacter, "Contractor");
            await server.WaitAssertion(() => Assert.That(Title(), Is.EqualTo("Captain")));
            await pair.Client.WaitPost(() => pair.Client.CfgMan.SetCVar(WGCompanyCVars.ShowRankTitle, false));
            await pair.RunTicksSync(pair.SecondsToTicks(0.5f));
            await server.WaitAssertion(() => Assert.That(Title(), Is.Null, "The rank is hidden."));
            await pair.Client.WaitPost(() => pair.Client.CfgMan.SetCVar(WGCompanyCVars.ShowRankTitle, true));
            await pair.RunTicksSync(pair.SecondsToTicks(0.5f));
            // The HUD draws the rank icon beside the ID's job icon once the client has fetched it.
            await pair.Client.WaitPost(() => client.GetRankIconPath(topRank));
            await pair.RunTicksSync(pair.SecondsToTicks(1f));
            await pair.Client.WaitAssertion(() =>
            {
                var clientEm = pair.Client.EntMan;
                var clientBody = clientEm.GetEntity(em.GetNetEntity(owner.AttachedEntity!.Value));
                var job = pair.Client.ResolveDependency<Robust.Shared.Prototypes.IPrototypeManager>().Index<JobIconPrototype>(JobIconContractorProto);
                var icons = new GetStatusIconsEvent(new System.Collections.Generic.List<StatusIconData> { job });
                clientEm.EventBus.RaiseLocalEvent(clientBody, ref icons);
                Assert.That(client.GetRankIconPath(topRank), Is.Not.Null);
                Assert.That(icons.StatusIcons, Has.Count.GreaterThan(1), "The rank icon joins the job icon.");
                Assert.That(icons.StatusIcons[0], Is.SameAs(job), "The job icon stays.");
                Assert.That(icons.StatusIcons[1].Icon, Is.EqualTo(new Robust.Shared.Utility.SpriteSpecifier.Rsi(client.GetRankIconPath(topRank)!.Value, Content.Client._WG.Companies.WGCompanyClientSystem.IconState)));
            });
            await pair.RunTicksSync(pair.SecondsToTicks(1.5f));
            await server.WaitAssertion(() =>
            {
                var body = owner.AttachedEntity!.Value;
                Assert.That(em.GetComponent<ActiveRadioComponent>(body).Channels, Does.Contain(WGCompanySystem.CompanyChannel));
                Assert.That(companies.CompanyRadioName(body), Is.EqualTo("Company · RANK"));
                // The channel's key has to reach it; `:h` is taken by the headset default and never would.
                var radio = server.ProtoMan.Index<RadioChannelPrototype>(WGCompanySystem.CompanyChannel);
                server.System<ChatSystem>().TryProccessRadioMessage(body, $"{SharedChatSystem.RadioChannelPrefix}{radio.KeyCode} hello", out _, out var typed, quiet: true);
                Assert.That(typed?.ID, Is.EqualTo(WGCompanySystem.CompanyChannel));
            });
            // The client's instant card already names the company and rank, so the basic job doesn't flash first.
            await pair.Client.WaitAssertion(() =>
            {
                var clientBody = pair.Client.EntMan.GetEntity(em.GetNetEntity(owner.AttachedEntity!.Value));
                var predicted = pair.Client.System<Content.Client._WG.ExamineCard.ExamineCardSystem>().BuildCard(clientBody, clientBody, true, predicted: true);
                Assert.That(predicted.Company, Is.EqualTo("[RANK] Rankline"));
                Assert.That(predicted.CompanyRank, Is.EqualTo("Captain"));
                Assert.That(predicted.CompanyRankId, Is.EqualTo(topRank));
            });
            // The station record carries the rank, so the crew manifest and records show its icon.
            await pair.RunTicksSync(pair.SecondsToTicks(2.5f));
            await server.WaitAssertion(() =>
            {
                Assert.That(server.System<SharedIdCardSystem>().TryFindIdCard(owner.AttachedEntity!.Value, out var card), Is.True);
                var key = em.GetComponent<Content.Shared.StationRecords.StationRecordKeyStorageComponent>(card).Key;
                Assert.That(key, Is.Not.Null);
                Assert.That(server.System<Content.Server.StationRecords.Systems.StationRecordsSystem>()
                    .TryGetRecord<Content.Shared.StationRecords.GeneralStationRecord>(key!.Value, out var record), Is.True);
                Assert.That(record!.WGCompanyRank, Is.EqualTo(topRank));

                // A ship bought with the member's ID flies under the company, name and colour included.
                var bought = em.Spawn(null, Robust.Shared.Map.MapCoordinates.Nullspace);
                em.AddComponent<Content.Shared.Shuttles.Components.IFFComponent>(bought);
                em.EnsureComponent<Content.Shared._Mono.Company.CompanyComponent>(bought);
                companies.MarkBoughtShip(bought, card);
                boughtShip = bought;
                Assert.That(em.GetComponent<Content.Shared._WG.Companies.WGCompanyShipComponent>(bought).Tag, Is.EqualTo("RANK"));

                // One that flies for a faction shows the faction instead.
                factionShip = em.Spawn(null, Robust.Shared.Map.MapCoordinates.Nullspace);
                em.AddComponent<Content.Shared.Shuttles.Components.IFFComponent>(factionShip);
                em.EnsureComponent<Content.Shared._Mono.Company.CompanyComponent>(factionShip).CompanyName = "TSF";
                companies.MarkBoughtShip(factionShip, card);
                Assert.That(record.JobTitle, Is.EqualTo("Captain"), "The manifest shows the rank, not the job.");
            });
            await pair.RunTicksSync(pair.SecondsToTicks(2.5f));
            await server.WaitAssertion(() =>
            {
                Assert.That(string.IsNullOrEmpty(em.GetComponent<Content.Shared._Mono.Company.CompanyComponent>(boughtShip).CompanyName), Is.True,
                    "A None faction can't override the company's colour on radar labels.");
                Assert.That(em.GetComponent<Content.Shared.Shuttles.Components.IFFComponent>(boughtShip).Color,
                    Is.EqualTo(Content.Shared._WG.Companies.WGCompanyPolicy.RadarColour(
                        em.GetComponent<Content.Shared._WG.Companies.WGCompanyShipComponent>(boughtShip).Colour)));
                Assert.That(em.GetComponent<Content.Shared._Mono.Company.CompanyComponent>(factionShip).CompanyName.Id, Is.EqualTo("TSF"),
                    "The company flag leaves the hull's faction in place.");
                Assert.That(em.GetComponent<Content.Shared.Shuttles.Components.IFFComponent>(factionShip).Color,
                    Is.EqualTo(Content.Shared.Shuttles.Components.IFFComponent.IFFColor), "A faction ship keeps its own colour.");
                Assert.That(shuttles.GetIFFLabel(factionShip), Does.Not.Contain("RANK"), "A faction ship's label leaves the company out.");
                em.GetComponent<Content.Shared._Mono.Company.CompanyComponent>(boughtShip).CompanyName = "PDV";
            });
            await pair.RunTicksSync(pair.SecondsToTicks(2.5f));
            await server.WaitAssertion(() => Assert.That(em.GetComponent<Content.Shared.Shuttles.Components.IFFComponent>(boughtShip).Color,
                Is.EqualTo(Content.Shared.Shuttles.Components.IFFComponent.IFFColor), "A company ship given a faction gets its own colour back."));
            await pair.Client.WaitAssertion(() => Assert.That(Content.Client._WG.Companies.WGCompanyRankIcons.Get(topRank), Is.Not.Null,
                "Screens that draw job icons get the rank icon."));

            // A Formed crew run by the owner flies under the company.
            var crews = pair.Client.System<WGRoundSetupClientSystem>();
            await CrewSend(new(WGRoundSetupAction.Create) { Scenario = WGRoundScenario.Formed, Title = "Rank Runners" });
            var crewState = await CrewSend(new(WGRoundSetupAction.Refresh));
            Assert.That(crewState.FieldCompanies.Single().Tag, Is.EqualTo("RANK"));
            crewState = await CrewSend(new(WGRoundSetupAction.SetCompany) { LobbyId = crewState.OwnLobby!.Value, CompanyId = id.Value });
            var crew = crewState.Lobbies.Single(lobby => lobby.Id == crewState.OwnLobby);
            Assert.Multiple(() =>
            {
                Assert.That(crew.CompanyTag, Is.EqualTo("RANK"));
                Assert.That(crew.CompanyName, Is.EqualTo("Rankline"));
                Assert.That(crewState.OwnCompany, Is.EqualTo(id.Value));
            });

            async Task<WGRoundSetupState> CrewSend(WGRoundSetupRequest request)
            {
                await pair.RunTicksSync(pair.SecondsToTicks(0.25f));
                await pair.Client.WaitPost(() => crews.Send(request));
                await pair.RunTicksSync(pair.SecondsToTicks(0.75f));
                WGRoundSetupState result = null;
                await pair.Client.WaitPost(() => result = crews.State);
                return result;
            }
        }
        finally
        {
            if (id is { } left)
                await server.WaitPost(() => companies.AdminDisband(left));
            // The synchronous test database takes one request at a time: let company writes land, save the profile, then restart.
            await FlushCompanies();
            await server.WaitPost(() => preferences.SetProfile(owner.UserId, slot, original).Wait());
            await server.WaitPost(() =>
            {
                ticker.RestartRound();
                ticker.SetGamePreset(preset);
                server.CfgMan.SetCVar(CCVars.GameRoleTimers, timers);
                server.CfgMan.SetCVar(CCVars.AutoVoteEnabled, autoVote);
            });
            await FlushCompanies();
        }
        await pair.RunTicksSync(2);
        await pair.CleanReturnAsync();

        async Task FlushCompanies()
        {
            Task task = null;
            await server.WaitPost(() => task = companies.Flush());
            for (var i = 0; i < 600 && !task.IsCompleted; i++)
                await pair.RunTicksSync(1);
            await task;
        }

        async Task<WGCompanyState> Send(WGCompanyRequest request)
        {
            await pair.RunTicksSync(pair.SecondsToTicks(0.25f));
            await pair.Client.WaitPost(() => client.Send(request));
            await pair.RunTicksSync(pair.SecondsToTicks(0.75f));
            WGCompanyState result = null;
            await pair.Client.WaitPost(() => result = client.State);
            return result;
        }
    }
}
