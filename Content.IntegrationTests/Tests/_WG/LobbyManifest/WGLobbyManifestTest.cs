using System.Linq;
using Content.Server._WG.LobbyManifest;
using Content.Server.GameTicking;
using Content.Shared._Mono.Company;
using Content.Shared.Access.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mind;
using Content.Shared.Players;
using Content.Shared.Roles;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._WG.LobbyManifest;

/// <summary>The lobby manifest lists player characters only, by the name and role they go by (#1432).</summary>
[TestFixture]
[TestOf(typeof(WGLobbyManifestSystem))]
public sealed class WGLobbyManifestTest
{
    [Test]
    public async Task ListsPlayersButNotNpcsOrGhosts()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var minds = entMan.System<SharedMindSystem>();
        var map = await pair.CreateTestMap();
        var session = server.PlayerMan.GetSessionById(pair.Client.Session!.UserId);
        EntityUid body = default;

        await server.WaitPost(() =>
        {
            minds.WipeMind(session.ContentData()?.Mind);
            body = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            entMan.System<MetaDataSystem>().SetEntityName(body, "Manifest Player");
            var npc = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            entMan.System<MetaDataSystem>().SetEntityName(npc, "Manifest Npc");
            var mind = minds.CreateMind(session.UserId).Owner;
            minds.TransferTo(mind, body);
            entMan.System<SharedRoleSystem>().MindAddJobRole(mind, silent: true, jobPrototype: "Passenger");
        });
        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.System<WGLobbyManifestSystem>().Answers(session), Is.False,
                "A player in the round shouldn't be answered, even with a modified client.");

            var entries = entMan.System<WGLobbyManifestSystem>().Entries();
            var names = entries.Select(e => e.Name).ToList();
            Assert.That(names, Does.Contain("Manifest Player"), "A player's character should be listed.");
            Assert.That(names, Does.Not.Contain("Manifest Npc"), "A body no player owns shouldn't be.");

            // A Passenger outside any company shows the job's icon, with no company rank or faction colour.
            var player = entries.Single(e => e.Name == "Manifest Player");
            Assert.That(player.JobIcon?.Id, Is.EqualTo("JobIconPassenger"));
            Assert.That(player.CompanyRank, Is.Zero);
            Assert.That(player.FactionColor, Is.Null);
        });

        // An Underground member is listed by their ID card alone, as a Vagrant.
        await server.WaitAssertion(() =>
        {
            entMan.EnsureComponent<CompanyComponent>(body).CompanyName = "WGUnderground";
            var entry = entMan.System<WGLobbyManifestSystem>().Entries().Single(e => e.Name == "Manifest Player");
            Assert.That(entry.Faction, Is.EqualTo(Loc.GetString("wg-lobby-manifest-vagrant")));
            Assert.That(entry.Role, Is.EqualTo(Loc.GetString("wg-lobby-manifest-unknown-role")), "No card to go by.");
            Assert.That(entry.FactionColor, Is.Null);

            var card = entMan.SpawnAtPosition("PassengerIDCard", map.GridCoords);
            var cards = entMan.System<SharedIdCardSystem>();
            cards.TryChangeFullName(card, "Manifest Alias");
            cards.TryChangeJobTitle(card, "Dockhand");
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(body, card, checkActionBlocker: false), Is.True);

            entry = entMan.System<WGLobbyManifestSystem>().Entries().Single(e => e.Name == "Manifest Alias");
            Assert.That(entry.Role, Is.EqualTo("Dockhand"));
            Assert.That(entry.Faction, Is.EqualTo(Loc.GetString("wg-lobby-manifest-vagrant")));
        });

        // A ghost isn't a character in the round.
        await server.WaitPost(() =>
        {
            var ghost = entMan.SpawnAtPosition("MobObserver", map.GridCoords);
            entMan.System<MetaDataSystem>().SetEntityName(ghost, "Manifest Ghost");
            minds.TransferTo(session.ContentData()!.Mind!.Value, ghost);
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.System<WGLobbyManifestSystem>().Entries().Select(e => e.Name), Does.Not.Contain("Manifest Ghost"));
            Assert.That(entMan.System<WGLobbyManifestSystem>().Answers(session), Is.False, "A ghost shouldn't be answered.");
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>Only a player on the lobby screen is answered, not one in the round who has no body for a moment.</summary>
    [Test]
    public async Task AnswersOnlyTheLobby()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var server = pair.Server;
        var session = server.PlayerMan.GetSessionById(pair.Client.Session!.UserId);

        await server.WaitAssertion(() =>
        {
            var manifest = server.System<WGLobbyManifestSystem>();
            Assert.That(session.AttachedEntity, Is.Null);
            Assert.That(manifest.Answers(session), Is.True, "A player in the lobby should be answered.");

            server.System<GameTicker>().PlayerJoinGame(session, silent: true);
            Assert.That(session.AttachedEntity, Is.Null);
            Assert.That(manifest.Answers(session), Is.False, "A player joining or reconnecting to the round shouldn't be.");
        });

        await pair.CleanReturnAsync();
    }
}
