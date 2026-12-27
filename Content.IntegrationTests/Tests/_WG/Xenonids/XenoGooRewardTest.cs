#nullable enable
using System;
using System.Threading.Tasks;
using Content.Client.Lobby;
using Content.Server._WG.Xenonids;
using Content.Server.Afk;
using Content.Server.Preferences.Managers;
using Content.Shared._WG.BioAugments;
using Content.Shared.CCVar;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Preferences;
using Robust.Client.State;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Xenonids;

/// <summary>Exercises the active-time clock against a connected player's real chemical bank.</summary>
[TestFixture]
public sealed class XenoGooRewardTest
{
    /// <summary>Two active hours pay 60u into the first character even after caste and slot changes.</summary>
    [Test]
    public async Task ActiveTimeFollowsPlayer()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true });
        var server = pair.Server;
        var states = pair.Client.ResolveDependency<IStateManager>();
        await pair.RunTicksSync(1);
        await PoolManager.WaitUntil(pair.Client, () => states.CurrentState is LobbyState, 600);
        var map = await pair.CreateTestMap();
        var session = pair.Player!;
        var user = session.UserId;
        var em = server.EntMan;
        var rewards = server.System<WGXenoGooRewardSystem>();
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var clientPrefs = pair.Client.ResolveDependency<IClientPreferencesManager>();
        var afk = server.ResolveDependency<IAfkManager>();
        var initial = HumanoidCharacterProfile.DefaultWithSpecies("Human");
        HumanoidCharacterProfile Stored(int slot) => (HumanoidCharacterProfile) prefs.GetPreferences(user).Characters[slot];

        async Task Persist(Func<Task> operation)
        {
            Task? task = null;
            await server.WaitPost(() => task = operation());
            await PoolManager.WaitUntil(server, () => task!.IsCompleted, 300);
            await task!;
            // Process each profile refresh before simulating the next reward interval.
            await pair.RunTicksSync(3);
        }

        async Task Select(int slot)
        {
            await pair.Client.WaitPost(() => clientPrefs.SelectCharacter(slot));
            await PoolManager.WaitUntil(server, () => prefs.GetPreferences(user).SelectedCharacterIndex == slot, 300);
        }

        Task Play(int seconds) => Persist(() => rewards.Sample(session, seconds));
        await Persist(() => prefs.SetProfile(user, 0, initial.WithBioAugments("", 0, 250)));
        EntityUid larva = default, drone = default;
        await server.WaitPost(() =>
        {
            larva = em.SpawnAttachedTo("CMXenoLarva", map.GridCoords);
            drone = em.SpawnAttachedTo("CMXenoDrone", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(session, larva);
            afk.PlayerDidAction(session);
        });
        await Play(599);
        Assert.That(Stored(0).BankedGoo, Is.Zero);

        await server.WaitAssertion(() =>
        {
            var normal = server.CfgMan.GetCVar(CCVars.AfkTime);
            var admin = server.CfgMan.GetCVar(CCVars.AdminAfkTime);
            try
            {
                server.CfgMan.SetCVar(CCVars.AfkTime, -1f);
                server.CfgMan.SetCVar(CCVars.AdminAfkTime, -1f);
                Assert.That(afk.IsAfk(session), Is.True);
                Assert.That(rewards.Sample(session, 600).IsCompletedSuccessfully, Is.True);
            }
            finally
            {
                server.CfgMan.SetCVar(CCVars.AfkTime, normal);
                server.CfgMan.SetCVar(CCVars.AdminAfkTime, admin);
            }
            server.PlayerMan.SetAttachedEntity(session, null);
        });
        await Play(600);
        Assert.That(Stored(0).BankedGoo, Is.Zero);

        await Persist(() => prefs.SetProfile(user, 1, initial.WithName("Alex Morgan").WithBioAugments("", 12)));
        await server.WaitPost(() => prefs.ResendPreferences(user));
        await pair.RunTicksSync(5);
        await Select(1);
        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(session, drone));
        await Play(1);
        Assert.That(Stored(0).BankedGoo, Is.EqualTo(5));
        await Play(6600);
        Assert.That(Stored(0).BankedGoo, Is.EqualTo(60));
        Assert.That(Stored(1).BankedGoo, Is.EqualTo(12));

        // Fill all but two units, then withdraw the extra goo after the xeno dies.
        await Persist(() => prefs.TryChangeChemicalBalance(user, 0, Stored(0), WGBankedChemical.BlackGoo, 938));
        await Play(600);
        Assert.That(Stored(0).BankedGoo, Is.EqualTo(1000));
        await server.WaitPost(() => server.System<MobStateSystem>().ChangeMobState(drone, MobState.Dead));
        await Play(600);
        await Persist(() => prefs.TryChangeChemicalBalance(user, 0, Stored(0), WGBankedChemical.BlackGoo, -938));
        await Play(1);
        Assert.That(Stored(0).BankedGoo, Is.EqualTo(65), "Only the three outstanding units should settle.");
        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(session, larva));
        await Play(18000);
        Assert.That(Stored(0).BankedGoo, Is.EqualTo(150));
        await Play(600);
        Assert.That(Stored(0).BankedGoo, Is.EqualTo(150));
        Assert.That(Stored(0).BankedIchor, Is.EqualTo(250));
        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(session, null));
        await Select(0);
        await pair.CleanReturnAsync();
    }
}
