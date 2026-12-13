using Content.Server._NF.SectorServices;
using Content.Server._NF.Station.Components;
using Content.Server._WG.StationRoles;
using Content.Server.Afk;
using Content.Server.GameTicking;
using Content.Server.Preferences.Managers;
using Content.Server.Station.Systems;
using Content.Shared._WG.RoundSetup;
using Content.Shared._WG.StationRoles;
using Content.Shared.CCVar;
using Content.Shared.Mind;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.RoundSetup;

public sealed partial class WGRoundSetupLobbyTest
{
    /// <summary>A Faction Crew member holds a faction station job and is paid for it; a member of any other crew isn't.</summary>
    [Test]
    public async Task FactionCrewMembersEarnTheirStationSalary()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var player = pair.Player!;
        var preferences = server.ResolveDependency<IServerPreferencesManager>();
        var afk = server.ResolveDependency<IAfkManager>();
        var salaries = server.System<WGStationSalarySystem>();
        var ticker = server.System<GameTicker>();
        var slot = preferences.GetPreferences(player.UserId).SelectedCharacterIndex;
        var timers = server.CfgMan.GetCVar(CCVars.GameRoleTimers);
        var preset = ticker.Preset;
        var wage = 0;
        EntityUid body = default;

        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(CCVars.GameRoleTimers, false);
            ticker.SetGamePreset("WGFactionCrewTestPreset");
            preferences.SetProfile(player.UserId, slot, HumanoidCharacterProfile.DefaultWithSpecies("Human")
                .WithoutAllTraitPreferences().WithBankBalance(0)).Wait();
            ticker.StartRound(force: true);
            var station = em.SpawnEntity("WGRoundSetupQuotaTestStation", MapCoordinates.Nullspace);
            var jobs = server.System<StationJobsSystem>();
            foreach (var job in WGFactionCrewPolicy.Jobs(WGCrewFaction.TSF))
                Assert.That(jobs.TrySetJobSlot(station, job, 1, createSlot: true), Is.True);
            if (!server.System<SectorServiceSystem>().GetServiceEntity().Valid)
                em.AddComponent<StationSectorServiceHostComponent>(em.SpawnEntity(null, MapCoordinates.Nullspace));
            wage = server.ProtoMan.Index<WGStationSalaryPrototype>("Deputy").Wage / 4;
        });

        try
        {
            var state = await Request(pair, new WGRoundSetupRequest(WGRoundSetupAction.Create)
                { Scenario = WGRoundScenario.FactionShip, Faction = WGCrewFaction.TSF });
            var lobbyId = OwnLobby(state).Id;

            await server.WaitPost(() =>
            {
                body = em.SpawnEntity("MobHuman", MapCoordinates.Nullspace);
                var minds = server.System<SharedMindSystem>();
                minds.TransferTo(minds.CreateMind(player.UserId, "Dee Deputy"), body);
                salaries.AssignRole(body, player, "Deputy", slot);
            });
            await pair.RunTicksSync(5);

            int Paid() => ((HumanoidCharacterProfile) preferences.GetPreferences(player.UserId).Characters[slot]).BankBalance;
            void Shift()
            {
                // The player sends no input, so mark them active, and count from nothing whatever the system's own sample did.
                afk.PlayerDidAction(player);
#pragma warning disable RA0002 // The test resets the duty count directly.
                em.GetComponent<WGStationRoleComponent>(body).UnpaidSeconds = 0;
#pragma warning restore RA0002
                salaries.SampleDuty(WGStationSalarySystem.PaySeconds);
            }

            await server.WaitAssertion(() =>
            {
                Assert.That(server.System<Content.Server._WG.RoundSetup.WGRoundSetupSystem>().IsInFactionCrew(player.UserId));
                Shift();
                Assert.That(Paid(), Is.EqualTo(wage), "A Faction Crew member wasn't paid their station salary.");
            });

            await Request(pair, new WGRoundSetupRequest(WGRoundSetupAction.Leave) { LobbyId = lobbyId });
            await Request(pair, new WGRoundSetupRequest(WGRoundSetupAction.Create) { Scenario = WGRoundScenario.Ship });
            await server.WaitAssertion(() =>
            {
                var crews = server.System<Content.Server._WG.RoundSetup.WGRoundSetupSystem>();
                Assert.That(crews.IsInCrew(player.UserId) && !crews.IsInFactionCrew(player.UserId), "The player should be in a Ship crew.");
                Shift();
                Assert.That(Paid(), Is.EqualTo(wage), "A Ship crew member was paid a station salary.");
            });
        }
        finally
        {
            await server.WaitPost(() =>
            {
                if (em.EntityExists(body))
                    em.DeleteEntity(body);
                server.CfgMan.SetCVar(CCVars.GameRoleTimers, timers);
                // A null preset is restored too: Sandbox left on the pair starts later lobby tests with its rule.
                ticker.SetGamePreset(preset);
                ticker.RestartRound();
            });
            await pair.RunTicksSync(5);
        }

        await pair.CleanReturnAsync();
    }
}
