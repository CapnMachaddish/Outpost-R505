#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._Mono.Persistence;
using Content.Server._WG.Photography;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
using Content.Shared._WG.Photography;
using Content.Shared.GameTicking;
using Content.Shared.Mind;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._WG.Photography;

/// <summary>A saved album comes back only to a character with the Photographer trait, and otherwise stays saved.</summary>
[TestFixture]
[TestOf(typeof(PhotoAlbumSystem))]
public sealed class PhotoAlbumTraitTest
{
    [Test]
    public async Task SavedAlbumComesBackOnlyWithTheTrait()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var db = server.ResolveDependency<IServerDbManager>();
        var prefs = server.ResolveDependency<IServerPreferencesManager>();
        var map = await pair.CreateTestMap();
        var session = pair.Player!;
        var user = session.UserId;
        const int slot = 0;

        HumanoidCharacterProfile Stored() => (HumanoidCharacterProfile) prefs.GetPreferences(user).Characters[slot];

        Task? saving = null;
        await server.WaitPost(() => saving = prefs.SetProfile(user, slot, HumanoidCharacterProfile.DefaultWithSpecies("Human")));
        await PoolManager.WaitUntil(server, () => saving!.IsCompleted, maxTicks: 300);
        var profile = (await db.GetProfileIdsAsync(user.UserId))[slot];

        var albumId = Guid.NewGuid();
        var data = string.Empty;
        await server.WaitAssertion(() =>
        {
            var album = entMan.SpawnAttachedTo("WGPhotoAlbumPersonal", map.GridCoords);
            var owner = entMan.AddComponent<PhotoAlbumOwnerComponent>(album);
            owner.AlbumId = albumId.ToString();
            owner.ProfileId = profile;
            Assert.That(entMan.System<PersistentProfileSystem>().TrySerializeEntity(album, out data), Is.True);
            entMan.DeleteEntity(album);
        });
        await db.SavePhotoAlbumAsync(new WolfgatePhotoAlbum
        {
            AlbumId = albumId,
            ProfileId = profile,
            Data = data,
            UpdatedAt = DateTime.UtcNow,
        });

        EntityUid station = default;
        await server.WaitPost(() => station = entMan.SpawnAttachedTo(null, map.GridCoords));

        async Task Spawn(bool photographer)
        {
            await server.WaitPost(() =>
            {
                var mob = entMan.SpawnAttachedTo("MobHuman", map.GridCoords);
                if (photographer)
                    entMan.EnsureComponent<PhotographerComponent>(mob);
                var minds = entMan.System<SharedMindSystem>();
                minds.TransferTo(minds.GetOrCreateMind(user), mob);
                entMan.EventBus.RaiseLocalEvent(mob,
                    new PlayerSpawnCompleteEvent(mob, session, null, false, true, 1, station, Stored()), true);
            });
        }

        List<string> InWorld()
        {
            var found = new List<string>();
            var query = entMan.AllEntityQueryEnumerator<PhotoAlbumOwnerComponent>();
            while (query.MoveNext(out _, out var owner))
                found.Add(owner.AlbumId);
            return found;
        }

        await Spawn(false);
        await server.WaitRunTicks(90);
        await server.WaitAssertion(() =>
            Assert.That(InWorld(), Does.Not.Contain(albumId.ToString()), "A character without the trait was handed the album."));

        var kept = (await db.GetPhotoAlbumsAsync(user.UserId)).Where(a => a.AlbumId == albumId).ToList();
        Assert.That(kept, Has.Count.EqualTo(1), "The album that wasn't handed out was lost from the database.");
        Assert.That(kept[0].Data, Is.EqualTo(data), "The album that wasn't handed out was overwritten.");

        await Spawn(true);
        await PoolManager.WaitUntil(server, () => InWorld().Contains(albumId.ToString()), maxTicks: 300);
        await server.WaitAssertion(() =>
            Assert.That(InWorld(), Does.Contain(albumId.ToString()), "The album didn't come back with the trait."));

        await pair.CleanReturnAsync();
    }
}
