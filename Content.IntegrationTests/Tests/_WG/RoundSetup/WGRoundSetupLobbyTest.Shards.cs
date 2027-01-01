using System.Linq;
using Content.IntegrationTests.Tests._WG.Shards;
using Content.Server._NF.SectorServices;
using Content.Server._WG.Shards;
using Content.Server.GameTicking;
using Content.Server.Preferences.Managers;
using Content.Server.Voting.Managers;
using Content.Shared._WG.RoundSetup;
using Content.Shared._WG.Shards;
using Content.Shared.CCVar;
using Content.Shared.Mind;
using Content.Shared.Players;
using Content.Shared.Preferences;
using Robust.Shared;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._WG.RoundSetup;

public sealed partial class WGRoundSetupLobbyTest
{
    /// <summary>Whoever founds a ship crew is on the ship, also if a body of theirs sleeps in a zone. That one stays there.</summary>
    [Test]
    public async Task ABodyInAZoneDoesNotKeepAnybodyFromTheirCrew()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var owner = pair.Player!;
        var ticker = server.System<GameTicker>();
        var minds = server.System<SharedMindSystem>();
        var shards = server.System<WGShardSystem>();
        var preferences = server.ResolveDependency<IServerPreferencesManager>();
        var slot = preferences.GetPreferences(owner.UserId).SelectedCharacterIndex;
        var profile = (HumanoidCharacterProfile) preferences.GetPreferences(owner.UserId).Characters[slot];
        var timers = server.CfgMan.GetCVar(CCVars.GameRoleTimers);
        var autoVote = server.CfgMan.GetCVar(CCVars.AutoVoteEnabled);
        var preset = ticker.Preset;
        WGShard zone = default!;
        EntityUid old = default;
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(CCVars.AutoVoteEnabled, false);
            server.CfgMan.SetCVar(CCVars.GameRoleTimers, false);
            server.CfgMan.SetCVar(CVars.GameAutoPauseEmpty, false);
            server.CfgMan.SetCVar(WGShardCVars.PracticeTrips, 0);
            server.CfgMan.SetCVar(WGShardCVars.HalfSize, 24);
            server.CfgMan.SetCVar(WGShardCVars.EmptySeconds, 100000f);
            server.CfgMan.SetCVar(WGShardCVars.BlinkMinutes, 0f);
            ShardLoadTest.NoLimits(server.CfgMan);
            server.CfgMan.SetCVar(WGShardCVars.Enabled, true);
            foreach (var vote in server.ResolveDependency<IVoteManager>().ActiveVotes.ToArray())
                vote.Cancel();
        });
        await PoolManager.WaitUntil(server, () => shards.Listed, maxTicks: 4000);
        try
        {
            await server.WaitPost(() =>
            {
                preferences.SetProfile(owner.UserId, slot,
                    HumanoidCharacterProfile.DefaultWithSpecies("Human").WithoutAllTraitPreferences().WithName("Ship Owner").WithBankBalance(10000000)).Wait();
                ticker.SetGamePreset("Sandbox");
                ticker.StartRound(force: true);
                if (!server.System<SectorServiceSystem>().GetServiceEntity().Valid)
                    em.AddComponent<StationSectorServiceHostComponent>(em.Spawn(null, MapCoordinates.Nullspace));
                zone = shards.Create("WGShardAsclepiu", 41);
            });
            await PoolManager.WaitUntil(server, () => zone.State == WGShardState.Awake, maxTicks: 8000);
            await server.WaitPost(() =>
            {
                old = em.SpawnAttachedTo("MobHuman", new EntityCoordinates(zone.Map!.Value, 2.5f, 2.5f));
                minds.TransferTo(minds.GetOrCreateMind(owner.UserId), old, ghostCheckOverride: true, createGhost: false);
                Assert.That(shards.Blink(zone), Is.True);
            });
            await PoolManager.WaitUntil(server, () => !zone.Busy && zone.State == WGShardState.Awake && shards.TryGetSleeper(owner.UserId, out _), maxTicks: 8000);
            await server.WaitAssertion(() =>
            {
                minds.WipeMind(owner.ContentData()?.Mind);
                Assert.That(ticker.UserHasJoinedGame(owner), Is.False);
                Assert.That(shards.TryGetSleeper(owner.UserId, out var at) && at == zone, Is.True);
            });

            var state = await Request(pair, new(WGRoundSetupAction.Create) { Scenario = WGRoundScenario.Ship });
            var id = OwnLobby(state).Id;
            await Request(pair, new(WGRoundSetupAction.SelectVessel) { LobbyId = id, Vessel = "Guppy" });
            await Request(pair, new(WGRoundSetupAction.SelectJob) { LobbyId = id, Job = "Contractor" });
            state = await Request(pair, new(WGRoundSetupAction.ConfirmJoin) { LobbyId = id });
            Assert.That(OwnLobby(state).Started, Is.True, state.Message);
            await pair.RunTicksSync(60);
            await server.WaitAssertion(() =>
            {
                Assert.That(owner.AttachedEntity, Is.Not.Null.And.Not.EqualTo(old), "they are in the body of the crew member");
                Assert.That(em.GetComponent<TransformComponent>(owner.AttachedEntity!.Value).MapUid, Is.Not.EqualTo(zone.Map));
                Assert.That(em.EntityExists(old) && em.GetComponent<TransformComponent>(old).MapUid == zone.Map, Is.True, "the old one stays where it was");
            });
        }
        finally
        {
            await server.WaitPost(() =>
            {
                minds.WipeMind(owner.ContentData()?.Mind);
                if (zone != null)
                    shards.Delete(zone);
            });
            await PoolManager.WaitUntil(server, () => shards.Shards.Count == 0, maxTicks: 8000);
            await server.WaitPost(() =>
            {
                server.CfgMan.SetCVar(WGShardCVars.Enabled, false);
                if (em.EntityExists(old))
                    em.DeleteEntity(old);
                ticker.RestartRound();
                ticker.SetGamePreset(preset);
                server.CfgMan.SetCVar(CCVars.GameRoleTimers, timers);
                preferences.SetProfile(owner.UserId, slot, profile).Wait();
                server.CfgMan.SetCVar(CCVars.AutoVoteEnabled, autoVote);
            });
        }

        await pair.RunTicksSync(2);
        await pair.CleanReturnAsync();
    }
}
