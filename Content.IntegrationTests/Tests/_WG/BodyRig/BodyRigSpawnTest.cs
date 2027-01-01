using System.Linq;
using Content.IntegrationTests.Pair;
using Content.Server._WG.BodyRig;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Server.Preferences.Managers;
using Content.Server.Station.Systems;
using Content.Shared._WG.BodyRig;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;
using ClientBodyRigSystem = Content.Client._WG.BodyRig.BodyRigSystem;

namespace Content.IntegrationTests.Tests._WG.BodyRig;

/// <summary>A character has its custom body from the moment it spawns: the body is read before, and the spawn waits for it.</summary>
[TestFixture]
[TestOf(typeof(BodyRigSystem))]
public sealed class BodyRigSpawnTest
{
    private static async Task<string> Stored(TestPair pair)
    {
        BodyRigData rig = default!;
        await pair.Client.WaitPost(() => rig = pair.Client.System<ClientBodyRigSystem>().Template("Human", Sex.Male)!.Clone());
        rig.Parts.Add(new BodyRigPart
        {
            Name = Guid.NewGuid().ToString("N")[..8],
            Kind = BodyRigKind.Tail,
            Parent = 0,
            Pixels = (byte[]) rig.Parts[0].Pixels.Clone(),
        });

        var hash = BodyRigSystem.Hash(rig);
        var db = pair.Server.ResolveDependency<IServerDbManager>();
        Assert.That((await db.SaveBodyRigAsync(Guid.NewGuid(), 0, "spawned", hash, BodyRigCodec.Encode(rig, false), 8)).Error, Is.Null);
        return hash;
    }

    /// <summary>The body of a character is read as that is saved, so all of it is there at once when it spawns.</summary>
    [Test]
    public async Task BodyIsThereAtSpawn()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var rigs = server.System<BodyRigSystem>();
        var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human").WithBodyRig(await Stored(pair));
        await server.WaitAssertion(() =>
        {
            Assert.That(rigs.IsReady(profile), Is.False);
            server.ResolveDependency<IServerPreferencesManager>().SetProfile(pair.Player!.UserId, 0, profile);
        });
        await PoolManager.WaitUntil(server, () => rigs.IsReady(profile), maxTicks: 600);

        await server.WaitAssertion(() =>
        {
            var mob = server.System<StationSpawningSystem>().SpawnPlayerMob(map.GridCoords, job: null, profile, station: null);
            Assert.That(rigs.IsFitted(mob), Is.True);
            Assert.That(server.System<SharedBodySystem>().GetBodyChildrenOfType(mob, BodyPartType.Tail).Count(), Is.EqualTo(1));
            server.EntMan.DeleteEntity(mob);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A humanoid that nobody waits for gets its body once it is read, however it was made.</summary>
    [Test]
    public async Task BodyComesLater()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var rigs = server.System<BodyRigSystem>();
        var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human").WithBodyRig(await Stored(pair));
        EntityUid mob = default, changed = default;
        await server.WaitAssertion(() =>
        {
            mob = server.System<StationSpawningSystem>().SpawnPlayerMob(map.GridCoords, job: null, profile, station: null);
            changed = server.System<StationSpawningSystem>().SpawnPlayerMob(map.GridCoords, job: null, profile, station: null);
            Assert.That(rigs.IsFitted(mob), Is.False);
            server.System<SharedHumanoidAppearanceSystem>().LoadProfile(changed, HumanoidCharacterProfile.DefaultWithSpecies("Human"));
        });
        await PoolManager.WaitUntil(server, () => rigs.IsFitted(mob), maxTicks: 600);
        await pair.RunTicksSync(30);

        await server.WaitAssertion(() =>
        {
            Assert.That(server.EntMan.GetComponent<HumanoidAppearanceComponent>(mob).BodyRig, Is.EqualTo(profile.BodyRig));
            Assert.That(rigs.IsFitted(changed), Is.False, "It was given another profile meanwhile.");
            server.EntMan.DeleteEntity(mob);
            server.EntMan.DeleteEntity(changed);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>A player who joins before the body is read joins with it, a moment later and once.</summary>
    [Test]
    public async Task SpawnWaitsForTheBody()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, DummyTicker = false, Dirty = true });
        var server = pair.Server;
        var ticker = server.System<GameTicker>();
        var rigs = server.System<BodyRigSystem>();
        var user = pair.Player!.UserId;
        var hash = await Stored(pair);
        await server.WaitPost(() => ticker.StartRound());
        await pair.RunTicksSync(10);
        Assert.That(ticker.UserHasJoinedGame(user), Is.False);

        await server.WaitAssertion(() =>
        {
            var preferences = server.ResolveDependency<IServerPreferencesManager>();
            var saved = (HumanoidCharacterProfile) preferences.GetPreferences(user).SelectedCharacter;
            preferences.SetProfile(user, preferences.GetPreferences(user).SelectedCharacterIndex, saved.WithSpecies("Human").WithBodyRig(hash));
            Assert.That(rigs.IsReady((HumanoidCharacterProfile) preferences.GetPreferences(user).SelectedCharacter), Is.False);

            ticker.MakeJoinGame(pair.Player!, EntityUid.Invalid);
            ticker.MakeJoinGame(pair.Player!, EntityUid.Invalid);
            Assert.That(ticker.UserHasJoinedGame(user), Is.False);
        });
        await PoolManager.WaitUntil(server, () => ticker.UserHasJoinedGame(user), maxTicks: 600);

        await server.WaitAssertion(() =>
        {
            Assert.That(pair.Player!.AttachedEntity, Is.Not.Null);
            Assert.That(rigs.IsFitted(pair.Player!.AttachedEntity!.Value), Is.True);
        });

        await pair.CleanReturnAsync();
    }
}
